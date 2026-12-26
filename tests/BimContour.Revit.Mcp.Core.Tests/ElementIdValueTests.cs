using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

public sealed class ElementIdValueTests
{
    [Test]
    public async Task ParsesBothInt32BoundariesAndLargePositiveIds()
    {
        foreach (var text in new[] { "1", "2147483647", "2147483648", "4294967297", long.MaxValue.ToString() })
        {
            await Assert.That(ElementIdValue.TryParse(text, out var value, out var status)).IsTrue();
            await Assert.That(status).IsEqualTo(ElementIdParseStatus.Valid);
            await Assert.That(value.ToString()).IsEqualTo(text);
        }
    }

    [Test]
    public async Task LargeIdsAreRejectedOn32BitRevitInsteadOfBeingWrapped()
    {
        await Assert.That(ElementIdValue.IsSupportedValue(int.MaxValue, supports64BitIds: false)).IsTrue();
        await Assert.That(ElementIdValue.IsSupportedValue(2147483648L, supports64BitIds: false)).IsFalse();
        await Assert.That(ElementIdValue.IsSupportedValue(4294967297L, supports64BitIds: false)).IsFalse();
        await Assert.That(ElementIdValue.IsSupportedValue(4294967297L, supports64BitIds: true)).IsTrue();

        await Assert.That(() => ElementIdValue.EnsureSupported(4294967297L, false)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task RejectsServiceIdsMalformedAndEmptyText()
    {
        foreach (var (text, expected) in new (string?, ElementIdParseStatus)[]
                 {
                     (null, ElementIdParseStatus.Empty),
                     ("", ElementIdParseStatus.Empty),
                     ("  ", ElementIdParseStatus.Empty),
                     ("0", ElementIdParseStatus.NonPositive),
                     ("-1", ElementIdParseStatus.NonPositive),
                     ("-2147483648", ElementIdParseStatus.NonPositive),
                     ("1.5", ElementIdParseStatus.NotAnInteger),
                     ("abc", ElementIdParseStatus.NotAnInteger),
                     ("9223372036854775808", ElementIdParseStatus.NotAnInteger)
                 })
        {
            await Assert.That(ElementIdValue.TryParse(text, out _, out var status)).IsFalse();
            await Assert.That(status).IsEqualTo(expected);
        }
    }

    [Test]
    public async Task NegativeAndZeroIdsNeverReachRevit()
    {
        await Assert.That(ElementIdValue.IsSupportedValue(0, true)).IsFalse();
        await Assert.That(ElementIdValue.IsSupportedValue(-1, true)).IsFalse();
        await Assert.That(() => ElementIdValue.EnsureSupported(0, true)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ElementIdValue.EnsureSupported(-10, true)).Throws<ArgumentOutOfRangeException>();
    }
}
