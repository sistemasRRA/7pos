using System.Globalization;
using SevenPos.Core.Catalog;

namespace SevenPos.Core.Tests;

/// <summary>Laundry by the kilo (docs/features/pricing.md): not sold under its minimum, and any fraction is charged as a whole kilo.</summary>
public class KiloPricingTests
{
    [Theory]
    [InlineData("6", 6)]
    [InlineData("6.0000111", 7)]     // the developer's example
    [InlineData("6.5", 7)]
    [InlineData("7", 7)]
    [InlineData("7.001", 8)]
    public void ChargedKilos_RoundUpToTheNextWholeKilo(string weight, int expected) =>
        Assert.Equal(expected, KiloPricing.ChargedKilos(decimal.Parse(weight, CultureInfo.InvariantCulture), minKilos: 6));

    [Theory]
    [InlineData("6", 414)]
    [InlineData("6.0000111", 483)]
    public void BasePrice_IsThePricePerKiloTimesTheChargedKilos(string weight, int expected)
    {
        var laundry = new Product { Name = "KILO LAVANDERÍA", MinKilos = 6 };
        Assert.Equal(expected, KiloPricing.BasePrice(laundry, 69, decimal.Parse(weight, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void BasePrice_OfAProductSoldByThePiece_IsItsPrice() =>
        Assert.Equal(89, KiloPricing.BasePrice(new Product { Name = "CAMISA" }, 89, null));

    [Fact]
    public void AWeightIsRequired_OnlyForProductsSoldByTheKilo()
    {
        var laundry = new Product { Name = "KILO LAVANDERÍA", MinKilos = 6 };
        var shirt = new Product { Name = "CAMISA" };

        Assert.True(KiloPricing.IsValidWeight(laundry, 6));
        Assert.False(KiloPricing.IsValidWeight(laundry, 5.9999m));   // under the minimum it is not sold
        Assert.True(KiloPricing.IsValidWeight(laundry, KiloPricing.MaxWeightKg));
        Assert.False(KiloPricing.IsValidWeight(laundry, null));
        Assert.False(KiloPricing.IsValidWeight(laundry, 0));
        Assert.False(KiloPricing.IsValidWeight(laundry, KiloPricing.MaxWeightKg + 1));
        Assert.True(KiloPricing.IsValidWeight(shirt, null));
        Assert.False(KiloPricing.IsValidWeight(shirt, 3));
    }

    [Fact]
    public void WithoutAWeightYet_ThePriceShownIsTheMinimums() =>
        Assert.Equal(414, KiloPricing.BasePrice(new Product { Name = "KILO LAVANDERÍA", MinKilos = 6 }, 69, null));
}
