using FrenchTax.Rules;

namespace FrenchTax.Engine.Calculation;

/// <summary>Strength of a result. Ordered from strongest to weakest; a result takes the weakest status of its inputs.</summary>
public enum ResultStatus
{
    /// <summary>Only official, enacted rules for a final tax year. Still an estimate, not a tax assessment.</summary>
    Definitive = 0,
    /// <summary>At least one rule comes from a secondary source, or an eligibility condition is user-declared.</summary>
    WithCaveats = 1,
    /// <summary>The tax year's law is not final, a bill was used, or a later year fell back to an earlier rule.</summary>
    Provisional = 2,
    /// <summary>At least one unverified rule was used (only possible with an explicit opt-in).</summary>
    Indicative = 3,
    /// <summary>The engine could not compute the result; see the warnings.</summary>
    NotComputed = 4,
}

/// <summary>One line of the calculation breakdown shown to the user.</summary>
/// <param name="Label">What is computed, in French.</param>
/// <param name="Formula">The arithmetic, with the values used.</param>
/// <param name="Value">The result of this step.</param>
/// <param name="RuleVersionId">The rule version the step relies on, if any.</param>
public sealed record CalculationStep(string Label, string Formula, decimal Value, string? RuleVersionId = null);

/// <summary>A rule version a calculation used, with what the UI needs to cite it.</summary>
public sealed record RuleUsage(
    string RuleId,
    string RuleName,
    string VersionId,
    Verification Verification,
    LegalStatus LegalStatus,
    bool IsFallback,
    IReadOnlyList<string> SourceIds);

/// <summary>Something the user should know about the result.</summary>
/// <param name="Code">Stable code for localisation and tests.</param>
/// <param name="Message">French message.</param>
public sealed record CalculationWarning(string Code, string Message);

/// <summary>Output of a calculator, with its status, breakdown and the rules behind it.</summary>
public sealed record CalculationResult<T>(
    T? Output,
    ResultStatus Status,
    int TaxYear,
    RuleScenario Scenario,
    string RuleSetHash,
    IReadOnlyList<CalculationStep> Trace,
    IReadOnlyList<RuleUsage> RulesUsed,
    IReadOnlyList<CalculationWarning> Warnings)
{
    public bool IsComputed => Status != ResultStatus.NotComputed && Output is not null;
}
