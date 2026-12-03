using System.Text.Json;

namespace FrenchTax.Rules.Tests;

/// <summary>Checks that the shipped knowledge base is internally consistent. A failure here blocks a rules change.</summary>
public class KnowledgeBaseIntegrityTests
{
    [Fact]
    public void Rule_set_loads_and_passes_validation()
    {
        var errors = RuleSetValidator.Validate(TestRules.Set);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void Rule_set_hash_is_stable_across_loads()
    {
        var again = RuleSetLoader.LoadFromDirectory(TestRules.Directory);
        Assert.Equal(TestRules.Set.Hash, again.Hash);
        Assert.Equal(64, again.Hash.Length);
    }

    [Theory]
    [InlineData("ir.scale", "ProgressiveScale")]
    [InlineData("ir.qf.parts", "HouseholdPartsRule")]
    [InlineData("ir.qf.cap.halfpart", "Decimal")]
    [InlineData("ir.qf.cap.singleParentFirstChild", "Decimal")]
    [InlineData("ir.decote", "DecoteParameters")]
    [InlineData("ps.rate.placement", "SocialLevyRate")]
    [InlineData("ps.rate.patrimoine", "SocialLevyRate")]
    [InlineData("ps.rate.maintained", "SocialLevyRate")]
    [InlineData("pfu.incomeTax", "Decimal")]
    [InlineData("ir.dividends.allowance40", "Decimal")]
    [InlineData("is.rates", "CorporateTaxRates")]
    [InlineData("micro.thresholds", "MicroThresholds")]
    [InlineData("micro.allowances", "MicroAllowances")]
    [InlineData("micro.social.rates", "MicroSocialRates")]
    [InlineData("micro.vl.rfrTest", "VlRfrTest")]
    public void Rules_used_by_the_engine_exist_with_a_typed_value(string id, string valueType)
    {
        var rule = TestRules.Set.FindRule(id);
        Assert.NotNull(rule);
        Assert.Equal(valueType, rule.ValueType);
    }

    [Fact]
    public void Every_version_records_a_consultation_date_through_its_sources()
    {
        foreach (var rule in TestRules.Set.Rules)
        {
            foreach (var version in rule.Versions)
            {
                foreach (var sourceId in version.SourceIds)
                {
                    var source = TestRules.Set.FindSource(sourceId);
                    Assert.NotNull(source);
                    Assert.False(string.IsNullOrWhiteSpace(source.Consulted), $"{sourceId} has no consultation date");
                }
            }
        }
    }

    [Fact]
    public void Tax_year_2026_is_provisional_and_2025_final()
    {
        Assert.Equal(TaxYearStatus.Final, TestRules.Set.GetTaxYearStatus(2025));
        Assert.Equal(TaxYearStatus.Provisional, TestRules.Set.GetTaxYearStatus(2026));
        Assert.Equal(TaxYearStatus.Provisional, TestRules.Set.GetTaxYearStatus(2030));
    }

    [Fact]
    public void Bills_are_never_marked_official()
    {
        var bills = TestRules.Set.Rules.SelectMany(r => r.Versions).Where(v => v.LegalStatus == LegalStatus.Bill).ToList();
        Assert.NotEmpty(bills);
        Assert.All(bills, v => Assert.NotEqual(Verification.Official, v.Verification));
    }

    [Fact]
    public void Validator_reports_overlaps_unknown_sources_and_bad_values()
    {
        static RuleVersion V(string id, string? from, string? to, string value, string source = "S1") => new()
        {
            VersionId = id,
            Applicability = new Applicability(Trigger.TaxYear, from, to),
            Value = JsonDocument.Parse(value).RootElement.Clone(),
            Verification = Verification.Secondary,
            LegalStatus = LegalStatus.Enacted,
            SourceIds = [source],
        };

        var rule = new RuleDefinition
        {
            Id = "x.rate",
            Category = "test",
            Name = "Test",
            Unit = "rate",
            ValueType = "Decimal",
            Versions = [V("x.rate@a", "2024", "2025", "0.1"), V("x.rate@b", "2025", null, "\"oops\"", "MISSING")],
        };
        var set = new RuleSet([rule], [new Source("S1", "t", null, "p", "2026-12-03", "secondary")], [], "h");

        var errors = RuleSetValidator.Validate(set);

        Assert.Contains(errors, e => e.Contains("overlap", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("unknown source 'MISSING'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("does not match Decimal", StringComparison.Ordinal));
    }
}
