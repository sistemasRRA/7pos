using SevenPos.Core.Common;

namespace SevenPos.Core.Tests;

/// <summary>Unit tests: pure logic, no database.</summary>
public class PagingTests
{
    [Fact]
    public void ThePageSize_IsTen() => Assert.Equal(10, Paging.PageSize);

    [Theory]
    [InlineData(0, 1)]   // an empty list still has page 1
    [InlineData(1, 1)]
    [InlineData(10, 1)]
    [InlineData(11, 2)]
    [InlineData(25, 3)]
    public void PageCount_RoundsUp(int total, int expected) => Assert.Equal(expected, Paging.PageCount(total));

    [Theory]
    [InlineData(0, 25, 1)]   // before the first page
    [InlineData(2, 25, 2)]
    [InlineData(9, 25, 3)]   // past the last page: the last one (a filter left fewer rows)
    [InlineData(4, 0, 1)]
    public void Clamp_KeepsThePageInRange(int page, int total, int expected) => Assert.Equal(expected, Paging.Clamp(page, total));

    [Fact]
    public void TakePage_ReturnsThatPagesRows()
    {
        var rows = Enumerable.Range(1, 25).ToList();

        Assert.Equal(Enumerable.Range(1, 10), rows.TakePage(1));
        Assert.Equal(Enumerable.Range(21, 5), rows.TakePage(3));
        Assert.Equal(Enumerable.Range(21, 5), rows.TakePage(7));   // clamped to the last page
        Assert.Equal(Enumerable.Range(11, 10), rows.AsQueryable().TakePage(2));
    }
}
