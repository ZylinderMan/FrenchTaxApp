using FrenchTax.Engine.Calculation;

namespace FrenchTax.Engine.Tests;

internal static class EngineFixture
{
    public static TaxEngine Sut { get; } = new(TestRules.Set);

    public static RuleQuery Year2025 { get; } = new(2025);

    public static T Ok<T>(CalculationResult<T> result)
    {
        Assert.True(result.IsComputed, "Not computed: " + string.Join(" | ", result.Warnings.Select(w => $"{w.Code}: {w.Message}")));
        return result.Output!;
    }

    /// <summary>Whole-euro rounding used only to compare with official examples, which are published rounded.</summary>
    public static decimal Euro(decimal amount) => Math.Round(amount, 0, MidpointRounding.AwayFromZero);
}
