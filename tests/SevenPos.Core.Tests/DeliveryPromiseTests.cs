using SevenPos.Core.Common;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/delivery-promise.md. Times are Mexico City (UTC−6).</summary>
public class DeliveryPromiseTests
{
    /// <summary>Thursday 17 December 2026 at the given local time.</summary>
    private static DateTime Received(int hour, int minute = 0) => Local(17, hour, minute);
    private static DateTime Local(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, DateTimeKind.Unspecified);
    private static PromiseOptions For(DateTime receivedLocal, params PromisedGarment[] garments) =>
        DeliveryPromise.For(TimeZoneInfo.ConvertTimeToUtc(receivedLocal, BusinessTime.Zone), garments);
    private static List<DateTime> Slots(PromiseOptions options) => options.SlotsUtc.Select(BusinessTime.ToLocal).ToList();

    private static readonly PromisedGarment Normal = new(MaxDays: 3, Urgent: false);
    private static readonly PromisedGarment Urgent = new(MaxDays: 3, Urgent: true);
    private static readonly PromisedGarment Leather = new(MaxDays: 20, Urgent: false);

    [Fact]
    public void Normal_OffersTheSlotsFrom48To72Hours_AndSuggestsTheFirst()
    {
        var options = For(Received(10), Normal);

        Assert.Equal([Local(19, 12), Local(19, 15), Local(19, 18), Local(20, 9)], Slots(options));
        Assert.Equal(Local(19, 12), BusinessTime.ToLocal(options.SuggestedUtc));
    }

    [Fact]
    public void Exactly48And72Hours_AreBothOffered()
    {
        Assert.Equal([Local(19, 9), Local(19, 12), Local(19, 15), Local(19, 18), Local(20, 9)], Slots(For(Received(9), Normal)));
    }

    [Fact]
    public void Urgent_OffersTheSlotsOfTheNext24Hours_AndSuggestsTheLast()
    {
        var options = For(Received(10), Urgent);

        Assert.Equal([Local(17, 12), Local(17, 15), Local(17, 18), Local(18, 9)], Slots(options));
        Assert.Equal(Local(18, 9), BusinessTime.ToLocal(options.SuggestedUtc));
    }

    [Fact]
    public void ALongService_OffersUpToItsMaximum_AndSuggestsIt()
    {
        var options = For(Received(10), Leather);

        Assert.Equal(Local(19, 12), Slots(options)[0]);
        Assert.Equal(new DateTime(2027, 1, 6, 9, 0, 0), Slots(options)[^1]);
        Assert.Equal(options.SlotsUtc[^1], options.SuggestedUtc);
    }

    [Fact]
    public void AMixedTicket_WaitsForItsSlowestGarment()
    {
        Assert.Equal(Slots(For(Received(10), Leather)), Slots(For(Received(10), Urgent, Normal, Leather)));
        Assert.Equal(Slots(For(Received(10), Normal)), Slots(For(Received(10), Urgent, Normal)));
    }

    [Fact]
    public void AnUrgentLongService_IsPromisedIn24Hours()
    {
        Assert.Equal(Slots(For(Received(10), Urgent)), Slots(For(Received(10), Leather with { Urgent = true })));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(18)]
    [InlineData(23)]
    public void ThereIsAlwaysASlot(int hour)
    {
        foreach (var garment in new[] { Normal, Urgent, Leather })
        {
            var options = For(Received(hour, 30), garment);
            Assert.NotEmpty(options.SlotsUtc);
            Assert.Contains(options.SuggestedUtc, options.SlotsUtc);
        }
    }
}
