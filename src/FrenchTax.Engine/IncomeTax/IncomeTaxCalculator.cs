using FrenchTax.Engine.Calculation;
using FrenchTax.Rules.Values;
using static FrenchTax.Engine.Calculation.CalculationContext;

namespace FrenchTax.Engine.IncomeTax;

/// <summary>Input: the household and its net taxable income (revenu net imposable / revenu net global imposable).</summary>
public sealed record IncomeTaxInput(Household Household, decimal TaxableIncome);

/// <summary>Income tax from the scale, after family-quotient cap and décote, before reductions and credits.</summary>
public sealed record IncomeTaxResult(
    decimal TaxableIncome,
    decimal Parts,
    decimal BaseParts,
    decimal TaxWithAllParts,
    decimal TaxWithBaseParts,
    decimal FamilyQuotientCap,
    bool FamilyQuotientCapApplied,
    decimal TaxAfterFamilyQuotient,
    decimal Decote,
    decimal NetTax,
    decimal MarginalRate,
    decimal AverageRate);

/// <summary>
/// Impôt sur le revenu (CGI art. 197): scale per part, capping of the family-quotient advantage, décote.
/// Amounts are kept to the cent; rounding to the euro is a presentation step (rule ir.rounding is unverified).
/// Not included yet: tax reductions and credits, CEHR/CDHR, the minimum collection threshold.
/// </summary>
public static class IncomeTaxCalculator
{
    public static CalculationResult<IncomeTaxResult> Calculate(RuleResolver resolver, RuleQuery query, IncomeTaxInput input) =>
        CalculationRunner.Run(resolver, query, ctx => Compute(ctx, input));

    public static IncomeTaxResult Compute(CalculationContext ctx, IncomeTaxInput input)
    {
        var income = Math.Max(0m, input.TaxableIncome);
        ctx.Step("Revenu net imposable", "saisi", income);

        var parts = HouseholdPartsCalculator.Compute(ctx, input.Household);
        var scale = ctx.Resolve<ProgressiveScale>("ir.scale");
        var sid = scale.Version.VersionId;

        var taxAll = ctx.Step("Impôt brut avec toutes les parts",
            $"barème({Eur(income)} / {parts.Parts}) × {parts.Parts}",
            ScaleMath.Apply(scale.Value, income / parts.Parts) * parts.Parts, sid);

        var taxBase = taxAll;
        var cap = 0m;
        var capApplied = false;
        var taxAfterQf = taxAll;

        if (parts.ExtraHalfParts > 0)
        {
            taxBase = ctx.Step("Impôt brut avec les seules parts de base",
                $"barème({Eur(income)} / {parts.BaseParts}) × {parts.BaseParts}",
                ScaleMath.Apply(scale.Value, income / parts.BaseParts) * parts.BaseParts, sid);

            cap = FamilyQuotientCap(ctx, input.Household, parts);
            var advantage = ctx.Step("Avantage procuré par les demi-parts supplémentaires", $"{Eur(taxBase)} − {Eur(taxAll)}", taxBase - taxAll);
            capApplied = advantage > cap;
            taxAfterQf = ctx.Step("Impôt après plafonnement du quotient familial",
                capApplied ? $"avantage plafonné : {Eur(taxBase)} − {Eur(cap)}" : "avantage inférieur au plafond",
                capApplied ? taxBase - cap : taxAll);
        }

        var decote = Decote(ctx, input.Household, taxAfterQf);
        var net = ctx.Step("Impôt net (avant réductions et crédits)", $"{Eur(taxAfterQf)} − {Eur(decote)}", Math.Max(0m, taxAfterQf - decote));

        var quotientForRate = income / (capApplied ? parts.BaseParts : parts.Parts);
        var marginal = ctx.Step("Taux marginal d'imposition", $"tranche de {Eur(quotientForRate)} par part", ScaleMath.MarginalRate(scale.Value, quotientForRate), sid);
        var average = income == 0m ? 0m : net / income;

        ctx.Warn("ir.scope", "Réductions et crédits d'impôt, CEHR/CDHR et seuil de mise en recouvrement non inclus à ce stade.");
        return new IncomeTaxResult(income, parts.Parts, parts.BaseParts, taxAll, taxBase, cap, capApplied, taxAfterQf, decote, net, marginal, average);
    }

    private static decimal FamilyQuotientCap(CalculationContext ctx, Household household, HouseholdParts parts)
    {
        var general = ctx.Resolve<decimal>("ir.qf.cap.halfpart");
        if (!household.SingleParent)
        {
            return ctx.Step("Plafond de l'avantage", $"{parts.ExtraHalfParts} demi-part(s) × {Eur(general.Value)}",
                parts.ExtraHalfParts * general.Value, general.Version.VersionId);
        }

        // Single parent: the two half-parts attached to the first child (its own + case T) share one cap;
        // every further half-part follows the general cap (SP-F1419: 4 262 € for one child, 6 069 € for two).
        var firstChild = ctx.Resolve<decimal>("ir.qf.cap.singleParentFirstChild");
        const int firstChildHalfParts = 2;
        var others = parts.ExtraHalfParts - firstChildHalfParts;
        return ctx.Step("Plafond de l'avantage (parent isolé)",
            $"{Eur(firstChild.Value)} pour le premier enfant + {others} demi-part(s) × {Eur(general.Value)}",
            firstChild.Value + Math.Max(0, others) * general.Value, firstChild.Version.VersionId);
    }

    private static decimal Decote(CalculationContext ctx, Household household, decimal tax)
    {
        var rule = ctx.Resolve<DecoteParameters>("ir.decote");
        var ceiling = household.IsJointTaxation ? rule.Value.Couple : rule.Value.Single;
        var raw = ceiling - rule.Value.Rate * tax;
        var decote = raw <= 0m ? 0m : Math.Min(raw, tax);
        return ctx.Step("Décote", $"max(0 ; {Eur(ceiling)} − {Pct(rule.Value.Rate)} × {Eur(tax)}), plafonnée à l'impôt", decote, rule.Version.VersionId);
    }
}
