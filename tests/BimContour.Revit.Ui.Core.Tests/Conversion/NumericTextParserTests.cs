using BimContour.Revit.Ui.Core.Conversion;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class NumericTextParserTests
{
    [Test]
    public async Task NumberWithUnitSuffix_ReturnsValueAndSuffix()
    {
        var parsed = NumericTextParser.TryParseNumber("12.5 мм", out var value, out var suffix);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(12.5);
        await Assert.That(suffix).IsEqualTo("мм");
    }

    [Test]
    public async Task ThousandSpaceAndComma_AreNormalized()
    {
        var parsed = NumericTextParser.TryParseNumber("1 234,5", out var value, out var suffix);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(1234.5);
        await Assert.That(suffix).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task UnitWithoutSeparatingSpace_IsSplitOff()
    {
        var parsed = NumericTextParser.TryParseNumber("12,5мм", out var value, out var suffix);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(12.5);
        await Assert.That(suffix).IsEqualTo("мм");
    }

    [Test]
    public async Task ScientificNotation_IsParsed()
    {
        var parsed = NumericTextParser.TryParseNumber("-2.5e3", out var value, out var suffix);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(-2500.0);
        await Assert.That(suffix).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task LeadingPlus_IsParsed()
    {
        var parsed = NumericTextParser.TryParseNumber("+5", out var value, out var suffix);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(5.0);
        await Assert.That(suffix).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task CommaDecimalWithoutSpaces_IsParsed()
    {
        var parsed = NumericTextParser.TryParseNumber("12,5", out var value, out var suffix);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(12.5);
        await Assert.That(suffix).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task NonNumericText_IsRejected()
    {
        await Assert.That(NumericTextParser.TryParseNumber("abc", out _, out _)).IsFalse();
    }

    [Test]
    public async Task NumberBeyondDoubleRange_IsRejected()
    {
        await Assert.That(NumericTextParser.TryParseNumber("1e999", out _, out _)).IsFalse();
    }

    [Test]
    public async Task EmptyText_IsRejected()
    {
        await Assert.That(NumericTextParser.TryParseNumber("", out _, out _)).IsFalse();
    }

    [Test]
    public async Task NullText_IsRejected()
    {
        await Assert.That(NumericTextParser.TryParseNumber(null, out _, out _)).IsFalse();
    }

    [Test]
    public async Task Normalize_RemovesNarrowNonBreakingSpaces()
    {
        await Assert.That(NumericTextParser.NormalizeDecimalSeparator("1 234,5")).IsEqualTo("1234.5");
    }

    [Test]
    public async Task Normalize_RemovesNonBreakingSpaces()
    {
        await Assert.That(NumericTextParser.NormalizeDecimalSeparator("1 234,5")).IsEqualTo("1234.5");
    }

    [Test]
    public async Task Normalize_KeepsSpacesOutsideTheNumber()
    {
        await Assert.That(NumericTextParser.NormalizeDecimalSeparator("12.5 мм")).IsEqualTo("12.5 мм");
    }

    [Test]
    public async Task Normalize_EmptyText_ReturnsEmpty()
    {
        await Assert.That(NumericTextParser.NormalizeDecimalSeparator("")).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TryParseInteger_PlainNumber_IsParsed()
    {
        var parsed = NumericTextParser.TryParseInteger("5", out var value);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(5);
    }

    [Test]
    public async Task TryParseInteger_ThousandSpace_IsNormalized()
    {
        var parsed = NumericTextParser.TryParseInteger("1 234", out var value);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(1234);
    }

    [Test]
    public async Task TryParseInteger_NegativeNumber_IsParsed()
    {
        var parsed = NumericTextParser.TryParseInteger("-7", out var value);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value).IsEqualTo(-7);
    }

    [Test]
    public async Task TryParseInteger_Decimal_IsRejected()
    {
        await Assert.That(NumericTextParser.TryParseInteger("12,5", out _)).IsFalse();
    }

    [Test]
    public async Task TryParseInteger_UnitSuffix_IsRejected()
    {
        await Assert.That(NumericTextParser.TryParseInteger("5 мм", out _)).IsFalse();
    }

    [Test]
    public async Task TryParseInteger_Overflow_IsRejected()
    {
        await Assert.That(NumericTextParser.TryParseInteger("9999999999", out _)).IsFalse();
    }
}
