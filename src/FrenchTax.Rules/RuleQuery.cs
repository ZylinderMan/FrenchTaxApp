namespace FrenchTax.Rules;

/// <summary>Which legal texts a calculation may draw on.</summary>
public enum RuleScenario
{
    /// <summary>Only enacted versions whose window covers the query. Fails when the year has no enacted rule.</summary>
    Enacted,

    /// <summary>
    /// As <see cref="Enacted"/>, but when an income year has no enacted version (e.g. 2026 income before the LF 2027),
    /// falls back to the latest earlier enacted version. Results are provisional.
    /// </summary>
    LastEnacted,

    /// <summary>Prefers bill versions (e.g. PLF 2027) where one exists for the year, else enacted. Results are provisional.</summary>
    DraftLaw,
}

/// <summary>What the caller accepts in terms of verification.</summary>
public sealed record RulePolicy(bool AllowUnverified = false)
{
    public static RulePolicy Strict { get; } = new();

    /// <summary>Accepts unverified rules; results are labelled "indicative".</summary>
    public static RulePolicy Indicative { get; } = new(AllowUnverified: true);
}

/// <summary>The fixed context a calculation resolves every rule against.</summary>
/// <param name="TaxYear">Income year (année des revenus).</param>
/// <param name="Scenario">Which legal texts may be used.</param>
/// <param name="Policy">Verification policy; strict by default.</param>
public sealed record RuleQuery(int TaxYear, RuleScenario Scenario = RuleScenario.Enacted, RulePolicy? Policy = null)
{
    public RulePolicy EffectivePolicy => Policy ?? RulePolicy.Strict;
}
