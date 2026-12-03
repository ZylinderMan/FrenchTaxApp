using FrenchTax.Engine.CapitalIncome;
using FrenchTax.Engine.Calculation;
using FrenchTax.Engine.IncomeTax;
using FrenchTax.Engine.SocialLevies;
using static FrenchTax.Engine.Tests.EngineFixture;

namespace FrenchTax.Engine.Tests;

public class CapitalIncomeTests
{
    [Fact]
    public void Dividends_paid_in_2025_bear_17_2_percent_levies()
    {
        var r = Sut.CalculateSocialLevies(Year2025, new SocialLevyInput(CapitalIncomeCategory.InvestmentIncome, 10000m, new DateOnly(2025, 6, 15)));
        Assert.Equal(1720m, Ok(r).Total);
        Assert.Equal(ResultStatus.WithCaveats, r.Status); // pre-2026 rate comes from a secondary source
    }

    [Fact]
    public void Dividends_paid_in_2026_bear_18_6_percent_levies_and_are_provisional()
    {
        var r = Sut.CalculateSocialLevies(new RuleQuery(2026), new SocialLevyInput(CapitalIncomeCategory.InvestmentIncome, 10000m, new DateOnly(2026, 3, 1)));
        var o = Ok(r);
        Assert.Equal(1860m, o.Total);
        Assert.Equal(1060m, o.Csg);
        Assert.Equal(50m, o.Crds);
        Assert.Equal(750m, o.Solidarity);
        Assert.Equal(ResultStatus.Provisional, r.Status);
    }

    [Fact]
    public void Patrimony_income_of_2025_already_bears_18_6_percent()
    {
        // Phase 1 finding C1: the PDF's "from 1 January 2026" would under-tax 2025 LMNP income and securities gains.
        Assert.Equal(1860m, Ok(Sut.CalculateSocialLevies(Year2025, new SocialLevyInput(CapitalIncomeCategory.PatrimonyIncome, 10000m))).Total);
    }

    [Fact]
    public void Unfurnished_rental_income_keeps_17_2_percent()
    {
        Assert.Equal(1720m, Ok(Sut.CalculateSocialLevies(Year2025, new SocialLevyInput(CapitalIncomeCategory.MaintainedRate, 10000m))).Total);
    }

    [Fact]
    public void Investment_income_without_payment_date_is_refused()
    {
        var r = Sut.CalculateSocialLevies(Year2025, new SocialLevyInput(CapitalIncomeCategory.InvestmentIncome, 10000m));
        Assert.Equal(ResultStatus.NotComputed, r.Status);
        Assert.Contains(r.Warnings, w => w.Code == "ps.paymentDateRequired");
    }

    [Fact]
    public void Flat_tax_beats_the_scale_at_a_30_percent_marginal_rate()
    {
        // 10 000 € paid 2025-05-01, single, 30 000 € other income.
        // PFU: 1 280 + 1 720 = 3 000.
        // Scale: 6 000 € taxable after 40 %; IR(36 000) − IR(30 000) = 3 903.99 − 2 103.99 = 1 800; + 1 720 = 3 520.
        var r = Sut.CompareDividendTaxation(Year2025, new DividendInput(10000m, new DateOnly(2025, 5, 1), new Household(FilingStatus.Single), 30000m));
        var o = Ok(r);
        Assert.Equal(1280m, o.FlatTax.IncomeTax);
        Assert.Equal(3000m, o.FlatTax.Total);
        Assert.Equal(7000m, o.FlatTax.NetDividends);
        Assert.Equal(6000m, o.ProgressiveScale.TaxableBase);
        Assert.Equal(1800m, o.ProgressiveScale.IncomeTax);
        Assert.Equal(3520m, o.ProgressiveScale.Total);
        Assert.Equal(DividendOption.FlatTax, o.Cheaper);
        Assert.Equal(520m, o.Difference);
        Assert.Equal(ResultStatus.WithCaveats, r.Status);
        Assert.Contains(r.Warnings, w => w.Code == "dividends.csgDeductible");
    }

    [Fact]
    public void Scale_beats_the_flat_tax_for_a_low_income_household()
    {
        // 10 000 €, single, no other income: 6 000 € taxable → below 11 600 → 0 € IR. Scale total = levies only (1 720).
        var o = Ok(Sut.CompareDividendTaxation(Year2025, new DividendInput(10000m, new DateOnly(2025, 5, 1), new Household(FilingStatus.Single), 0m)));
        Assert.Equal(0m, o.ProgressiveScale.IncomeTax);
        Assert.Equal(DividendOption.ProgressiveScale, o.Cheaper);
        Assert.Equal(1280m, o.Difference);
    }

    [Fact]
    public void Dividends_paid_outside_the_tax_year_are_refused()
    {
        var r = Sut.CompareDividendTaxation(Year2025, new DividendInput(1000m, new DateOnly(2026, 1, 5), new Household(FilingStatus.Single), 0m));
        Assert.Contains(r.Warnings, w => w.Code == "dividends.yearMismatch");
    }
}
