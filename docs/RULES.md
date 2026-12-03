# Tax knowledge base (`rules/fr`)

The engine holds **no tax constants**. Every rate, threshold and formula parameter lives here, with its sources,
verification status and applicability window. See `docs/ARCHITECTURE.md` §3 for the design.

## Files

| File | Content |
|---|---|
| `sources.json` | Source registry: id, title, URL, publisher, page date, consultation date, kind (official / secondary / unverified) |
| `tax-years.json` | Status of each income year (`final` or `provisional`) |
| `income-tax.json`, `social-levies.json`, `capital-income.json`, `social-security.json`, `micro-enterprise.json`, `corporate-tax.json`, `vat.json`, `real-estate.json`, `holding.json`, `wealth-tax.json` | Rules by category |
| `backlog.json` | PDF rules not encoded yet (all unverified) |

## Adding or changing a rule

1. **Never edit a past value.** Add a new version with its own `applicability` window and close the previous
   window (`to`). Old simulations must stay explainable.
2. Add every source to `sources.json` with the date you consulted it. Mark a version `official` only if it cites at
   least one official source (the validator enforces this).
3. Bills (PLF, amendments) get `"legalStatus": "bill"` and are only used in the draft-law scenario.
4. If the engine reads the rule, give it a typed `valueType` (see `src/FrenchTax.Rules/Values`). Otherwise use
   `"Json"`.
5. Run `dotnet test`. The integrity tests check ids, sources, windows, enums and value shapes; the engine tests
   check the official examples.

## Applicability windows

`trigger: "taxYear"` uses years (`"2025"`); every other trigger uses ISO dates. A `null` bound is open.
An open-ended window on an indexed amount is a smell: indexed amounts change every year and should be closed.

## Changes made during the Phase 1 → Phase 2 conversion (3 Dec 2026)

* Converted the flat Phase 1 parameter list to rules with versions. Split the 18.6 % social levies into three rules
  by perimeter (`ps.rate.placement` by payment date, `ps.rate.patrimoine` by tax year, `ps.rate.maintained`),
  which encodes audit finding C1.
* Re-read on official pages and **upgraded to official**:
  * `ir.decote` 2025 (897 € / 1 483 € / 45.25 %): BOFiP BOI-IR-LIQ-20-20-30-20260407.
  * `ir.qf.parts` (new rule): service-public F2699 and F1419.
  * `ir.qf.cap.singleParentFirstChild` meaning clarified: 4 262 € for the first child's two half-parts, then 1 807 €
    per half-part (F1419 gives 6 069 € for two children).
  * `micro.allowances` (71 % / 50 % / 34 %, minimum 305 €) for 2024–2026: impots.gouv.fr.
  * `pfu.incomeTax` 12.8 % and `ir.dividends.allowance40` 40 %: service-public F34913 (2025 and 2026 income).
  * `ps.rate.placement` 18.6 % from 1 Jan 2026: service-public F34913.
* Added `ir.rounding` as **unverified** (CGI art. 1657 not read): the engine keeps cents.
* `vat.filing.frequency` split into a pre-2027 version (unverified) and a 2027 version (official).

## Current content

| Rule | Version | Window | Verification | Status | Used by engine |
|---|---|---|---|---|---|
| `pfu.incomeTax` | `pfu.incomeTax@from2025` | taxYear 2025 → … | official | enacted | yes |
| `ir.dividends.allowance40` | `ir.dividends.allowance40@2025-2026` | taxYear 2025 → 2026 | official | enacted | yes |
| `is.rates` | `is.rates@fy-from2025` | financialYearOpen 2025-01-01 → … | official | enacted | yes |
| `jei.rdThreshold` | `jei.rdThreshold@1` | taxYear … → … | secondary | enacted |  |
| `corp.exceptionalContributionLarge` | `corp.exceptionalContributionLarge@1` | financialYearEnd … → … | secondary | enacted |  |
| `holding.apportCession` | `holding.apportCession@1` | saleDate 2026-02-21 → … | secondary | enacted |  |
| `holding.nonBusinessAssetsTax` | `holding.nonBusinessAssetsTax@1` | financialYearEnd 2026-12-31 → … | secondary | enacted |  |
| `ir.scale` | `ir.scale@2025` | taxYear 2025 → 2025 | official | enacted | yes |
| `ir.scale` | `ir.scale@2026-plf2027` | taxYear 2026 → 2026 | secondary | bill | yes |
| `ir.qf.parts` | `ir.qf.parts@2025` | taxYear 2025 → … | official | enacted | yes |
| `ir.qf.cap.halfpart` | `ir.qf.cap.halfpart@2025` | taxYear 2025 → 2025 | official | enacted | yes |
| `ir.qf.cap.singleParentFirstChild` | `ir.qf.cap.singleParentFirstChild@2025` | taxYear 2025 → 2025 | official | enacted | yes |
| `ir.decote` | `ir.decote@2025` | taxYear 2025 → 2025 | official | enacted | yes |
| `ir.rounding` | `ir.rounding@open` | taxYear … → … | unverified | enacted |  |
| `ir.salary.allowance10pct` | `ir.salary.allowance10pct@1` | taxYear 2025 → 2025 | unverified | enacted |  |
| `ir.cdhr` | `ir.cdhr@1` | taxYear 2026 → 2026 | official | enacted |  |
| `ir.per.deduction` | `ir.per.deduction@1` | paymentDate 2026-01-01 → 2026-12-31 | official | enacted |  |
| `ir.donations` | `ir.donations@1` | paymentDate … → … | official | enacted |  |
| `micro.thresholds` | `micro.thresholds@2026-2028` | taxYear 2026 → 2028 | official | enacted | yes |
| `micro.allowances` | `micro.allowances@2024-2026` | taxYear 2024 → 2026 | official | enacted | yes |
| `micro.social.rates` | `micro.social.rates@from2026` | paymentDate 2026-01-01 → … | secondary | enacted | yes |
| `micro.vl.rfrTest` | `micro.vl.rfrTest@2026` | taxYear 2026 → 2026 | official | enacted | yes |
| `micro.vl.rfrTest` | `micro.vl.rfrTest@2027` | taxYear 2027 → 2027 | official | enacted | yes |
| `micro.acre` | `micro.acre@1` | creationDate … → … | official | enacted |  |
| `realestate.deficitFoncier` | `realestate.deficitFoncier@1` | taxYear … → … | secondary | enacted |  |
| `realestate.jeanbrun` | `realestate.jeanbrun@1` | acquisitionDate 2026-02-21 → 2028-12-31 | official | enacted |  |
| `realestate.lmnp.micro` | `realestate.lmnp.micro@1` | taxYear 2026 → 2026 | official | enacted |  |
| `realestate.microFoncier` | `realestate.microFoncier@1` | taxYear … → … | unverified | enacted |  |
| `ps.rate.placement` | `ps.rate.placement@to2025` | paymentDate … → 2025-12-31 | secondary | enacted | yes |
| `ps.rate.placement` | `ps.rate.placement@from2026` | paymentDate 2026-01-01 → … | official | enacted | yes |
| `ps.rate.patrimoine` | `ps.rate.patrimoine@to2024` | taxYear … → 2024 | secondary | enacted | yes |
| `ps.rate.patrimoine` | `ps.rate.patrimoine@from2025` | taxYear 2025 → … | secondary | enacted | yes |
| `ps.rate.maintained` | `ps.rate.maintained@from2025` | taxYear 2025 → … | secondary | enacted | yes |
| `ps.csg.deductible` | `ps.csg.deductible@from2025` | taxYear 2025 → … | secondary | enacted |  |
| `social.pass` | `social.pass@2025` | paymentDate 2025-01-01 → 2025-12-31 | secondary | enacted |  |
| `social.pass` | `social.pass@2026` | paymentDate 2026-01-01 → 2026-12-31 | secondary | enacted |  |
| `vat.franchise.thresholds` | `vat.franchise.thresholds@1` | taxYear 2025 → … | official | enacted |  |
| `vat.filing.frequency` | `vat.filing.frequency@to2026` | transactionDate … → 2026-12-31 | unverified | enacted |  |
| `vat.filing.frequency` | `vat.filing.frequency@from2027` | transactionDate 2027-01-01 → … | official | enacted |  |
| `vat.rates` | `vat.rates@1` | taxYear … → … | unverified | enacted |  |
| `wealth.ifi.scale` | `wealth.ifi.scale@1` | taxYear … → … | unverified | enacted |  |
