# FrenchTaxApp

Application d'analyse, d'optimisation et de gestion fiscale française (C# / .NET).

The application helps individuals, freelancers and company directors understand their French tax position, find
legal optimisation opportunities, keep their accounts and compare legal structures.

> Outil d'aide à la compréhension et à la simulation. Il ne remplace pas un expert-comptable ou un avocat fiscaliste.
> Les résultats sont des estimations ; ceux portant sur les revenus 2026 sont provisoires tant que la loi de finances
> pour 2027 n'est pas adoptée.

## Status

| Part | State |
|---|---|
| Architecture | `docs/ARCHITECTURE.md` |
| Tax knowledge base | `rules/fr`, documented in `docs/RULES.md` (21 official, 14 secondary, 6 unverified rule versions) |
| Rules library (`FrenchTax.Rules`) | Loader, validator, tax-year / date / scenario resolver, verification policy |
| Engine (`FrenchTax.Engine`) | Income tax (parts, scale, family-quotient cap, décote), social levies on capital income, dividends PFU vs scale, micro-entreprise, corporate tax |
| Web app, database, modules 1–4 | Not started (next pull requests) |

## Requirements

* .NET SDK 10.0 (`dotnet --version` ≥ 10.0.100)
* Later: Docker (PostgreSQL via Docker Compose)

## Build and test

```bash
dotnet build
dotnet test
```

## Using the engine

```csharp
using FrenchTax.Engine;
using FrenchTax.Engine.IncomeTax;
using FrenchTax.Rules;

var engine = TaxEngine.FromDirectory("rules/fr");
var result = engine.CalculateIncomeTax(
    new RuleQuery(TaxYear: 2025),
    new IncomeTaxInput(new Household(FilingStatus.Married, DependentChildren: 2), TaxableIncome: 90_000m));

// result.Output.NetTax == 9593.98m, result.Status == ResultStatus.Definitive
// result.Trace lists every step with the rule version used; result.RulesUsed lists versions and sources.
```

For 2026 income, use `RuleScenario.LastEnacted` (2025 values, labelled provisional) or `RuleScenario.DraftLaw`
(PLF 2027 text). `RuleScenario.Enacted` refuses to compute until the LF 2027 is in the knowledge base.

## Layout

```
rules/fr/                 tax knowledge base (JSON)
src/FrenchTax.Rules/      knowledge-base model, loader, validator, resolver
src/FrenchTax.Engine/     deterministic calculators with traces
tests/                    xUnit tests (rules integrity, official examples, hand-computed scenarios)
docs/                     architecture and rules guide
```
