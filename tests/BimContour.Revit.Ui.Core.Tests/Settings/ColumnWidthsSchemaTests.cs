using BimContour.Revit.Ui.Core.Settings;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class ColumnWidthsSchemaTests
{
    [Test]
    public async Task NeedsInvalidation_UnversionedSettings_AreInvalidated()
    {
        await Assert.That(ColumnWidthsSchema.NeedsInvalidation(0)).IsTrue();
    }

    [Test]
    public async Task NeedsInvalidation_PreviousSchema_IsInvalidated()
    {
        await Assert.That(ColumnWidthsSchema.NeedsInvalidation(ColumnWidthsSchema.Version - 1)).IsTrue();
    }

    [Test]
    public async Task NeedsInvalidation_CurrentSchema_IsKept()
    {
        await Assert.That(ColumnWidthsSchema.NeedsInvalidation(ColumnWidthsSchema.Version)).IsFalse();
    }

    [Test]
    public async Task KeyFor_Header_IsTheTrimmedHeader()
    {
        await Assert.That(ColumnWidthsSchema.KeyFor("  Значение  ", 3)).IsEqualTo("Значение");
    }

    [Test]
    public async Task KeyFor_Header_DoesNotDependOnIndex()
    {
        await Assert.That(ColumnWidthsSchema.KeyFor("Значение", 0))
            .IsEqualTo(ColumnWidthsSchema.KeyFor("Значение", 7));
    }

    [Test]
    public async Task KeyFor_HeaderWithDot_IsKeptAsIs()
    {
        await Assert.That(ColumnWidthsSchema.KeyFor("R.2.3", 1)).IsEqualTo("R.2.3");
    }

    [Test]
    public async Task KeyFor_NullHeader_FallsBackToIndex()
    {
        await Assert.That(ColumnWidthsSchema.KeyFor(null, 4)).IsEqualTo("#4");
    }

    [Test]
    public async Task KeyFor_EmptyHeader_FallsBackToIndex()
    {
        await Assert.That(ColumnWidthsSchema.KeyFor(string.Empty, 2)).IsEqualTo("#2");
    }

    [Test]
    public async Task KeyFor_WhitespaceHeader_FallsBackToIndex()
    {
        await Assert.That(ColumnWidthsSchema.KeyFor("   ", 0)).IsEqualTo("#0");
    }

    [Test]
    public async Task IsPlausibleWidth_PositivePixelWidth_IsAccepted()
    {
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(130)).IsTrue();
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(0.5)).IsTrue();
    }

    [Test]
    public async Task IsPlausibleWidth_Zero_IsRejected()
    {
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(0)).IsFalse();
    }

    [Test]
    public async Task IsPlausibleWidth_Negative_IsRejected()
    {
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(-20)).IsFalse();
    }

    [Test]
    public async Task IsPlausibleWidth_UpperBound_IsInclusive()
    {
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(5000)).IsTrue();
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(5000.5)).IsFalse();
    }

    [Test]
    public async Task IsPlausibleWidth_NaNAndInfinity_AreRejected()
    {
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(double.NaN)).IsFalse();
        await Assert.That(ColumnWidthsSchema.IsPlausibleWidth(double.PositiveInfinity)).IsFalse();
    }
}
