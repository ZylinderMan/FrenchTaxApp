# FrenchTaxApp — Product and technical architecture (Phase 2)

| | |
|---|---|
| Status | Draft for review, 3 December 2026 |
| Blueprint | `INSTRUCTIONS.txt` (project file), sections 2 to 9 |
| Input | Phase 1 audit (`audit-phase1.md`) and parameter set (`tax-rules-2026.json`), now converted to `rules/fr/` |
| Stack | .NET 10 (LTS), ASP.NET Core, Blazor Web App (interactive server), EF Core 10, PostgreSQL 16, xUnit |
| Hosting | Local only for now: `dotnet run` plus PostgreSQL in Docker Compose |

> The application is a tax understanding, simulation and bookkeeping aid. It never presents itself as a filed
> declaration or as advice from a chartered accountant (*expert-comptable*) or tax lawyer.

---

## 1. Guiding constraints

These come straight from the blueprint and shape every decision below.

1. **No invented numbers.** Every rate, threshold and formula lives in the rules knowledge base with a source,
   a verification status and an applicability window. Calculation code holds *no* tax constants.
2. **Verification gates the output.** A result is only as strong as the weakest rule it used. Unverified rules are
   refused by default; bills are only used in an explicit "draft law" scenario.
3. **Tax-year isolation.** Every calculation is evaluated against one explicit `RuleQuery` (tax year and, where the
   law says so, an event date). A 2025 simulation can never pick up a 2026 parameter by accident.
4. **Deterministic engine, AI on top.** The engine is pure C#, decimal arithmetic, no I/O, no randomness. The AI
   assistant (later phase) reads engine traces and the knowledge base; it never computes or edits rules.
5. **Traceability.** Every result carries a trace: ordered steps, each naming the rule version and source used.
6. **Modularity.** Rules, engine, domain, persistence and UI are separate projects with one-way dependencies, so
   any of them can be extended or replaced.

---

## 2. Solution structure

```
FrenchTaxApp/
├── rules/fr/                      Tax knowledge base (JSON, versioned in git, reviewed by PR)
│   ├── sources.json               Source registry (URL, publisher, page date, consulted date, kind)
│   ├── income-tax.json            One file per category
│   ├── social-levies.json …
│   └── backlog.json               PDF rules not yet encoded (unverified)
├── src/
│   ├── FrenchTax.Rules/           Knowledge-base model, loader, validator, version resolver
│   ├── FrenchTax.Engine/          Deterministic calculators + calculation trace
│   ├── FrenchTax.Domain/          Entities: user profile, household, business, accounting   (step 3)
│   ├── FrenchTax.Application/     Use cases: assessment, optimisation, comparison, accounting (step 3)
│   ├── FrenchTax.Infrastructure/  EF Core/PostgreSQL, Identity, file storage, audit log      (step 3)
│   └── FrenchTax.Web/             Blazor UI (French), minimal API endpoints                  (step 3)
├── tests/
│   ├── FrenchTax.Rules.Tests/     Knowledge-base integrity tests (schema, sources, overlaps)
│   └── FrenchTax.Engine.Tests/    Calculation tests: official examples + hand-computed scenarios
├── docs/                          This document, rules guide, ADRs
└── docker-compose.yml             PostgreSQL for local development                          (step 3)
```

Dependency direction (no cycles, enforced by project references):

```
Web ──► Application ──► Engine ──► Rules
  │          │
  └──► Infrastructure ──► Domain ◄── Application
```

`FrenchTax.Rules` and `FrenchTax.Engine` have **no** dependency on ASP.NET, EF Core or the database. They can be
reused by a CLI, a batch job, or another front end.

---

## 3. Tax knowledge base (rules)

### 3.1 Why JSON files in git, not database rows

Rules change once or twice a year, must be reviewed, and must be reproducible for any past simulation. Storing them
as JSON in the repository gives review by pull request, full history, diffable changes and tests that run on every
change. The database stores only *which rule-set hash* a saved simulation used (see §5), so old results can be
explained even after rules change.

### 3.2 File format

Each category file holds rules; each rule holds one or more **versions**. A version is one value with one
applicability window and its own verification status.

```jsonc
{
  "category": "income_tax",
  "rules": [
    {
      "id": "ir.scale",                         // stable identifier used by code
      "name": "Barème progressif de l'impôt sur le revenu",
      "description": "…",
      "unit": "scale",                          // EUR | rate | scale | table | …
      "valueType": "ProgressiveScale",          // C# type the engine deserialises the value into
      "legalBasis": ["CGI art. 197"],
      "versions": [
        {
          "versionId": "ir.scale@2025",
          "applicability": { "trigger": "taxYear", "from": "2025", "to": "2025" },
          "value": [ { "from": 0, "to": 11600, "rate": 0.0 }, … ],
          "verification": "official",           // official | secondary | unverified
          "legalStatus": "enacted",             // enacted | bill | repealed
          "sourceIds": ["SP-F1419"],
          "eligibility": [], "exceptions": [],
          "notes": "…",
          "examples": [ { "input": {…}, "expected": {…}, "sourceId": "SP-F1419" } ]
        }
      ]
    }
  ]
}
```

**Applicability triggers.** French law attaches rules to different events. The resolver supports:

| Trigger | Matched against | Example |
|---|---|---|
| `taxYear` | `RuleQuery.TaxYear` (income year) | Income-tax scale; L136-6 social levies |
| `paymentDate` | `RuleQuery.EventDate` | L136-7 levies on dividends paid from 1 Jan 2026 |
| `financialYearOpen` / `financialYearEnd` | `RuleQuery.EventDate` | IS rates; holding tax |
| `creationDate`, `acquisitionDate`, `saleDate`, `transactionDate` | `RuleQuery.EventDate` | ACRE; Jeanbrun; apport-cession |

A query that needs an event date but has none fails loudly instead of guessing.

### 3.3 Verification and legal-status policy

| `verification` | Meaning | Default engine behaviour |
|---|---|---|
| `official` | Read on a government page (service-public, impots.gouv, BOFiP, Legifrance, URSSAF) | Used |
| `secondary` | Professional source citing the text | Used, result carries a caveat |
| `unverified` | From the PDF only, or not re-read | **Refused** unless the caller opts into an "indicative" run |

| `legalStatus` | Default |
|---|---|
| `enacted` | Used |
| `bill` | Only in the explicit *draft law* scenario (e.g. PLF 2027) |
| `repealed` | Kept for history; used only for tax years it covered |

Each calculation result gets a **result status**, the weakest of the rules it used:

| Result status | Shown in the UI as |
|---|---|
| `Definitive` | « Calcul conforme aux règles vérifiées » — still an estimate, never a filed tax |
| `WithCaveats` | « Estimation — certaines règles proviennent de sources secondaires » |
| `Provisional` | « Provisoire » — e.g. 2026 income while the LF 2027 is not enacted, or a bill scenario |
| `Indicative` | « Indicatif — règles non vérifiées » — only on explicit opt-in |

**Provisional tax years.** The knowledge base declares, per tax year, whether its rule set is final. For 2026 income
the LF 2027 is not enacted (Assemblée rejection on 4 Nov 2026, Senate vote 9 Dec 2026), so the engine offers:
(a) *last enacted scale* (2025 values, labelled provisional) or (b) *PLF 2027 government text* (bill scenario).

### 3.4 Review and update workflow

1. A contributor edits a rules file (new version with new `applicability`, never an in-place overwrite of a past
   value) and adds the source to `sources.json` with the consultation date.
2. `FrenchTax.Rules.Tests` checks: unique ids, every `sourceId` exists, no overlapping windows for the same rule,
   valid enums, values deserialise into their declared `valueType`, and every embedded `example` reproduces.
3. Review by pull request; merge publishes the new rule set. The rule-set hash changes, so new simulations are
   distinguishable from old ones.
4. Later: an admin screen listing rules by status and a "due for re-check" report (rules whose source page date
   is older than the latest finance law).

### 3.5 Content as of this document

The Phase 1 parameter set was converted rule by rule. Seven values were re-read on official pages on 3 Dec 2026
and upgraded (décote, number of parts, single-parent cap, micro allowances, PFU income-tax part and 40 %
allowance, 18.6 % levies on investment income from 1 Jan 2026). See `docs/RULES.md` for the full table.

---

## 4. Calculation engine

### 4.1 Shape

```
RuleQuery(taxYear, eventDate?, scenario)           ──►  RuleResolver  ──►  ResolvedRule<T>(value, version, source)
CalculatorInput (plain records)  ──►  Calculator  ──►  CalculationResult<TOutput>
                                                         ├─ Output (typed numbers)
                                                         ├─ Status (Definitive … Indicative)
                                                         ├─ Trace: ordered CalculationStep[]
                                                         │     (label FR, formula text, inputs, result, ruleVersionId)
                                                         ├─ RulesUsed: version ids + verification + sources
                                                         └─ Warnings (missing data, unsupported case, caveats)
```

* All amounts are `decimal`. Rounding is explicit and named in the trace; intermediate values are not rounded.
* Calculators are small, stateless and composable: `IncomeTaxCalculator` uses `HouseholdPartsCalculator`;
  the salary-versus-dividend simulator (step 3) composes IS, dividends, social levies and income tax.
* A calculator that meets a case it does not support (e.g. shared custody, special half-parts) returns a warning
  and a `NotComputed` status for that part rather than a wrong number.

### 4.2 Calculators

| Calculator | Step | Rules used |
|---|---|---|
| Household parts (*quotient familial*) | 2 | `ir.qf.parts` |
| Income tax (scale, QF cap, décote) | 2 | `ir.scale`, `ir.qf.cap.*`, `ir.decote` |
| Social levies on capital income | 2 | `ps.rate.placement`, `ps.rate.patrimoine`, `ps.rate.maintained` |
| Dividends (PFU vs scale option) | 2 | `pfu.incomeTax`, `ir.dividends.allowance40`, `ps.*`, `ps.csg.deductible` |
| Micro-enterprise (thresholds, allowances, contributions, VL) | 2 | `micro.*` |
| Corporate tax (IS) | 2 | `is.rates` |
| VAT franchise and filing frequency | 3 | `vat.*` |
| Employee and director social contributions | 3 | **missing in Phase 1** (URSSAF schedules) |
| TNS contributions (EURL manager) | 3 | **missing in Phase 1** |
| Depreciation | 3 | **missing in Phase 1** |
| Real estate (micro-foncier, déficit foncier, LMNP, Jeanbrun) | 3 | `realestate.*` |

The two missing URSSAF schedules block the SASU-vs-EURL and salary-vs-dividend comparisons. They must be sourced
and verified before those comparisons can show anything but "incomplete".

### 4.3 Optimisation engine (step 3)

Each strategy is a class implementing `IOptimisationStrategy`:

* `IsApplicable(profile)` → eligibility predicates taken from rule `eligibility` lists, returning reasons when not.
* `Simulate(profile)` → two full engine runs (current vs proposed). Savings are always the difference of two
  complete calculations, never `marginal rate × amount` (Phase 1 finding C3).
* Output: savings, social impact, disposable income, company cash, complexity, risks, legal sources, tax year.
  Ranked by savings, then filtered/annotated by complexity and risk.

### 4.4 AI assistant (later phase)

Retrieval over `rules/fr` plus the user's latest engine traces. The assistant may explain, point to rules and
suggest simulations; it may not produce a figure that does not come from an engine result. Financial data is sent
to an external model only after explicit user consent, with data minimisation. Not built in steps 1–3.

---

## 5. Database schema (PostgreSQL, EF Core)

Naming: snake_case tables, `uuid` keys, `created_at`/`updated_at` on every table, money as `numeric(14,2)`,
rates as `numeric(9,6)`. Every user-owned table has `owner_id` and a global query filter on it.

```
-- Identity (ASP.NET Core Identity tables: users, roles, user_roles, claims, logins, tokens)

tax_profiles              id, owner_id, tax_year, residency (fr_resident | non_resident | …),
                          marital_status (single | married | pacs | divorced | widowed),
                          is_single_parent, rule_scenario (enacted | last_enacted | bill), status, notes
household_dependants      id, profile_id, kind (child | adult_child | disabled | other),
                          birth_year, custody (full | shared), is_disabled
professional_situations   id, profile_id, kind (employee | freelancer | micro | director | investor | owner),
                          business_id null
businesses                id, owner_id, name, legal_form (ei | micro | eurl | sarl | sasu | sas | …),
                          tax_regime (ir | is), accounting_regime (micro | reel_simplifie | reel_normal),
                          vat_regime (franchise | reel_normal | …), activity (sales | bic_services | bnc | …),
                          naf_code, created_on, fiscal_year_end, group_turnover
income_items              id, profile_id, business_id null, category (salary | bic | bnc | dividends |
                          interest | rental_unfurnished | rental_furnished | capital_gain | pension | other),
                          amount, paid_on null, details jsonb
asset_items / liability_items   id, profile_id, kind, value, acquired_on, details jsonb
deduction_items           id, profile_id, kind (per | donation | childcare | home_employment | …), amount, paid_on

-- Accounting (module 3)
customers                 id, business_id, name, siren null, email null
invoices                  id, business_id, customer_id, number, issued_on, due_on, status, total_ht, total_tva
invoice_lines             id, invoice_id, label, quantity, unit_price_ht, vat_rate_code
transactions              id, business_id, kind (revenue | expense), occurred_on, label, amount_ht,
                          vat_amount, vat_rate_code, category, deductibility (deductible | partial | none | unknown),
                          invoice_id null, attachment_id null, import_batch_id null
attachments               id, owner_id, file_name, content_type, size, sha256, storage_key, uploaded_at
import_batches            id, business_id, source (csv | ofx | manual), imported_at, row_count
fixed_assets              id, business_id, label, acquired_on, cost_ht, method (linear | declining),
                          useful_life_months, declining_coefficient null
depreciation_entries      id, asset_id, fiscal_year, accounting_amount, tax_amount, book_value_end
vat_periods               id, business_id, period_start, period_end, collected, deductible, balance, status

-- Simulations and traceability
simulations               id, owner_id, profile_id null, kind (assessment | optimisation | comparison),
                          tax_year, inputs jsonb, result jsonb, result_status, rule_set_hash, engine_version,
                          created_at
audit_log                 id, owner_id, actor_id, action, entity, entity_id, at, ip_hash, details jsonb
consents                  id, owner_id, kind (ai_processing | …), granted_at, revoked_at
```

GDPR: data export (all rows by `owner_id` as JSON + attachments as zip), account deletion (hard delete cascade,
audit entry kept without personal data), encryption in transit (HTTPS), at rest (PostgreSQL volume encryption in
production; attachment files encrypted with ASP.NET Data Protection keys).

---

## 6. User journeys

1. **First visit → onboarding.** Account creation → tax year choice (with the provisional notice for 2026 income)
   → household (status, children, single parent) → professional situation → income → (optional) assets, deductions.
   Each step saves; the dashboard is usable after the household and income steps.
2. **Assessment.** Dashboard shows income tax, social levies, IS/VAT where relevant, total burden, effective rate,
   net income, missing information and deadlines. Each figure opens its calculation trace with sources.
3. **Optimisation.** List of applicable strategies with savings; open one to see current vs proposed,
   eligibility, risks and sources; "simulate with my numbers".
4. **Accounting.** Record revenue/expenses (manual or CSV import), attach receipts, VAT position per period,
   fixed assets and depreciation, accounting dashboard.
5. **Comparison.** Pick a comparison (SASU vs EURL, IR vs IS, salary vs dividends, regimes) → sliders →
   side-by-side table from the blueprint §E, chart, explanation of the trade-off, trace per scenario.

## 7. Screens (French UI, `resx` resources so other languages can be added)

| Route | Screen |
|---|---|
| `/` | Tableau de bord (summary of the four modules) |
| `/profil/*` | Onboarding wizard and profile editing |
| `/diagnostic` | Module 1 — Diagnostic fiscal |
| `/optimisation` | Module 2 — Optimisation fiscale |
| `/comptabilite/*` | Module 3 — Recettes, Dépenses, TVA, Immobilisations, Synthèse |
| `/comparateur/*` | Module 4 — SASU/EURL, IR/IS, Rémunération/Dividendes, Régimes |
| `/regles` | Knowledge base browser: every rule, version, status and source |
| `/compte` | Account, data export, deletion, consents |

Every computed figure has an « ⓘ Détail du calcul » panel rendering the engine trace.

## 8. Security

ASP.NET Core Identity (password + optional TOTP), cookie auth, roles `User` and `Admin` (rules browser admin
features later), antiforgery on all forms, owner-scoped EF query filters, file upload limits and content-type
allow-list, files stored outside the web root under random keys, audit log on login, export, deletion and
profile changes. No financial data leaves the server; the AI phase will add explicit consent first.

## 9. Testing strategy

* **Rules integrity tests** run on every build (§3.4).
* **Official examples**: every worked example from an official page is a test (e.g. €30,000, 1 part → €2,103.99
  before rounding; couple with two children at €90,000 → €9,594).
* **Hand-computed scenarios** for each blueprint persona (employee, freelancer, micro, SASU, EURL, IR, IS …), with
  the arithmetic written in the test so a reviewer can check it.
* **Year isolation tests**: the same input in 2025 and 2026 must resolve different rule versions, and a missing
  version must fail.
* **Policy tests**: unverified rules are refused unless opted in; bill rules only in the bill scenario.
* Phase 4 adds cross-checks against the official impots.gouv simulator.

## 10. Delivery plan

| PR | Content |
|---|---|
| 1 | This document, the knowledge base in `rules/fr`, the rules and engine libraries with tests (steps 1–2) |
| 2 | Domain, EF Core, PostgreSQL via Docker Compose, Identity, Blazor shell in French with dashboard and navigation |
| 3 | Module 1 assessment (onboarding + dashboard + traces) |
| 4 | Module 3 accounting (transactions, VAT, assets) |
| 5 | Module 4 comparison (starting with the parts the verified rules support) |
| 6 | Module 2 optimisation |

## 11. Open questions and blockers

1. **URSSAF schedules** (employee, *assimilé salarié*, TNS) are not in the Phase 1 rule set. Needed for modules 2
   and 4. Must be researched and verified as a separate task.
2. **Rounding rules** for income tax (whole euro, CGI art. 1657) are not yet verified; the engine keeps cents and
   applies whole-euro rounding as a labelled presentation step.
3. **LF 2027** outcome (Senate 9 Dec 2026, deadline 17 Dec 2026): update `ir.scale` 2026 version when enacted.
4. **Shared custody** and special half-parts (disability, veterans, case L) are reported as unsupported until
   their caps are verified.
