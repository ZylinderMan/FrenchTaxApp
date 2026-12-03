namespace FrenchTax.Rules;

/// <summary>An immutable, loaded knowledge base: rules, sources and tax-year statuses.</summary>
public sealed class RuleSet
{
    private readonly Dictionary<string, RuleDefinition> _rules;
    private readonly Dictionary<string, Source> _sources;
    private readonly Dictionary<int, TaxYearInfo> _taxYears;

    public RuleSet(
        IEnumerable<RuleDefinition> rules,
        IEnumerable<Source> sources,
        IEnumerable<TaxYearInfo> taxYears,
        string hash,
        IReadOnlyList<string>? loadErrors = null)
    {
        Rules = rules.ToList();
        _rules = new Dictionary<string, RuleDefinition>(StringComparer.Ordinal);
        var duplicates = new List<string>();
        foreach (var rule in Rules)
        {
            if (!_rules.TryAdd(rule.Id, rule))
            {
                duplicates.Add(rule.Id);
            }
        }

        _sources = sources.ToDictionary(s => s.Id, StringComparer.Ordinal);
        _taxYears = taxYears.ToDictionary(t => t.Year);
        Hash = hash;
        DuplicateRuleIds = duplicates;
        LoadErrors = loadErrors ?? [];
    }

    /// <summary>SHA-256 of the files the set was loaded from; saved with each simulation for reproducibility.</summary>
    public string Hash { get; }

    public IReadOnlyList<RuleDefinition> Rules { get; }
    public IReadOnlyCollection<Source> Sources => _sources.Values;
    public IReadOnlyCollection<TaxYearInfo> TaxYears => _taxYears.Values;
    public IReadOnlyList<string> DuplicateRuleIds { get; }
    public IReadOnlyList<string> LoadErrors { get; }

    public RuleDefinition? FindRule(string id) => _rules.GetValueOrDefault(id);

    public Source? FindSource(string id) => _sources.GetValueOrDefault(id);

    /// <summary>Status of an income year. Years absent from tax-years.json are treated as provisional.</summary>
    public TaxYearStatus GetTaxYearStatus(int year) =>
        _taxYears.TryGetValue(year, out var info) ? info.Status : TaxYearStatus.Provisional;

    public TaxYearInfo? FindTaxYear(int year) => _taxYears.GetValueOrDefault(year);
}
