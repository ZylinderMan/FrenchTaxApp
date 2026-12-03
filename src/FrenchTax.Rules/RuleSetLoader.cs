using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FrenchTax.Rules;

/// <summary>
/// Loads a knowledge-base directory (e.g. rules/fr): every *.json file except the three registry files is a
/// category file. sources.json, tax-years.json and backlog.json have their own shapes.
/// </summary>
public static class RuleSetLoader
{
    public const string SourcesFile = "sources.json";
    public const string TaxYearsFile = "tax-years.json";
    public const string BacklogFile = "backlog.json";

    public static RuleSet LoadFromDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"Rules directory not found: {directory}");
        }

        var files = Directory.GetFiles(directory, "*.json").OrderBy(Path.GetFileName, StringComparer.Ordinal).ToList();
        var rules = new List<RuleDefinition>();
        var sources = new List<Source>();
        var taxYears = new List<TaxYearInfo>();
        var errors = new List<string>();

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var bytes = File.ReadAllBytes(file);
            sha.AppendData(Encoding.UTF8.GetBytes(name));
            sha.AppendData(bytes);

            try
            {
                switch (name)
                {
                    case SourcesFile:
                        sources.AddRange(Parse<SourcesFileDto>(bytes).Sources);
                        break;
                    case TaxYearsFile:
                        taxYears.AddRange(Parse<TaxYearsFileDto>(bytes).TaxYears);
                        break;
                    case BacklogFile:
                        break;
                    default:
                        var category = Parse<CategoryFileDto>(bytes);
                        rules.AddRange(category.Rules.Select(r => r.ToModel(category.Category)));
                        break;
                }
            }
            catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
            {
                errors.Add($"{name}: {ex.Message}");
            }
        }

        return new RuleSet(rules, sources, taxYears, Convert.ToHexStringLower(sha.GetHashAndReset()), errors);
    }

    private static T Parse<T>(byte[] bytes) =>
        JsonSerializer.Deserialize<T>(bytes, RuleJson.Options) ?? throw new JsonException("Empty document.");

    private sealed record SourcesFileDto(List<Source> Sources);

    private sealed record TaxYearsFileDto(List<TaxYearInfo> TaxYears);

    private sealed record CategoryFileDto(string Category, List<RuleDto> Rules);

    private sealed record RuleDto(
        string Id,
        string Name,
        string Unit,
        string ValueType,
        List<VersionDto> Versions,
        string? Description = null,
        List<string>? LegalBasis = null)
    {
        public RuleDefinition ToModel(string category) => new()
        {
            Id = Id,
            Category = category,
            Name = Name,
            Description = Description,
            Unit = Unit,
            ValueType = ValueType,
            LegalBasis = LegalBasis ?? [],
            Versions = Versions.Select(v => v.ToModel()).ToList(),
        };
    }

    private sealed record VersionDto(
        string VersionId,
        Applicability Applicability,
        JsonElement Value,
        Verification Verification,
        LegalStatus LegalStatus,
        List<string> SourceIds,
        List<string>? Eligibility = null,
        List<string>? Exceptions = null,
        List<RuleExample>? Examples = null,
        string? Notes = null)
    {
        public RuleVersion ToModel() => new()
        {
            VersionId = VersionId,
            Applicability = Applicability,
            Value = Value.Clone(),
            Verification = Verification,
            LegalStatus = LegalStatus,
            SourceIds = SourceIds,
            Eligibility = Eligibility ?? [],
            Exceptions = Exceptions ?? [],
            Examples = Examples ?? [],
            Notes = Notes,
        };
    }
}
