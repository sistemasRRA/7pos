using SevenPos.Core.Guests;

namespace SevenPos.Core.Tests;

/// <summary>Unit tests: pure logic, no database.</summary>
public class PhoneNumberTests
{
    [Theory]
    [InlineData("5512345678", "5512345678")]
    [InlineData("55 1234 5678", "5512345678")]
    [InlineData("(55) 1234-5678", "5512345678")]
    [InlineData("55.1234.5678", "5512345678")]
    [InlineData("+52 55 1234 5678", "5512345678")]
    [InlineData("525512345678", "5512345678")]
    [InlineData("+52 1 55 1234 5678", "5512345678")] // old mobile format with the extra 1
    public void ValidMexicanNumbers_AreNormalizedToTenDigits(string input, string expected)
    {
        Assert.True(PhoneNumber.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("551234567")]       // 9 digits
    [InlineData("55123456789")]     // 11 digits
    [InlineData("+1 555 123 4567")] // not Mexican
    [InlineData("55-ABCD-5678")]
    public void InvalidNumbers_AreRejected(string? input)
    {
        Assert.False(PhoneNumber.TryNormalize(input, out _));
    }

    [Theory]
    [InlineData("5512", "5512")]                         // typing: nothing to cut yet
    [InlineData("5512345678", "5512345678")]
    [InlineData("55123456789", "5512345678")]            // the 11th digit is dropped
    [InlineData("55 1234 5678", "5512345678")]           // separators go, digits stay
    [InlineData("+52 1 55 1234 5678", "5512345678")]     // pasted with the country code: the real number, not its first 10 digits
    [InlineData("+52 55 1234 5678", "5512345678")]
    public void LimitDigits_KeepsAtMostTenDigits(string input, string expected)
    {
        Assert.Equal(expected, PhoneNumber.LimitDigits(input));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("María López", "María López")]           // a name is left alone, whatever its length
    [InlineData("Local 12345678901", "Local 12345678901")]
    public void LimitDigits_LeavesTextThatIsNotAPhoneAlone(string? input, string? expected)
    {
        Assert.Equal(expected, PhoneNumber.LimitDigits(input));
    }

    [Fact]
    public void Format_GroupsDigitsForDisplay()
    {
        Assert.Equal("55 1234 5678", PhoneNumber.Format("5512345678"));
    }

    [Fact]
    public void Format_LeavesUnexpectedValuesUntouched()
    {
        Assert.Equal("123", PhoneNumber.Format("123"));
    }
}
