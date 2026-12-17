using SevenPos.Core.Common;
using SevenPos.Core.Tickets;

namespace SevenPos.Core.Tests;

/// <summary>One test per rule in docs/features/delivery-promise.md. Times are Mexico City (UTC−6).</summary>
public class DeliveryPromiseTests
{
    /// <summary>Thursday 17 December 2026 at the given local time.</summary>
    private static DateTime Received(int hour, int minute = 0) => Local(17, hour, minute);
    private static DateTime Local(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, DateTimeKind.Unspecified);
    /// <summary>The promised local time of a ticket received at the given local time.</summary>
    private static DateTime For(DateTime receivedLocal, params PromisedGarment[] garments) =>
        BusinessTime.ToLocal(DeliveryPromise.For(TimeZoneInfo.ConvertTimeToUtc(receivedLocal, BusinessTime.Zone), garments));

    private static readonly PromisedGarment Normal = new(MaxDays: 3, Urgent: false);
    private static readonly PromisedGarment Urgent = new(MaxDays: 3, Urgent: true);
    private static readonly PromisedGarment Leather = new(MaxDays: 20, Urgent: false);

    [Fact]
    public void Normal_IsTheFirstTimeFrom48Hours()
    {
        Assert.Equal(Local(19, 12), For(Received(10), Normal));
        Assert.Equal(Local(20, 9), For(Received(18, 30), Normal));   // after the last time of the day: the next morning
    }

    [Fact]
    public void Exactly48Hours_Counts() => Assert.Equal(Local(19, 9), For(Received(9), Normal));

    [Fact]
    public void Urgent_IsTheLastTimeWithin24Hours()
    {
        Assert.Equal(Local(18, 9), For(Received(10), Urgent));
        Assert.Equal(Local(18, 9), For(Received(9), Urgent));        // exactly 24 hours counts
    }

    [Fact]
    public void ALongService_IsTheLastTimeWithinItsMaximum() =>
        Assert.Equal(new DateTime(2027, 1, 6, 9, 0, 0), For(Received(10), Leather));

    [Fact]
    public void AMixedTicket_WaitsForItsSlowestGarment()
    {
        Assert.Equal(For(Received(10), Leather), For(Received(10), Urgent, Normal, Leather));
        Assert.Equal(For(Received(10), Normal), For(Received(10), Urgent, Normal));
    }

    [Fact]
    public void AnUrgentLongService_IsPromisedIn24Hours() =>
        Assert.Equal(For(Received(10), Urgent), For(Received(10), Leather with { Urgent = true }));

    [Fact]
    public void ThePromise_StaysWithinItsLimits_AtAnyHour()
    {
        for (var hour = 0; hour < 24; hour++)
        {
            var received = Received(hour, 30);
            Assert.InRange(For(received, Normal), received.AddHours(48), received.AddHours(72));
            Assert.InRange(For(received, Urgent), received, received.AddHours(24));
            Assert.InRange(For(received, Leather), received.AddHours(48), received.AddDays(20));
            Assert.All(new[] { Normal, Urgent, Leather }, g => Assert.Contains(For(received, g).Hour, DeliveryPromise.SlotHours));
        }
    }
}
