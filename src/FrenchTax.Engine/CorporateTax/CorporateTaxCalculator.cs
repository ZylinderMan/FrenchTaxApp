using FrenchTax.Engine.Calculation;
using FrenchTax.Rules.Values;
using static FrenchTax.Engine.Calculation.CalculationContext;

namespace FrenchTax.Engine.CorporateTax;

/// <param name="TaxableProfit">Résultat fiscal of the financial year.</param>
/// <param name="FinancialYearStart">First day of the financial year (sets the applicable rates).</param>
/// <param name="FinancialYearEnd">Last day of the financial year.</param>
/// <param name="GroupTurnover">Turnover excluding tax, at group level when the company belongs to a group.</param>
/// <param name="CapitalFullyPaidUp">Declared by the user: share capital fully paid up.</param>
/// <param name="HeldAtLeast75PercentByIndividuals">Declared by the user: ≥ 75 % held by individuals or qualifying companies.</param>
public sealed record CorporateTaxInput(
    decimal TaxableProfit,
    DateOnly FinancialYearStart,
    DateOnly FinancialYearEnd,
    decimal GroupTurnover,
    bool CapitalFullyPaidUp,
    bool HeldAtLeast75PercentByIndividuals);

public sealed record CorporateTaxResult(
    decimal TaxableProfit,
    bool ReducedRateApplied,
    decimal ReducedRateBand,
    decimal TaxAtReducedRate,
    decimal TaxAtStandardRate,
    decimal CorporateTax,
    decimal ProfitAfterTax);

/// <summary>
/// Impôt sur les sociétés (CGI art. 219): reduced rate on the first band for eligible SMEs, standard rate above.
/// Not included: additional contributions, loss carry-forward/back, tax credits, instalments.
/// </summary>
public static class CorporateTaxCalculator
{
    public static CalculationResult<CorporateTaxResult> Calculate(RuleResolver resolver, RuleQuery query, CorporateTaxInput input) =>
        CalculationRunner.Run(resolver, query, ctx => Compute(ctx, input));

    public static CorporateTaxResult Compute(CalculationContext ctx, CorporateTaxInput input)
    {
        if (input.FinancialYearEnd < input.FinancialYearStart)
        {
            throw new ArgumentException("The financial year ends before it starts.", nameof(input));
        }

        var profit = Math.Max(0m, input.TaxableProfit);
        ctx.Step("Résultat fiscal", input.TaxableProfit < 0 ? "déficit : pas d'impôt (report non calculé)" : "saisi", profit);

        var rates = ctx.Resolve<CorporateTaxRates>("is.rates", input.FinancialYearStart);
        var r = rates.Value;
        var vid = rates.Version.VersionId;

        var turnoverOk = input.GroupTurnover <= r.TurnoverLimit;
        var reduced = turnoverOk && input.CapitalFullyPaidUp && input.HeldAtLeast75PercentByIndividuals;
        if (!turnoverOk)
        {
            ctx.Warn("is.turnoverAboveLimit", $"Chiffre d'affaires (groupe) supérieur à {Eur(r.TurnoverLimit)} : taux réduit non applicable.");
        }
        else if (!reduced)
        {
            ctx.Warn("is.reducedConditionsNotMet", "Conditions de capital libéré ou de détention non remplies : taux réduit non appliqué.");
        }
        else
        {
            ctx.Caveat("is.reducedConditionsDeclared",
                "Taux réduit appliqué sur la base de vos déclarations (capital entièrement libéré, détention ≥ 75 % par des personnes physiques) : ces conditions ne sont pas encore vérifiées dans la base de règles.");
        }

        var band = 0m;
        if (reduced)
        {
            var months = WholeMonths(input.FinancialYearStart, input.FinancialYearEnd)
                ?? throw new UnsupportedCaseException("is.irregularPeriod",
                    "Exercice ne couvrant pas des mois entiers : le prorata de la tranche au taux réduit n'est pas encore géré.");
            band = ctx.Step("Tranche au taux réduit", months == 12 ? "exercice de 12 mois" : $"{Eur(r.ReducedBandPer12Months)} × {months} / 12",
                r.ReducedBandPer12Months * months / 12m, vid);
        }

        var atReduced = Math.Min(profit, band);
        var reducedTax = ctx.Step("IS au taux réduit", $"{Eur(atReduced)} × {Pct(r.ReducedRate)}", atReduced * r.ReducedRate, vid);
        var standardTax = ctx.Step("IS au taux normal", $"{Eur(profit - atReduced)} × {Pct(r.StandardRate)}", (profit - atReduced) * r.StandardRate, vid);
        var total = ctx.Step("Impôt sur les sociétés", $"{Eur(reducedTax)} + {Eur(standardTax)}", reducedTax + standardTax);

        ctx.Warn("is.scope", "Contributions additionnelles, reports de déficits, crédits d'impôt et acomptes non inclus.");
        return new CorporateTaxResult(profit, reduced, band, reducedTax, standardTax, total, profit - total);
    }

    /// <summary>Number of whole calendar months covered, or null if the period does not start and end on month boundaries.</summary>
    private static int? WholeMonths(DateOnly start, DateOnly end)
    {
        if (start.Day != 1 || end.AddDays(1).Day != 1)
        {
            return null;
        }

        var next = end.AddDays(1);
        return (next.Year - start.Year) * 12 + next.Month - start.Month;
    }
}
