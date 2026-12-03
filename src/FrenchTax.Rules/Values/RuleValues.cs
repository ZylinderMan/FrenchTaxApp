using System.Text.Json.Serialization;

namespace FrenchTax.Rules.Values;

// Typed shapes of rule values. A rule's "valueType" names one of these records; the integrity tests check that
// every version of that rule deserialises into it. Property names map to the camelCase JSON keys.

/// <summary>One bracket of a progressive scale. <see cref="To"/> is null for the top bracket.</summary>
public sealed record ScaleBracket(decimal From, decimal? To, decimal Rate);

/// <summary>A progressive scale (barème), serialised as a JSON array of brackets.</summary>
[JsonConverter(typeof(ProgressiveScaleConverter))]
public sealed record ProgressiveScale(IReadOnlyList<ScaleBracket> Brackets);

/// <summary>Number-of-parts rule, in half-parts to keep arithmetic exact.</summary>
public sealed record HouseholdPartsRule(
    int SingleBaseHalfParts,
    int CoupleBaseHalfParts,
    int FirstTwoChildrenHalfPartsEach,
    int ThirdAndNextChildHalfPartsEach,
    int SingleParentExtraHalfParts);

/// <summary>Décote: ceiling − rate × gross tax, with a ceiling for single filers and one for joint filers.</summary>
public sealed record DecoteParameters(decimal Single, decimal Couple, decimal Rate);

/// <summary>Social-levy rate and its components.</summary>
public sealed record SocialLevyRate(decimal Total, decimal Csg, decimal Crds, decimal Solidarity);

/// <summary>IS standard and reduced rates (CGI art. 219).</summary>
public sealed record CorporateTaxRates(
    decimal StandardRate,
    decimal ReducedRate,
    decimal ReducedBandPer12Months,
    decimal TurnoverLimit,
    bool TurnoverTestAtGroupLevel);

/// <summary>Micro regime turnover ceilings.</summary>
public sealed record MicroThresholds(
    decimal SalesAndLodging,
    [property: JsonPropertyName("servicesAndBNC")] decimal ServicesAndBnc,
    decimal UnclassifiedTouristLets);

/// <summary>Micro regime flat allowances (abattements) and the minimum allowance.</summary>
public sealed record MicroAllowances(decimal Sales, decimal BicServices, decimal Bnc, decimal Minimum);

/// <summary>Rates for one micro activity: social contributions, CFP and versement libératoire.</summary>
public sealed record MicroActivityRates(decimal Social, decimal Cfp, decimal Vl);

/// <summary>Micro contribution rates by activity.</summary>
public sealed record MicroSocialRates(
    MicroActivityRates Sales,
    MicroActivityRates BicServicesCommercant,
    MicroActivityRates BicServicesArtisan,
    [property: JsonPropertyName("bncSSI")] MicroActivityRates BncSsi,
    [property: JsonPropertyName("bncCIPAV")] MicroActivityRates BncCipav);

/// <summary>Versement libératoire eligibility: reference tax income (RFR) of a given year, per part.</summary>
public sealed record VlRfrTest(int RfrYear, decimal PerPart);
