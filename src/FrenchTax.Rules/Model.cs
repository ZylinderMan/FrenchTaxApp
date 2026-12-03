using System.Text.Json;

namespace FrenchTax.Rules;

/// <summary>How strongly a rule version has been checked against its sources.</summary>
public enum Verification
{
    /// <summary>Read on a government page (service-public, impots.gouv, BOFiP, Legifrance, URSSAF).</summary>
    Official,
    /// <summary>Professional source citing the legal text; usable with a visible caveat.</summary>
    Secondary,
    /// <summary>Not confirmed; refused by default.</summary>
    Unverified,
}

/// <summary>Legal status of the text a rule version comes from.</summary>
public enum LegalStatus
{
    Enacted,
    Bill,
    Repealed,
}

/// <summary>The event the law attaches a rule to.</summary>
public enum Trigger
{
    /// <summary>The income year (année des revenus). Matched against <see cref="RuleQuery.TaxYear"/>.</summary>
    TaxYear,
    PaymentDate,
    TransactionDate,
    FinancialYearOpen,
    FinancialYearEnd,
    CreationDate,
    AcquisitionDate,
    SaleDate,
}

/// <summary>Whether the rule set for an income year is final or still depends on an unpassed law.</summary>
public enum TaxYearStatus
{
    Final,
    Provisional,
}

/// <summary>A source document in the registry (rules/fr/sources.json).</summary>
public sealed record Source(
    string Id,
    string Title,
    string? Url,
    string Publisher,
    string Consulted,
    string Kind,
    string? PageDate = null);

/// <summary>Status of one income year in rules/fr/tax-years.json.</summary>
public sealed record TaxYearInfo(int Year, TaxYearStatus Status, string? FinanceLaw = null, string? Note = null);

/// <summary>A worked example attached to a rule version. Rules integrity tests replay the ones the engine supports.</summary>
public sealed record RuleExample(JsonElement Input, JsonElement Expected, string? Description = null, string? SourceId = null);

/// <summary>
/// The window in which a rule version applies. For <see cref="Trigger.TaxYear"/> the bounds are years ("2025");
/// for every other trigger they are ISO dates ("2026-01-01"). A null bound is open.
/// </summary>
public sealed record Applicability(Trigger Trigger, string? From, string? To)
{
    public bool IsYearBased => Trigger == Trigger.TaxYear;

    public int? FromYear => IsYearBased && From is not null ? int.Parse(From, System.Globalization.CultureInfo.InvariantCulture) : null;
    public int? ToYear => IsYearBased && To is not null ? int.Parse(To, System.Globalization.CultureInfo.InvariantCulture) : null;
    public DateOnly? FromDate => !IsYearBased && From is not null ? DateOnly.ParseExact(From, "yyyy-MM-dd") : null;
    public DateOnly? ToDate => !IsYearBased && To is not null ? DateOnly.ParseExact(To, "yyyy-MM-dd") : null;

    public bool Matches(int taxYear) =>
        IsYearBased && (FromYear is null || taxYear >= FromYear) && (ToYear is null || taxYear <= ToYear);

    public bool Matches(DateOnly date) =>
        !IsYearBased && (FromDate is null || date >= FromDate) && (ToDate is null || date <= ToDate);

    /// <summary>True when the two windows share at least one year or day (same trigger only).</summary>
    public bool Overlaps(Applicability other)
    {
        if (Trigger != other.Trigger)
        {
            return false;
        }

        if (IsYearBased)
        {
            var aFrom = FromYear ?? int.MinValue; var aTo = ToYear ?? int.MaxValue;
            var bFrom = other.FromYear ?? int.MinValue; var bTo = other.ToYear ?? int.MaxValue;
            return aFrom <= bTo && bFrom <= aTo;
        }

        var dFrom = FromDate ?? DateOnly.MinValue; var dTo = ToDate ?? DateOnly.MaxValue;
        var eFrom = other.FromDate ?? DateOnly.MinValue; var eTo = other.ToDate ?? DateOnly.MaxValue;
        return dFrom <= eTo && eFrom <= dTo;
    }

    public override string ToString() => $"{Trigger} [{From ?? "…"} → {To ?? "…"}]";
}

/// <summary>One value of a rule, with its own window, verification status and sources.</summary>
public sealed class RuleVersion
{
    public required string VersionId { get; init; }
    public required Applicability Applicability { get; init; }
    public required JsonElement Value { get; init; }
    public required Verification Verification { get; init; }
    public required LegalStatus LegalStatus { get; init; }
    public required IReadOnlyList<string> SourceIds { get; init; }
    public IReadOnlyList<string> Eligibility { get; init; } = [];
    public IReadOnlyList<string> Exceptions { get; init; } = [];
    public IReadOnlyList<RuleExample> Examples { get; init; } = [];
    public string? Notes { get; init; }

    /// <summary>Deserialises <see cref="Value"/> into the rule's declared value type.</summary>
    public T GetValue<T>() => Value.Deserialize<T>(RuleJson.Options)
        ?? throw new InvalidOperationException($"Rule version '{VersionId}' has a null value.");
}

/// <summary>A tax rule: identity, legal basis and its dated versions.</summary>
public sealed class RuleDefinition
{
    public required string Id { get; init; }
    public required string Category { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public required string Unit { get; init; }

    /// <summary>Name of the C# value type in <see cref="Values"/>, or "Json" when the engine does not read it yet.</summary>
    public required string ValueType { get; init; }

    public IReadOnlyList<string> LegalBasis { get; init; } = [];
    public required IReadOnlyList<RuleVersion> Versions { get; init; }
}
