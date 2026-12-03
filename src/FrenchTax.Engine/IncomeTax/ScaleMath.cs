using FrenchTax.Rules.Values;

namespace FrenchTax.Engine.IncomeTax;

/// <summary>Pure arithmetic on a progressive scale. No rounding.</summary>
public static class ScaleMath
{
    public static decimal Apply(ProgressiveScale scale, decimal income)
    {
        if (income <= 0m)
        {
            return 0m;
        }

        var tax = 0m;
        foreach (var bracket in scale.Brackets)
        {
            var upper = bracket.To is decimal to ? Math.Min(income, to) : income;
            if (upper > bracket.From)
            {
                tax += (upper - bracket.From) * bracket.Rate;
            }
        }

        return tax;
    }

    /// <summary>Rate of the bracket the income falls in (taux marginal d'imposition).</summary>
    public static decimal MarginalRate(ProgressiveScale scale, decimal income)
    {
        if (income <= 0m)
        {
            return scale.Brackets[0].Rate;
        }

        return scale.Brackets.Last(b => income > b.From).Rate;
    }
}
