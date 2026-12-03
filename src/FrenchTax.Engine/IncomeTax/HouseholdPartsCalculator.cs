using FrenchTax.Engine.Calculation;
using FrenchTax.Rules.Values;

namespace FrenchTax.Engine.IncomeTax;

/// <summary>Quotient familial: number of parts of a household (rule ir.qf.parts).</summary>
public static class HouseholdPartsCalculator
{
    public const string RuleId = "ir.qf.parts";

    public static HouseholdParts Compute(CalculationContext ctx, Household household)
    {
        Validate(household);
        var rule = ctx.Resolve<HouseholdPartsRule>(RuleId);
        var r = rule.Value;
        var vid = rule.Version.VersionId;

        var baseHalf = household.IsJointTaxation ? r.CoupleBaseHalfParts : r.SingleBaseHalfParts;
        ctx.Step("Parts de base", household.IsJointTaxation ? "couple soumis à imposition commune" : "personne seule", baseHalf / 2m, vid);

        var n = household.DependentChildren;
        var childrenHalf = Math.Min(n, 2) * r.FirstTwoChildrenHalfPartsEach + Math.Max(0, n - 2) * r.ThirdAndNextChildHalfPartsEach;
        if (n > 0)
        {
            ctx.Step("Majoration pour enfants à charge",
                $"{Math.Min(n, 2)} × {r.FirstTwoChildrenHalfPartsEach / 2m} part + {Math.Max(0, n - 2)} × {r.ThirdAndNextChildHalfPartsEach / 2m} part",
                childrenHalf / 2m, vid);
        }

        var singleParentHalf = household.SingleParent ? r.SingleParentExtraHalfParts : 0;
        if (singleParentHalf > 0)
        {
            ctx.Step("Majoration parent isolé (case T)", "demi-part supplémentaire", singleParentHalf / 2m, vid);
        }

        var parts = new HouseholdParts(baseHalf, childrenHalf, singleParentHalf);
        ctx.Step("Nombre de parts", "parts de base + majorations", parts.Parts, vid);
        return parts;
    }

    private static void Validate(Household h)
    {
        if (h.DependentChildren < 0 || h.SharedCustodyChildren < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(h), "Children counts cannot be negative.");
        }

        if (h.SharedCustodyChildren > 0)
        {
            throw new UnsupportedCaseException("household.sharedCustody",
                "Enfants en résidence alternée : les quarts de part et leur plafond ne sont pas encore intégrés au moteur.");
        }

        if (h.ClaimsSpecialHalfParts)
        {
            throw new UnsupportedCaseException("household.specialHalfParts",
                "Demi-parts spéciales (invalidité, ancien combattant, case L) : plafonds non vérifiés, calcul non disponible.");
        }

        if (h.Status == FilingStatus.Widowed && h.DependentChildren > 0)
        {
            throw new UnsupportedCaseException("household.widowedWithChildren",
                "Veuf ou veuve avec enfants à charge : règles de parts spécifiques non encore vérifiées.");
        }

        if (h.SingleParent && (h.IsJointTaxation || h.DependentChildren == 0))
        {
            throw new UnsupportedCaseException("household.singleParentInvalid",
                "La majoration parent isolé suppose une personne imposée seule ayant au moins un enfant à charge.");
        }
    }
}
