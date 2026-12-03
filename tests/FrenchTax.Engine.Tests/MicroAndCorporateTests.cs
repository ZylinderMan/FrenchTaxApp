using FrenchTax.Engine.Calculation;
using FrenchTax.Engine.CorporateTax;
using FrenchTax.Engine.Micro;
using static FrenchTax.Engine.Tests.EngineFixture;

namespace FrenchTax.Engine.Tests;

public class MicroEnterpriseTests
{
    private static readonly RuleQuery Year2026 = new(2026);

    [Fact]
    public void Bnc_ssi_50000_in_2026()
    {
        // Allowance 34 % = 17 000 → taxable 33 000. Social 25.6 % = 12 800; CFP 0.2 % = 100.
        var r = Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.BncSsi, 50000m));
        var o = Ok(r);
        Assert.Equal(83600m, o.Ceiling);
        Assert.Equal(ThresholdCheck.WithinThreshold, o.ThresholdCheck);
        Assert.Equal(17000m, o.Allowance);
        Assert.Equal(33000m, o.TaxableIncome);
        Assert.Equal(12800m, o.SocialContributions);
        Assert.Equal(100m, o.TrainingContribution);
        Assert.Equal(12900m, o.TotalLevies);
        Assert.Equal(ResultStatus.Provisional, r.Status);
    }

    [Fact]
    public void Sales_with_versement_liberatoire()
    {
        // 100 000 € sales: social 12.3 % = 12 300; CFP 0.1 % = 100; VL 1 % = 1 000; taxable at scale 0.
        var o = Ok(Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.Sales, 100000m, VersementLiberatoire: true, ReferenceIncomePerPart: 20000m)));
        Assert.Equal(203100m, o.Ceiling);
        Assert.Equal(71000m, o.Allowance);
        Assert.Equal(0m, o.TaxableIncome);
        Assert.Equal(1000m, o.VersementLiberatoire);
        Assert.Equal(13400m, o.TotalLevies);
    }

    [Fact]
    public void Versement_liberatoire_is_refused_above_the_rfr_limit()
    {
        // 2026: RFR 2024 per part must not exceed 29 315 €.
        var r = Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.Sales, 100000m, VersementLiberatoire: true, ReferenceIncomePerPart: 29316m));
        Assert.Equal(ResultStatus.NotComputed, r.Status);
        Assert.Contains(r.Warnings, w => w.Code == "micro.vlIneligible");
    }

    [Fact]
    public void Minimum_allowance_of_305_never_exceeds_turnover()
    {
        Assert.Equal(305m, Ok(Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.BicServicesArtisan, 400m))).Allowance);
        Assert.Equal(300m, Ok(Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.Sales, 300m))).Allowance);
    }

    [Fact]
    public void Turnover_above_ceiling_is_flagged()
    {
        var r = Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.BicServicesCommercant, 90000m));
        Assert.Equal(ThresholdCheck.AboveThreshold, Ok(r).ThresholdCheck);
        Assert.Contains(r.Warnings, w => w.Code == "micro.aboveThreshold");
    }

    [Fact]
    public void Creation_during_the_year_does_not_evaluate_the_unprorated_ceiling()
    {
        var o = Ok(Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.BncSsi, 50000m, ActivityStart: new DateOnly(2026, 7, 1))));
        Assert.Equal(ThresholdCheck.NotEvaluated, o.ThresholdCheck);
    }

    [Fact]
    public void Year_2025_is_refused_because_its_micro_rules_are_not_in_the_knowledge_base()
    {
        var r = Sut.CalculateMicroEnterprise(Year2025, new MicroInput(MicroActivity.BncSsi, 50000m));
        Assert.Equal(ResultStatus.NotComputed, r.Status);
    }

    [Fact]
    public void Acre_is_refused_until_encoded()
    {
        var r = Sut.CalculateMicroEnterprise(Year2026, new MicroInput(MicroActivity.BncSsi, 50000m, AcreBeneficiary: true));
        Assert.Contains(r.Warnings, w => w.Code == "micro.acre");
    }
}

public class CorporateTaxTests
{
    private static CorporateTaxInput Fy2025(decimal profit, bool eligible = true, decimal turnover = 500000m) =>
        new(profit, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), turnover, eligible, eligible);

    [Fact]
    public void Eligible_sme_pays_15_percent_on_the_first_42500()
    {
        // 42 500 × 15 % = 6 375; 57 500 × 25 % = 14 375; total 20 750.
        var r = Sut.CalculateCorporateTax(Year2025, Fy2025(100000m));
        var o = Ok(r);
        Assert.True(o.ReducedRateApplied);
        Assert.Equal(6375m, o.TaxAtReducedRate);
        Assert.Equal(14375m, o.TaxAtStandardRate);
        Assert.Equal(20750m, o.CorporateTax);
        Assert.Equal(79250m, o.ProfitAfterTax);
        Assert.Equal(ResultStatus.WithCaveats, r.Status); // capital/ownership conditions are user-declared and unverified
    }

    [Fact]
    public void Non_eligible_company_pays_25_percent_and_result_is_definitive()
    {
        var r = Sut.CalculateCorporateTax(Year2025, Fy2025(100000m, eligible: false));
        Assert.Equal(25000m, Ok(r).CorporateTax);
        Assert.Equal(ResultStatus.Definitive, r.Status);
    }

    [Fact]
    public void Group_turnover_above_10m_removes_the_reduced_rate()
    {
        var r = Sut.CalculateCorporateTax(Year2025, Fy2025(100000m, turnover: 10_000_001m));
        Assert.Equal(25000m, Ok(r).CorporateTax);
        Assert.Contains(r.Warnings, w => w.Code == "is.turnoverAboveLimit");
    }

    [Fact]
    public void Short_financial_year_prorates_the_band()
    {
        // 6 months: band 21 250 × 15 % = 3 187.5; 8 750 × 25 % = 2 187.5; total 5 375.
        var o = Ok(Sut.CalculateCorporateTax(Year2025, new CorporateTaxInput(30000m, new DateOnly(2025, 1, 1), new DateOnly(2025, 6, 30), 100000m, true, true)));
        Assert.Equal(21250m, o.ReducedRateBand);
        Assert.Equal(5375m, o.CorporateTax);
    }

    [Fact]
    public void Loss_gives_zero_tax()
    {
        Assert.Equal(0m, Ok(Sut.CalculateCorporateTax(Year2025, Fy2025(-5000m))).CorporateTax);
    }

    [Fact]
    public void Period_not_on_month_boundaries_is_refused()
    {
        var r = Sut.CalculateCorporateTax(Year2025, new CorporateTaxInput(30000m, new DateOnly(2025, 1, 15), new DateOnly(2025, 12, 31), 100000m, true, true));
        Assert.Contains(r.Warnings, w => w.Code == "is.irregularPeriod");
    }

    [Fact]
    public void Financial_year_opened_before_the_verified_window_is_refused()
    {
        var r = Sut.CalculateCorporateTax(Year2025, new CorporateTaxInput(30000m, new DateOnly(2024, 7, 1), new DateOnly(2025, 6, 30), 100000m, true, true));
        Assert.Equal(ResultStatus.NotComputed, r.Status);
    }
}
