using SevenPos.Core.Catalog;

namespace SevenPos.Core.Tests;

/// <summary>Test setup for what a branch sells (ADR 0020).</summary>
internal static class TestBranches
{
    /// <summary>The branch offers these services, all from this list (what one list per branch meant before ADR 0020).</summary>
    public static List<BranchServiceLine> Selling(PriceList list, params ServiceLine[] services) =>
        services.Select(s => new BranchServiceLine { ServiceLineId = s.Id, PriceListId = list.Id }).ToList();
}
