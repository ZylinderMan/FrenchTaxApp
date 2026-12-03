using FrenchTax.Engine.Calculation;
using FrenchTax.Engine.IncomeTax;
using FrenchTax.Engine.SocialLevies;
using static FrenchTax.Engine.Calculation.CalculationContext;

namespace FrenchTax.Engine.CapitalIncome;

/// <param name="GrossDividends">Gross dividends received in the tax year.</param>
/// <param name="PaymentDate">Payment date; it must fall in the tax year and sets the social-levy rate.</param>
/// <param name="Household">Tax household, for the scale option.</param>
/// <param name="OtherTaxableIncome">The household's other net taxable income, for the scale option.</param>
/// <param name="EligibleForAllowance">Whether the 40 % allowance applies (distributions by companies subject to IS).</param>
public sealed record DividendInput(
    decimal GrossDividends,
    DateOnly PaymentDate,
    Household Household,
    decimal OtherTaxableIncome,
    bool EligibleForAllowance = true);

public enum DividendOption
{
    FlatTax,
    ProgressiveScale,
}

public sealed record DividendOptionResult(decimal TaxableBase, decimal IncomeTax, decimal SocialLevies, decimal Total, decimal NetDividends);

public sealed record DividendResult(DividendOptionResult FlatTax, DividendOptionResult ProgressiveScale, DividendOption Cheaper, decimal Difference);

/// <summary>
/// Compares the PFU (12.8 % income tax + social levies) with the global option for the progressive scale
/// (40 % allowance). The scale-option income tax is the difference between two full income-tax runs.
/// </summary>
public static class DividendTaxCalculator
{
    public static CalculationResult<DividendResult> Calculate(RuleResolver resolver, RuleQuery query, DividendInput input) =>
        CalculationRunner.Run(resolver, query, ctx => Compute(ctx, input));

    public static DividendResult Compute(CalculationContext ctx, DividendInput input)
    {
        if (input.PaymentDate.Year != ctx.TaxYear)
        {
            throw new UnsupportedCaseException("dividends.yearMismatch",
                $"Dividendes versés le {input.PaymentDate:dd/MM/yyyy} : ils relèvent des revenus {input.PaymentDate.Year}, pas {ctx.TaxYear}.");
        }

        var gross = Math.Max(0m, input.GrossDividends);
        ctx.Step("Dividendes bruts", "saisis", gross);

        SocialLevyResult levies;
        using (ctx.Scope("Prélèvements sociaux"))
        {
            levies = SocialLeviesCalculator.Compute(ctx, new SocialLevyInput(CapitalIncomeCategory.InvestmentIncome, gross, input.PaymentDate));
        }

        DividendOptionResult flat;
        using (ctx.Scope("PFU"))
        {
            var pfu = ctx.Resolve<decimal>("pfu.incomeTax");
            var ir = ctx.Step("Impôt sur le revenu forfaitaire", $"{Eur(gross)} × {Pct(pfu.Value)}", gross * pfu.Value, pfu.Version.VersionId);
            flat = new DividendOptionResult(gross, ir, levies.Total, ir + levies.Total, gross - ir - levies.Total);
            ctx.Step("Total PFU", $"{Eur(ir)} + {Eur(levies.Total)}", flat.Total);
        }

        DividendOptionResult scale;
        using (ctx.Scope("Option barème"))
        {
            var taxable = gross;
            if (input.EligibleForAllowance)
            {
                var allowance = ctx.Resolve<decimal>("ir.dividends.allowance40");
                taxable = ctx.Step("Dividendes après abattement", $"{Eur(gross)} × (1 − {Pct(allowance.Value)})", gross * (1m - allowance.Value), allowance.Version.VersionId);
            }

            decimal without, with;
            using (ctx.Scope("IR sans les dividendes"))
            {
                without = IncomeTaxCalculator.Compute(ctx, new IncomeTaxInput(input.Household, input.OtherTaxableIncome)).NetTax;
            }

            using (ctx.Scope("IR avec les dividendes"))
            {
                with = IncomeTaxCalculator.Compute(ctx, new IncomeTaxInput(input.Household, input.OtherTaxableIncome + taxable)).NetTax;
            }

            var ir = ctx.Step("Impôt supplémentaire dû aux dividendes", $"{Eur(with)} − {Eur(without)}", with - without);
            scale = new DividendOptionResult(taxable, ir, levies.Total, ir + levies.Total, gross - ir - levies.Total);
            ctx.Step("Total option barème", $"{Eur(ir)} + {Eur(levies.Total)}", scale.Total);
        }

        ctx.Warn("dividends.csgDeductible",
            "Option barème : la CSG déductible (6,8 %) n'est pas encore prise en compte (année d'imputation à confirmer) ; l'avantage du barème peut être légèrement sous-estimé.");
        ctx.Warn("dividends.globalOption",
            "L'option pour le barème est globale : elle s'applique à tous les revenus de capitaux mobiliers et plus-values du foyer de l'année.");

        var cheaper = scale.Total < flat.Total ? DividendOption.ProgressiveScale : DividendOption.FlatTax;
        return new DividendResult(flat, scale, cheaper, Math.Abs(flat.Total - scale.Total));
    }
}
