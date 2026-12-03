using System.Text.Json;

namespace FrenchTax.Rules;

/// <summary>
/// Integrity checks run on every build by the rules tests: a rule set that fails any of them must not ship.
/// </summary>
public static class RuleSetValidator
{
    public static IReadOnlyList<string> Validate(RuleSet set)
    {
        var errors = new List<string>(set.LoadErrors);

        errors.AddRange(set.DuplicateRuleIds.Select(id => $"Duplicate rule id '{id}'."));

        var versionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in set.Rules)
        {
            if (rule.Versions.Count == 0)
            {
                errors.Add($"{rule.Id}: no versions.");
            }

            if (!RuleValueTypes.TryGet(rule.ValueType, out var valueType))
            {
                errors.Add($"{rule.Id}: unknown valueType '{rule.ValueType}'.");
            }

            if (rule.Versions.Select(v => v.Applicability.IsYearBased).Distinct().Count() > 1)
            {
                errors.Add($"{rule.Id}: mixes year-based and date-based versions; split the rule.");
            }

            foreach (var version in rule.Versions)
            {
                var where = $"{rule.Id} / {version.VersionId}";
                if (!versionIds.Add(version.VersionId))
                {
                    errors.Add($"{where}: duplicate version id.");
                }

                if (!version.VersionId.StartsWith(rule.Id + "@", StringComparison.Ordinal))
                {
                    errors.Add($"{where}: version id must start with '{rule.Id}@'.");
                }

                if (version.SourceIds.Count == 0)
                {
                    errors.Add($"{where}: no source.");
                }

                errors.AddRange(version.SourceIds
                    .Where(s => set.FindSource(s) is null)
                    .Select(s => $"{where}: unknown source '{s}'."));

                if (version.Verification == Verification.Official
                    && version.SourceIds.All(s => set.FindSource(s)?.Kind != "official"))
                {
                    errors.Add($"{where}: marked official but cites no official source.");
                }

                CheckBounds(version.Applicability, where, errors);

                if (valueType is not null)
                {
                    try
                    {
                        _ = version.Value.Deserialize(valueType, RuleJson.Options)
                            ?? throw new JsonException("null value");
                    }
                    catch (JsonException ex)
                    {
                        errors.Add($"{where}: value does not match {rule.ValueType}: {ex.Message}");
                    }
                }
            }

            // Two versions with the same legal status may not cover the same period: the resolver would be ambiguous.
            var byStatus = rule.Versions.GroupBy(v => v.LegalStatus == LegalStatus.Bill);
            foreach (var group in byStatus)
            {
                var list = group.ToList();
                for (var i = 0; i < list.Count; i++)
                {
                    for (var j = i + 1; j < list.Count; j++)
                    {
                        if (list[i].Applicability.Overlaps(list[j].Applicability))
                        {
                            errors.Add($"{rule.Id}: versions '{list[i].VersionId}' and '{list[j].VersionId}' overlap.");
                        }
                    }
                }
            }
        }

        foreach (var source in set.Sources)
        {
            if (source.Kind is not ("official" or "secondary" or "unverified"))
            {
                errors.Add($"Source '{source.Id}': unknown kind '{source.Kind}'.");
            }
        }

        return errors;
    }

    private static void CheckBounds(Applicability a, string where, List<string> errors)
    {
        try
        {
            if (a.IsYearBased)
            {
                if (a.FromYear > a.ToYear)
                {
                    errors.Add($"{where}: window starts after it ends.");
                }
            }
            else if (a.FromDate > a.ToDate)
            {
                errors.Add($"{where}: window starts after it ends.");
            }
        }
        catch (FormatException)
        {
            errors.Add($"{where}: bad window bounds {a} (years for taxYear, yyyy-MM-dd otherwise).");
        }
    }
}
