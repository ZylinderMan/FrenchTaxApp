using System.Text.Json;
using FrenchTax.Rules.Values;

namespace FrenchTax.Rules.Tests;

/// <summary>Tax-year isolation, date triggers, scenarios and the verification policy.</summary>
public class RuleResolverTests
{
    private readonly RuleResolver _resolver = TestRules.Resolver;

    [Fact]
    public void Income_tax_scale_2025_resolves_to_the_enacted_official_version()
    {
        var r = _resolver.Resolve<ProgressiveScale>("ir.scale", new RuleQuery(2025));

        Assert.Equal("ir.scale@2025", r.Version.VersionId);
        Assert.Equal(Verification.Official, r.Version.Verification);
        Assert.False(r.IsFallback);
        Assert.Equal([0m, 0.11m, 0.30m, 0.41m, 0.45m], r.Value.Brackets.Select(b => b.Rate));
        Assert.Equal(11600m, r.Value.Brackets[1].From);
        Assert.Null(r.Value.Brackets[^1].To);
    }

    [Fact]
    public void A_year_without_an_enacted_scale_fails_in_strict_mode()
    {
        var ex = Assert.Throws<RuleResolutionException>(() => _resolver.Resolve<ProgressiveScale>("ir.scale", new RuleQuery(2026)));
        Assert.Equal(ResolutionFailure.NoApplicableVersion, ex.Reason);
    }

    [Fact]
    public void Last_enacted_scenario_falls_back_to_2025_scale_for_2026_income()
    {
        var r = _resolver.Resolve<ProgressiveScale>("ir.scale", new RuleQuery(2026, RuleScenario.LastEnacted));
        Assert.Equal("ir.scale@2025", r.Version.VersionId);
        Assert.True(r.IsFallback);
    }

    [Fact]
    public void Draft_law_scenario_uses_the_plf_2027_scale_for_2026_income()
    {
        var r = _resolver.Resolve<ProgressiveScale>("ir.scale", new RuleQuery(2026, RuleScenario.DraftLaw));
        Assert.Equal("ir.scale@2026-plf2027", r.Version.VersionId);
        Assert.Equal(LegalStatus.Bill, r.Version.LegalStatus);
        Assert.Equal(11844m, r.Value.Brackets[1].From);
    }

    [Fact]
    public void Draft_law_scenario_still_uses_enacted_rules_for_a_year_without_bill()
    {
        var r = _resolver.Resolve<ProgressiveScale>("ir.scale", new RuleQuery(2025, RuleScenario.DraftLaw));
        Assert.Equal("ir.scale@2025", r.Version.VersionId);
    }

    [Fact]
    public void Years_before_the_knowledge_base_are_refused_not_guessed()
    {
        var ex = Assert.Throws<RuleResolutionException>(() =>
            _resolver.Resolve<ProgressiveScale>("ir.scale", new RuleQuery(2024, RuleScenario.LastEnacted)));
        Assert.Equal(ResolutionFailure.NoApplicableVersion, ex.Reason);
    }

    [Theory]
    [InlineData("2025-12-31", "ps.rate.placement@to2025", "0.172")]
    [InlineData("2026-01-01", "ps.rate.placement@from2026", "0.186")]
    public void Investment_income_levies_switch_on_the_payment_date(string paid, string expectedVersion, string expectedRate)
    {
        // Phase 1 finding C1: L136-7 income (dividends, interest) follows the payment date, whatever the tax year.
        var r = _resolver.Resolve<SocialLevyRate>("ps.rate.placement", new RuleQuery(2025), DateOnly.Parse(paid, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(expectedVersion, r.Version.VersionId);
        Assert.Equal(decimal.Parse(expectedRate, System.Globalization.CultureInfo.InvariantCulture), r.Value.Total);
    }

    [Theory]
    [InlineData(2024, "0.172")]
    [InlineData(2025, "0.186")]
    [InlineData(2026, "0.186")]
    public void Patrimony_income_levies_switch_on_the_tax_year(int year, string expectedRate)
    {
        // Phase 1 finding C1: L136-6 income (securities gains, LMNP) bears 18.6 % from the taxation of 2025 income.
        var r = _resolver.Resolve<SocialLevyRate>("ps.rate.patrimoine", new RuleQuery(year));
        Assert.Equal(decimal.Parse(expectedRate, System.Globalization.CultureInfo.InvariantCulture), r.Value.Total);
    }

    [Fact]
    public void Date_based_rules_require_an_event_date()
    {
        var ex = Assert.Throws<RuleResolutionException>(() => _resolver.Resolve<SocialLevyRate>("ps.rate.placement", new RuleQuery(2026)));
        Assert.Equal(ResolutionFailure.EventDateRequired, ex.Reason);
    }

    [Fact]
    public void Unverified_rules_are_refused_by_default_and_allowed_on_opt_in()
    {
        var strict = Assert.Throws<RuleResolutionException>(() => _resolver.Resolve<JsonElement>("vat.rates", new RuleQuery(2026)));
        Assert.Equal(ResolutionFailure.UnverifiedRefused, strict.Reason);

        var indicative = _resolver.Resolve<JsonElement>("vat.rates", new RuleQuery(2026, Policy: RulePolicy.Indicative));
        Assert.Equal(Verification.Unverified, indicative.Version.Verification);
    }

    [Fact]
    public void Requesting_the_wrong_value_type_fails()
    {
        var ex = Assert.Throws<RuleResolutionException>(() => _resolver.Resolve<decimal>("ir.scale", new RuleQuery(2025)));
        Assert.Equal(ResolutionFailure.ValueTypeMismatch, ex.Reason);
    }

    [Fact]
    public void Unknown_rules_fail()
    {
        var ex = Assert.Throws<RuleResolutionException>(() => _resolver.Resolve<decimal>("does.not.exist", new RuleQuery(2025)));
        Assert.Equal(ResolutionFailure.UnknownRule, ex.Reason);
    }
}
