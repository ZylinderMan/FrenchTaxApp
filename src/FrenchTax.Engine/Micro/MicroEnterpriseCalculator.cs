using FrenchTax.Engine.Calculation;
using FrenchTax.Rules.Values;
using static FrenchTax.Engine.Calculation.CalculationContext;

namespace FrenchTax.Engine.Micro;

/// <summary>Micro-entrepreneur activity, which sets the ceiling, allowance and contribution rates.</summary>
public enum MicroActivity
{
    /// <summary>Sale of goods, food on/off premises, lodging (BIC ventes).</summary>
    Sales,
    /// <summary>BIC services, commercial (commerçant).</summary>
    BicServicesCommercant,
    /// <summary>BIC services, craft (artisan).</summary>
    BicServicesArtisan,
    /// <summary>BNC liberal profession under the SSI scheme.</summary>
    BncSsi,
    /// <summary>BNC liberal profession under the CIPAV scheme.</summary>
    BncCipav,
}

public enum ThresholdCheck
{
    WithinThreshold,
    AboveThreshold,
    NotEvaluated,
}

/// <param name="Activity">Activity category.</param>
/// <param name="Turnover">Annual turnover (chiffre d'affaires encaissé).</param>
/// <param name="VersementLiberatoire">Whether the entrepreneur opted for the versement libératoire.</param>
/// <param name="ActivityStart">Start of activity; a start inside the tax year means the ceiling must be prorated.</param>
/// <param name="ReferenceIncomePerPart">RFR per part of the year the VL test uses, if known.</param>
/// <param name="AcreBeneficiary">ACRE exemption claimed (not supported yet).</param>
public sealed record MicroInput(
    MicroActivity Activity,
    decimal Turnover,
    bool VersementLiberatoire = false,
    DateOnly? ActivityStart = null,
    decimal? ReferenceIncomePerPart = null,
    bool AcreBeneficiary = false);

/// <param name="TaxableIncome">Income added to the household's taxable income; zero when the VL is chosen.</param>
public sealed record MicroResult(
    decimal Turnover,
    decimal Ceiling,
    ThresholdCheck ThresholdCheck,
    decimal Allowance,
    decimal TaxableIncome,
    decimal SocialContributions,
    decimal TrainingContribution,
    decimal VersementLiberatoire,
    decimal TotalLevies,
    decimal NetAfterLevies);

/// <summary>Micro-entreprise: ceiling check, flat allowance, social contributions, CFP and versement libératoire.</summary>
public static class MicroEnterpriseCalculator
{
    public static CalculationResult<MicroResult> Calculate(RuleResolver resolver, RuleQuery query, MicroInput input) =>
        CalculationRunner.Run(resolver, query, ctx => Compute(ctx, input));

    public static MicroResult Compute(CalculationContext ctx, MicroInput input)
    {
        if (input.AcreBeneficiary)
        {
            throw new UnsupportedCaseException("micro.acre",
                "ACRE : les modalités d'exonération par trimestre ne sont pas encore intégrées au moteur.");
        }

        var turnover = Math.Max(0m, input.Turnover);
        ctx.Step("Chiffre d'affaires", "saisi", turnover);

        var thresholds = ctx.Resolve<MicroThresholds>("micro.thresholds");
        var ceiling = input.Activity == MicroActivity.Sales ? thresholds.Value.SalesAndLodging : thresholds.Value.ServicesAndBnc;
        ctx.Step("Plafond du régime micro", input.Activity == MicroActivity.Sales ? "ventes et hébergement" : "prestations de services et BNC", ceiling, thresholds.Version.VersionId);

        ThresholdCheck check;
        if (input.ActivityStart is DateOnly start && start.Year == ctx.TaxYear && start > new DateOnly(ctx.TaxYear, 1, 1))
        {
            check = ThresholdCheck.NotEvaluated;
            ctx.Warn("micro.prorata", "Activité créée en cours d'année : le plafond doit être proratisé ; ce contrôle n'est pas encore automatisé.");
        }
        else
        {
            check = turnover > ceiling ? ThresholdCheck.AboveThreshold : ThresholdCheck.WithinThreshold;
            if (check == ThresholdCheck.AboveThreshold)
            {
                ctx.Warn("micro.aboveThreshold", "Chiffre d'affaires supérieur au plafond : le maintien dans le régime micro doit être vérifié (règles de dépassement non intégrées).");
            }
        }

        var allowances = ctx.Resolve<MicroAllowances>("micro.allowances");
        var rate = input.Activity switch
        {
            MicroActivity.Sales => allowances.Value.Sales,
            MicroActivity.BicServicesCommercant or MicroActivity.BicServicesArtisan => allowances.Value.BicServices,
            _ => allowances.Value.Bnc,
        };
        var allowance = ctx.Step("Abattement forfaitaire",
            $"min(CA ; max({Pct(rate)} × {Eur(turnover)} ; {Eur(allowances.Value.Minimum)}))",
            Math.Min(turnover, Math.Max(rate * turnover, allowances.Value.Minimum)), allowances.Version.VersionId);

        var contributionDate = new DateOnly(ctx.TaxYear, 1, 1);
        var rates = ctx.Resolve<MicroSocialRates>("micro.social.rates", contributionDate);
        var r = input.Activity switch
        {
            MicroActivity.Sales => rates.Value.Sales,
            MicroActivity.BicServicesCommercant => rates.Value.BicServicesCommercant,
            MicroActivity.BicServicesArtisan => rates.Value.BicServicesArtisan,
            MicroActivity.BncSsi => rates.Value.BncSsi,
            _ => rates.Value.BncCipav,
        };
        var rid = rates.Version.VersionId;
        var social = ctx.Step("Cotisations sociales", $"{Eur(turnover)} × {Pct(r.Social)}", turnover * r.Social, rid);
        var cfp = ctx.Step("Contribution à la formation professionnelle", $"{Eur(turnover)} × {Pct(r.Cfp)}", turnover * r.Cfp, rid);

        var vl = 0m;
        var taxable = turnover - allowance;
        if (input.VersementLiberatoire)
        {
            CheckVlEligibility(ctx, input);
            vl = ctx.Step("Versement libératoire de l'impôt sur le revenu", $"{Eur(turnover)} × {Pct(r.Vl)}", turnover * r.Vl, rid);
            taxable = 0m;
            ctx.Warn("micro.vlRfr", "Avec le versement libératoire, le revenu après abattement reste pris en compte dans le revenu fiscal de référence.");
        }

        ctx.Step("Revenu imposable au barème", input.VersementLiberatoire ? "0 (versement libératoire)" : $"{Eur(turnover)} − {Eur(allowance)}", taxable);
        var total = ctx.Step("Total prélevé sur le chiffre d'affaires", $"{Eur(social)} + {Eur(cfp)} + {Eur(vl)}", social + cfp + vl);

        return new MicroResult(turnover, ceiling, check, allowance, taxable, social, cfp, vl, total, turnover - total);
    }

    private static void CheckVlEligibility(CalculationContext ctx, MicroInput input)
    {
        var test = ctx.Resolve<VlRfrTest>("micro.vl.rfrTest");
        if (input.ReferenceIncomePerPart is not decimal rfr)
        {
            ctx.Warn("micro.vlNotChecked", $"Éligibilité au versement libératoire non contrôlée : renseignez le RFR {test.Value.RfrYear} par part (limite {Eur(test.Value.PerPart)}).");
            return;
        }

        ctx.Step("Contrôle RFR pour le versement libératoire", $"RFR {test.Value.RfrYear} par part {Eur(rfr)} ≤ {Eur(test.Value.PerPart)}", rfr, test.Version.VersionId);
        if (rfr > test.Value.PerPart)
        {
            throw new UnsupportedCaseException("micro.vlIneligible",
                $"Versement libératoire impossible : RFR {test.Value.RfrYear} par part ({Eur(rfr)}) supérieur à {Eur(test.Value.PerPart)}.");
        }
    }
}
