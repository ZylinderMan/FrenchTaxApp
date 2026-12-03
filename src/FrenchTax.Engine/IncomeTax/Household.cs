namespace FrenchTax.Engine.IncomeTax;

/// <summary>Civil status as declared for income tax.</summary>
public enum FilingStatus
{
    Single,
    Married,
    CivilPartnership,
    Divorced,
    Widowed,
}

/// <summary>The tax household (foyer fiscal).</summary>
/// <param name="Status">Civil status for the year.</param>
/// <param name="DependentChildren">Children fully in the household's charge (not shared custody).</param>
/// <param name="SingleParent">Lives alone and bears the children's charge (parent isolé, case T).</param>
/// <param name="SharedCustodyChildren">Children in shared custody (garde alternée). Not supported yet.</param>
/// <param name="ClaimsSpecialHalfParts">Disability, veteran or case L half-parts. Not supported yet.</param>
public sealed record Household(
    FilingStatus Status,
    int DependentChildren = 0,
    bool SingleParent = false,
    int SharedCustodyChildren = 0,
    bool ClaimsSpecialHalfParts = false)
{
    /// <summary>Married and PACS partners are taxed jointly.</summary>
    public bool IsJointTaxation => Status is FilingStatus.Married or FilingStatus.CivilPartnership;
}

/// <summary>Number of parts, in half-parts, and how it was reached.</summary>
public sealed record HouseholdParts(int BaseHalfParts, int ChildrenHalfParts, int SingleParentHalfParts)
{
    public int TotalHalfParts => BaseHalfParts + ChildrenHalfParts + SingleParentHalfParts;
    public decimal Parts => TotalHalfParts / 2m;
    public decimal BaseParts => BaseHalfParts / 2m;
    public int ExtraHalfParts => ChildrenHalfParts + SingleParentHalfParts;
}
