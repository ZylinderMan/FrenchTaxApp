using FrenchTax.Engine.Calculation;
using FrenchTax.Rules.Values;
using static FrenchTax.Engine.Calculation.CalculationContext;

namespace FrenchTax.Engine.SocialLevies;

/// <summary>The three perimeters of social levies on capital income after the LFSS 2026.</summary>
public enum CapitalIncomeCategory
{
    /// <summary>Produits de placement (CSS L136-7): dividends, interest. Rate set by payment date.</summary>
    InvestmentIncome,
    /// <summary>Revenus du patrimoine (CSS L136-6): securities gains, LMNP BIC income, annuities. Rate set by tax year.</summary>
    PatrimonyIncome,
    /// <summary>Perimeter kept at 17.2 %: unfurnished rents, residents' real-estate gains, life insurance, PEL/CEL, PEP, art. 150 UA gains.</summary>
    MaintainedRate,
}

public sealed record SocialLevyInput(CapitalIncomeCategory Category, decimal Amount, DateOnly? PaymentDate = null);

public sealed record SocialLevyResult(decimal Base, decimal Rate, decimal Csg, decimal Crds, decimal Solidarity, decimal Total);

/// <summary>Prélèvements sociaux on capital income (rules ps.rate.*).</summary>
public static class SocialLeviesCalculator
{
    public static CalculationResult<SocialLevyResult> Calculate(RuleResolver resolver, RuleQuery query, SocialLevyInput input) =>
        CalculationRunner.Run(resolver, query, ctx => Compute(ctx, input));

    public static SocialLevyResult Compute(CalculationContext ctx, SocialLevyInput input)
    {
        var rule = input.Category switch
        {
            CapitalIncomeCategory.InvestmentIncome => ctx.Resolve<SocialLevyRate>("ps.rate.placement",
                input.PaymentDate ?? throw new UnsupportedCaseException("ps.paymentDateRequired",
                    "La date de paiement est nécessaire : le taux des produits de placement dépend de la date de versement.")),
            CapitalIncomeCategory.PatrimonyIncome => ctx.Resolve<SocialLevyRate>("ps.rate.patrimoine"),
            CapitalIncomeCategory.MaintainedRate => ctx.Resolve<SocialLevyRate>("ps.rate.maintained"),
            _ => throw new ArgumentOutOfRangeException(nameof(input)),
        };

        var b = Math.Max(0m, input.Amount);
        var r = rule.Value;
        var vid = rule.Version.VersionId;
        var csg = ctx.Step("CSG", $"{Eur(b)} × {Pct(r.Csg)}", b * r.Csg, vid);
        var crds = ctx.Step("CRDS", $"{Eur(b)} × {Pct(r.Crds)}", b * r.Crds, vid);
        var sol = ctx.Step("Prélèvement de solidarité", $"{Eur(b)} × {Pct(r.Solidarity)}", b * r.Solidarity, vid);
        var total = ctx.Step("Prélèvements sociaux", $"{Eur(b)} × {Pct(r.Total)}", b * r.Total, vid);
        if (csg + crds + sol != total)
        {
            ctx.Caveat("ps.componentsMismatch", "La somme des composantes ne correspond pas au taux global de la règle.");
        }

        return new SocialLevyResult(b, r.Total, csg, crds, sol, total);
    }
}
