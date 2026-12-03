namespace FrenchTax.Rules;

/// <summary>Why a rule could not be resolved.</summary>
public enum ResolutionFailure
{
    UnknownRule,
    NoApplicableVersion,
    EventDateRequired,
    Ambiguous,
    UnverifiedRefused,
    ValueTypeMismatch,
}

public sealed class RuleResolutionException(string ruleId, ResolutionFailure reason, string message)
    : Exception(message)
{
    public string RuleId { get; } = ruleId;
    public ResolutionFailure Reason { get; } = reason;
}

/// <summary>A resolved rule version and its typed value.</summary>
public sealed record ResolvedRule<T>(T Value, RuleDefinition Rule, RuleVersion Version, bool IsFallback);

/// <summary>Selects the single rule version that applies to a query. Pure and deterministic.</summary>
public sealed class RuleResolver(RuleSet ruleSet)
{
    public RuleSet RuleSet { get; } = ruleSet;

    /// <summary>Resolves a rule and deserialises its value.</summary>
    /// <param name="ruleId">Rule identifier, e.g. "ir.scale".</param>
    /// <param name="query">Tax year, scenario and policy.</param>
    /// <param name="eventDate">Required for rules whose trigger is a date (payment, financial year…).</param>
    public ResolvedRule<T> Resolve<T>(string ruleId, RuleQuery query, DateOnly? eventDate = null)
    {
        var rule = RuleSet.FindRule(ruleId)
            ?? throw new RuleResolutionException(ruleId, ResolutionFailure.UnknownRule, $"Unknown rule '{ruleId}'.");

        if (!RuleValueTypes.TryGet(rule.ValueType, out var declared) || declared != typeof(T))
        {
            throw new RuleResolutionException(ruleId, ResolutionFailure.ValueTypeMismatch,
                $"Rule '{ruleId}' declares value type '{rule.ValueType}', requested {typeof(T).Name}.");
        }

        var (version, isFallback) = SelectVersion(rule, query, eventDate);

        if (version.Verification == Verification.Unverified && !query.EffectivePolicy.AllowUnverified)
        {
            throw new RuleResolutionException(ruleId, ResolutionFailure.UnverifiedRefused,
                $"Rule version '{version.VersionId}' is unverified and the policy refuses unverified rules.");
        }

        return new ResolvedRule<T>(version.GetValue<T>(), rule, version, isFallback);
    }

    private static (RuleVersion Version, bool IsFallback) SelectVersion(RuleDefinition rule, RuleQuery query, DateOnly? eventDate)
    {
        var yearBased = rule.Versions.All(v => v.Applicability.IsYearBased);
        if (!yearBased && eventDate is null)
        {
            throw new RuleResolutionException(rule.Id, ResolutionFailure.EventDateRequired,
                $"Rule '{rule.Id}' is date-based ({rule.Versions[0].Applicability.Trigger}); an event date is required.");
        }

        bool Matches(RuleVersion v) => v.Applicability.IsYearBased
            ? v.Applicability.Matches(query.TaxYear)
            : v.Applicability.Matches(eventDate!.Value);

        var matching = rule.Versions.Where(Matches).ToList();
        var enacted = matching.Where(v => v.LegalStatus != LegalStatus.Bill).ToList();
        var bills = matching.Where(v => v.LegalStatus == LegalStatus.Bill).ToList();

        var chosen = query.Scenario == RuleScenario.DraftLaw && bills.Count > 0 ? bills : enacted;
        if (chosen.Count > 1)
        {
            throw new RuleResolutionException(rule.Id, ResolutionFailure.Ambiguous,
                $"Rule '{rule.Id}' has {chosen.Count} versions applicable to the query: {string.Join(", ", chosen.Select(v => v.VersionId))}.");
        }

        if (chosen.Count == 1)
        {
            return (chosen[0], false);
        }

        if (query.Scenario is RuleScenario.LastEnacted or RuleScenario.DraftLaw && yearBased)
        {
            var previous = rule.Versions
                .Where(v => v.LegalStatus == LegalStatus.Enacted && v.Applicability.ToYear is int to && to < query.TaxYear)
                .OrderByDescending(v => v.Applicability.ToYear)
                .FirstOrDefault();
            if (previous is not null)
            {
                return (previous, true);
            }
        }

        var when = yearBased ? $"tax year {query.TaxYear}" : $"date {eventDate:yyyy-MM-dd}";
        throw new RuleResolutionException(rule.Id, ResolutionFailure.NoApplicableVersion,
            $"Rule '{rule.Id}' has no {(query.Scenario == RuleScenario.DraftLaw ? "enacted or bill" : "enacted")} version for {when}.");
    }
}
