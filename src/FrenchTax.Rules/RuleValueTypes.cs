using System.Text.Json;
using FrenchTax.Rules.Values;

namespace FrenchTax.Rules;

/// <summary>Maps the "valueType" names used in the rules files to C# types.</summary>
public static class RuleValueTypes
{
    /// <summary>Value type for rules the engine does not read yet; resolve them as <see cref="JsonElement"/>.</summary>
    public const string Json = "Json";

    private static readonly Dictionary<string, Type> Map = new(StringComparer.Ordinal)
    {
        [Json] = typeof(JsonElement),
        ["Decimal"] = typeof(decimal),
        [nameof(ProgressiveScale)] = typeof(ProgressiveScale),
        [nameof(HouseholdPartsRule)] = typeof(HouseholdPartsRule),
        [nameof(DecoteParameters)] = typeof(DecoteParameters),
        [nameof(SocialLevyRate)] = typeof(SocialLevyRate),
        [nameof(CorporateTaxRates)] = typeof(CorporateTaxRates),
        [nameof(MicroThresholds)] = typeof(MicroThresholds),
        [nameof(MicroAllowances)] = typeof(MicroAllowances),
        [nameof(MicroSocialRates)] = typeof(MicroSocialRates),
        [nameof(VlRfrTest)] = typeof(VlRfrTest),
    };

    public static IReadOnlyCollection<string> Names => Map.Keys;

    public static bool TryGet(string name, out Type? type) => Map.TryGetValue(name, out type);
}
