using FrenchTax.Engine.Calculation;
using FrenchTax.Engine.IncomeTax;
using static FrenchTax.Engine.Tests.EngineFixture;

namespace FrenchTax.Engine.Tests;

/// <summary>
/// Income tax on 2025 income. Expected values are either official examples (source cited) or computed by hand in the
/// comment from the 2025 scale: 0 % ≤ 11 600; 11 % to 29 579; 30 % to 84 577; 41 % to 181 917; 45 % above.
/// </summary>
public class IncomeTaxTests
{
    private static IncomeTaxResult Tax(Household h, decimal income, RuleQuery? q = null) =>
        Ok(Sut.CalculateIncomeTax(q ?? Year2025, new IncomeTaxInput(h, income)));

    [Fact]
    public void Official_example_single_30000_gives_2103_99()
    {
        // service-public F1419: (29 579 − 11 600) × 11 % + (30 000 − 29 579) × 30 % = 2 103,99 €. Décote: 897 − 45.25 % × 2 103.99 < 0.
        var r = Tax(new Household(FilingStatus.Single), 30000m);
        Assert.Equal(1m, r.Parts);
        Assert.Equal(2103.99m, r.TaxWithAllParts);
        Assert.Equal(0m, r.Decote);
        Assert.Equal(2103.99m, r.NetTax);
        Assert.Equal(0.30m, r.MarginalRate);
    }

    [Fact]
    public void Official_example_married_two_children_90000_gives_9594_with_capped_quotient()
    {
        // service-public F1419: 3 parts → 3 × 2 103.99 = 6 311.97; 2 parts → 2 × 6 603.99 = 13 207.98;
        // advantage 6 896.01 > cap 2 × 1 807 = 3 614 → 13 207.98 − 3 614 = 9 593.98 → 9 594 €.
        var r = Tax(new Household(FilingStatus.Married, DependentChildren: 2), 90000m);
        Assert.Equal(3m, r.Parts);
        Assert.Equal(6311.97m, r.TaxWithAllParts);
        Assert.Equal(13207.98m, r.TaxWithBaseParts);
        Assert.Equal(3614m, r.FamilyQuotientCap);
        Assert.True(r.FamilyQuotientCapApplied);
        Assert.Equal(9593.98m, r.NetTax);
        Assert.Equal(9594m, Euro(r.NetTax));
    }

    [Fact]
    public void Official_example_single_36000_gives_3903_99()
    {
        // service-public F1419 example: (29 579 − 11 600) × 11 % + (36 000 − 29 579) × 30 % = 1 977.69 + 1 926.30 = 3 903.99.
        Assert.Equal(3903.99m, Tax(new Household(FilingStatus.Single), 36000m).NetTax);
    }

    [Theory]
    // Phase 1 finding C3: 25 000 € → 1 474 gross; décote 897 − 0.4525 × 1 474 = 230.015 → 1 243.985 (≈ 1 244).
    [InlineData(25000, 1474, 230.015, 1243.985)]
    // 20 000 € → 924 gross; décote 897 − 418.11 = 478.89 → 445.11 (≈ 445). Saving of a 5 000 € PER: 799 €, not 550 €.
    [InlineData(20000, 924, 478.89, 445.11)]
    // 12 000 € → 44 gross; raw décote 877.09 exceeds the tax, so it is capped at 44 → 0.
    [InlineData(12000, 44, 44, 0)]
    public void Decote_for_a_single_filer(decimal income, decimal gross, decimal decote, decimal net)
    {
        var r = Tax(new Household(FilingStatus.Single), income);
        Assert.Equal(gross, r.TaxAfterFamilyQuotient);
        Assert.Equal(decote, r.Decote);
        Assert.Equal(net, r.NetTax);
    }

    [Fact]
    public void Decote_for_a_couple_uses_the_joint_ceiling()
    {
        // 2 parts, 20 000 per part → 924 × 2 = 1 848; décote 1 483 − 0.4525 × 1 848 = 646.78 → 1 201.22.
        var r = Tax(new Household(FilingStatus.CivilPartnership), 40000m);
        Assert.Equal(1848m, r.TaxAfterFamilyQuotient);
        Assert.Equal(646.78m, r.Decote);
        Assert.Equal(1201.22m, r.NetTax);
    }

    [Fact]
    public void Single_parent_one_child_cap_is_4262()
    {
        // 2 parts → 2 × 2 103.99 = 4 207.98; 1 part → 11 103.99; advantage 6 896.01 > 4 262 → 11 103.99 − 4 262 = 6 841.99.
        var r = Tax(new Household(FilingStatus.Single, DependentChildren: 1, SingleParent: true), 60000m);
        Assert.Equal(2m, r.Parts);
        Assert.Equal(4262m, r.FamilyQuotientCap);
        Assert.Equal(6841.99m, r.NetTax);
    }

    [Fact]
    public void Single_parent_two_children_cap_is_6069()
    {
        // 2.5 parts → 24 000 per part → 1 364 × 2.5 = 3 410; advantage 7 693.99 > 4 262 + 1 807 = 6 069 → 11 103.99 − 6 069 = 5 034.99.
        var r = Tax(new Household(FilingStatus.Divorced, DependentChildren: 2, SingleParent: true), 60000m);
        Assert.Equal(2.5m, r.Parts);
        Assert.Equal(6069m, r.FamilyQuotientCap);
        Assert.Equal(5034.99m, r.NetTax);
    }

    [Fact]
    public void Uncapped_quotient_keeps_the_tax_with_all_parts()
    {
        // 2.5 parts, 40 000 → 16 000 per part → 484 × 2.5 = 1 210; 2 parts → 924 × 2 = 1 848; advantage 638 < 1 807.
        // Décote 1 483 − 0.4525 × 1 210 = 935.475 → 274.525.
        var r = Tax(new Household(FilingStatus.Married, DependentChildren: 1), 40000m);
        Assert.False(r.FamilyQuotientCapApplied);
        Assert.Equal(1210m, r.TaxAfterFamilyQuotient);
        Assert.Equal(274.525m, r.NetTax);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2.5)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    [InlineData(4, 5)]
    [InlineData(5, 6)]
    public void Couple_parts_follow_the_official_table(int children, decimal parts)
    {
        // service-public F2699.
        Assert.Equal(parts, Tax(new Household(FilingStatus.Married, children), 50000m).Parts);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 2.5)]
    [InlineData(3, 3.5)]
    public void Single_parent_parts(int children, decimal parts)
    {
        Assert.Equal(parts, Tax(new Household(FilingStatus.Single, children, SingleParent: true), 50000m).Parts);
    }

    [Fact]
    public void Zero_income_gives_zero_tax()
    {
        var r = Tax(new Household(FilingStatus.Single), 0m);
        Assert.Equal(0m, r.NetTax);
        Assert.Equal(0m, r.AverageRate);
    }

    [Fact]
    public void Result_for_2025_is_definitive_and_traceable()
    {
        var result = Sut.CalculateIncomeTax(Year2025, new IncomeTaxInput(new Household(FilingStatus.Married, 2), 90000m));

        Assert.Equal(ResultStatus.Definitive, result.Status);
        Assert.All(result.RulesUsed, r => Assert.Equal(Verification.Official, r.Verification));
        var usedVersions = result.RulesUsed.Select(r => r.VersionId).ToHashSet();
        Assert.All(result.Trace.Where(s => s.RuleVersionId is not null), s => Assert.Contains(s.RuleVersionId!, usedVersions));
        Assert.Contains(result.Trace, s => s.Label.Contains("plafonnement", StringComparison.Ordinal));
        Assert.All(result.RulesUsed.SelectMany(r => r.SourceIds), id => Assert.NotNull(TestRules.Set.FindSource(id)));
    }

    [Fact]
    public void Income_2026_is_not_computed_under_enacted_law_only()
    {
        var result = Sut.CalculateIncomeTax(new RuleQuery(2026), new IncomeTaxInput(new Household(FilingStatus.Single), 30000m));
        Assert.Equal(ResultStatus.NotComputed, result.Status);
        Assert.Contains(result.Warnings, w => w.Code == "rule.NoApplicableVersion");
    }

    [Fact]
    public void Income_2026_with_last_enacted_rules_is_provisional()
    {
        var result = Sut.CalculateIncomeTax(new RuleQuery(2026, RuleScenario.LastEnacted), new IncomeTaxInput(new Household(FilingStatus.Single), 30000m));
        Assert.Equal(ResultStatus.Provisional, result.Status);
        Assert.Equal(2103.99m, result.Output!.NetTax);
        Assert.Contains(result.Warnings, w => w.Code == "rule.fallback");
        Assert.Contains(result.Warnings, w => w.Code == "status.provisionalYear");
    }

    [Fact]
    public void Income_2026_under_the_plf_2027_scale_is_provisional()
    {
        // PLF 2027 scale: 30 000 < 30 200 stays in the 11 % bracket, so (30 000 − 11 844) × 11 % = 1 997.16.
        // Décote and cap fall back to 2025 values (no 2026 version): 897 − 0.4525 × 1 997.16 < 0.
        var result = Sut.CalculateIncomeTax(new RuleQuery(2026, RuleScenario.DraftLaw), new IncomeTaxInput(new Household(FilingStatus.Single), 30000m));
        Assert.Equal(ResultStatus.Provisional, result.Status);
        Assert.Equal(1997.16m, result.Output!.NetTax);
        Assert.Contains(result.RulesUsed, r => r.VersionId == "ir.scale@2026-plf2027");
        Assert.Contains(result.Warnings, w => w.Code == "status.bill");
    }

    [Theory]
    [InlineData(0, 1, false, "household.sharedCustody")]
    [InlineData(0, 0, true, "household.specialHalfParts")]
    public void Unsupported_household_cases_are_refused_not_approximated(int children, int shared, bool special, string code)
    {
        var result = Sut.CalculateIncomeTax(Year2025, new IncomeTaxInput(new Household(FilingStatus.Single, children, false, shared, special), 30000m));
        Assert.Equal(ResultStatus.NotComputed, result.Status);
        Assert.Contains(result.Warnings, w => w.Code == code);
    }

    [Fact]
    public void Widowed_with_children_is_refused()
    {
        var result = Sut.CalculateIncomeTax(Year2025, new IncomeTaxInput(new Household(FilingStatus.Widowed, 1), 30000m));
        Assert.Contains(result.Warnings, w => w.Code == "household.widowedWithChildren");
    }
}
