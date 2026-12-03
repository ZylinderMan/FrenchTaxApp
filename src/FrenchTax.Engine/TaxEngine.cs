using FrenchTax.Engine.CapitalIncome;
using FrenchTax.Engine.Calculation;
using FrenchTax.Engine.CorporateTax;
using FrenchTax.Engine.IncomeTax;
using FrenchTax.Engine.Micro;
using FrenchTax.Engine.SocialLevies;

namespace FrenchTax.Engine;

/// <summary>
/// Entry point of the deterministic tax engine. Thread-safe and stateless once built: register it as a singleton.
/// </summary>
public sealed class TaxEngine(RuleSet ruleSet)
{
    private readonly RuleResolver _resolver = new(ruleSet);

    public RuleSet RuleSet => _resolver.RuleSet;

    public static TaxEngine FromDirectory(string rulesDirectory) => new(RuleSetLoader.LoadFromDirectory(rulesDirectory));

    public CalculationResult<IncomeTaxResult> CalculateIncomeTax(RuleQuery query, IncomeTaxInput input) =>
        IncomeTaxCalculator.Calculate(_resolver, query, input);

    public CalculationResult<SocialLevyResult> CalculateSocialLevies(RuleQuery query, SocialLevyInput input) =>
        SocialLeviesCalculator.Calculate(_resolver, query, input);

    public CalculationResult<DividendResult> CompareDividendTaxation(RuleQuery query, DividendInput input) =>
        DividendTaxCalculator.Calculate(_resolver, query, input);

    public CalculationResult<MicroResult> CalculateMicroEnterprise(RuleQuery query, MicroInput input) =>
        MicroEnterpriseCalculator.Calculate(_resolver, query, input);

    public CalculationResult<CorporateTaxResult> CalculateCorporateTax(RuleQuery query, CorporateTaxInput input) =>
        CorporateTaxCalculator.Calculate(_resolver, query, input);
}
