using System.Globalization;
using FrenchTax.Rules;

namespace FrenchTax.Engine.Calculation;

/// <summary>A case the engine deliberately does not handle because its rules are missing or unverified.</summary>
public sealed class UnsupportedCaseException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// Collects everything a calculation touches: resolved rules, trace steps, warnings and caveats.
/// One context per top-level calculation; nested calculators share it so the trace is complete.
/// </summary>
public sealed class CalculationContext
{
    private readonly List<CalculationStep> _trace = [];
    private readonly Dictionary<string, RuleUsage> _rules = new(StringComparer.Ordinal);
    private readonly List<CalculationWarning> _warnings = [];
    private readonly Stack<string> _scopes = new();
    private bool _hasCaveat;

    public CalculationContext(RuleResolver resolver, RuleQuery query)
    {
        Resolver = resolver;
        Query = query;
    }

    public RuleResolver Resolver { get; }
    public RuleQuery Query { get; }
    public int TaxYear => Query.TaxYear;

    /// <summary>Resolves a rule, records it as used, and returns the full resolution.</summary>
    public ResolvedRule<T> Resolve<T>(string ruleId, DateOnly? eventDate = null)
    {
        var resolved = Resolver.Resolve<T>(ruleId, Query, eventDate);
        _rules.TryAdd(resolved.Version.VersionId, new RuleUsage(
            resolved.Rule.Id,
            resolved.Rule.Name,
            resolved.Version.VersionId,
            resolved.Version.Verification,
            resolved.Version.LegalStatus,
            resolved.IsFallback,
            resolved.Version.SourceIds));
        if (resolved.IsFallback)
        {
            Warn("rule.fallback", $"Aucune règle adoptée pour {TaxYear} ({resolved.Rule.Name}) : la dernière version adoptée ({resolved.Version.VersionId}) est utilisée à titre provisoire.");
        }

        return resolved;
    }

    /// <summary>Opens a labelled section of the trace (e.g. one option of a comparison).</summary>
    public IDisposable Scope(string label)
    {
        _scopes.Push(label);
        return new ScopeHandle(_scopes);
    }

    public decimal Step(string label, string formula, decimal value, string? ruleVersionId = null)
    {
        var prefix = _scopes.Count == 0 ? string.Empty : string.Join(" › ", _scopes.Reverse()) + " › ";
        _trace.Add(new CalculationStep(prefix + label, formula, value, ruleVersionId));
        return value;
    }

    public void Warn(string code, string message)
    {
        if (!_warnings.Any(w => w.Code == code && w.Message == message))
        {
            _warnings.Add(new CalculationWarning(code, message));
        }
    }

    /// <summary>Records a caveat that lowers a definitive result to "with caveats".</summary>
    public void Caveat(string code, string message)
    {
        _hasCaveat = true;
        Warn(code, message);
    }

    public CalculationResult<T> Complete<T>(T output)
    {
        var status = ComputeStatus();
        return new CalculationResult<T>(output, status, TaxYear, Query.Scenario, Resolver.RuleSet.Hash,
            _trace.ToList(), _rules.Values.ToList(), _warnings.ToList());
    }

    public CalculationResult<T> Fail<T>(string code, string message)
    {
        Warn(code, message);
        return new CalculationResult<T>(default, ResultStatus.NotComputed, TaxYear, Query.Scenario, Resolver.RuleSet.Hash,
            _trace.ToList(), _rules.Values.ToList(), _warnings.ToList());
    }

    private ResultStatus ComputeStatus()
    {
        var used = _rules.Values;
        var status = ResultStatus.Definitive;

        if (_hasCaveat || used.Any(r => r.Verification == Verification.Secondary))
        {
            status = ResultStatus.WithCaveats;
            if (used.Any(r => r.Verification == Verification.Secondary))
            {
                Warn("status.secondary", "Certaines règles proviennent de sources secondaires (non officielles) : à confirmer.");
            }
        }

        if (used.Any(r => r.IsFallback || r.LegalStatus == LegalStatus.Bill))
        {
            status = ResultStatus.Provisional;
            if (used.Any(r => r.LegalStatus == LegalStatus.Bill))
            {
                Warn("status.bill", "Résultat provisoire : simulation fondée sur un projet de loi non adopté.");
            }
        }

        if (Resolver.RuleSet.GetTaxYearStatus(TaxYear) == TaxYearStatus.Provisional)
        {
            status = ResultStatus.Provisional;
            Warn("status.provisionalYear", $"Résultat provisoire : la loi de finances applicable aux revenus {TaxYear} n'est pas définitivement adoptée.");
        }

        if (used.Any(r => r.Verification == Verification.Unverified))
        {
            status = ResultStatus.Indicative;
            Warn("status.indicative", "Résultat indicatif : au moins une règle utilisée n'est pas vérifiée.");
        }

        return status;
    }

    /// <summary>Formats an amount for trace formulas: invariant digits, two decimals, French-style grouping avoided for clarity.</summary>
    public static string Eur(decimal amount) => amount.ToString("0.##", CultureInfo.InvariantCulture) + " €";

    public static string Pct(decimal rate) => (rate * 100m).ToString("0.###", CultureInfo.InvariantCulture) + " %";

    private sealed class ScopeHandle(Stack<string> scopes) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                scopes.Pop();
                _disposed = true;
            }
        }
    }
}

/// <summary>Runs a calculation body and turns missing or refused rules into a "not computed" result.</summary>
public static class CalculationRunner
{
    public static CalculationResult<T> Run<T>(RuleResolver resolver, RuleQuery query, Func<CalculationContext, T> body)
    {
        var context = new CalculationContext(resolver, query);
        try
        {
            return context.Complete(body(context));
        }
        catch (RuleResolutionException ex)
        {
            return context.Fail<T>($"rule.{ex.Reason}", $"Règle « {ex.RuleId} » indisponible : {ex.Message}");
        }
        catch (UnsupportedCaseException ex)
        {
            return context.Fail<T>(ex.Code, ex.Message);
        }
    }
}
