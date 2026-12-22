using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class PseudoParameterTests
{
    [Test]
    public async Task Catalog_EveryEntryHasCanonicalNameAndRussianAlias()
    {
        await Assert.That(PseudoParameter.Catalog.Count).IsEqualTo(10);

        foreach (var parameter in PseudoParameter.Catalog)
        {
            await Assert.That(string.IsNullOrWhiteSpace(parameter.CanonicalName)).IsFalse();
            await Assert.That(parameter.Aliases.Count > 0).IsTrue();
        }
    }

    [Test]
    public async Task IsPseudoName_RecognizesEveryCatalogName()
    {
        foreach (var parameter in PseudoParameter.Catalog)
        {
            await Assert.That(PseudoParameter.IsPseudoName(parameter.CanonicalName)).IsTrue();

            foreach (var alias in parameter.Aliases)
                await Assert.That(PseudoParameter.IsPseudoName(alias)).IsTrue();
        }
    }

    [Test]
    public async Task IsPseudoName_IsCaseInsensitiveForEnglishNames()
    {
        await Assert.That(PseudoParameter.IsPseudoName("ID", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("id", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("typeid", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("bottomz", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("inmepsystem", StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    [Test]
    public async Task IsPseudoName_IsCaseInsensitiveForRussianNames()
    {
        await Assert.That(PseudoParameter.IsPseudoName("ИД", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("ид", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("ИД ТИПА", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("имя", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("КАТЕГОРИЯ", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("низ z", StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    [Test]
    public async Task IsPseudoName_DefaultComparisonIsCaseInsensitive()
    {
        await Assert.That(PseudoParameter.IsPseudoName("TypeId")).IsTrue();
        await Assert.That(PseudoParameter.IsPseudoName("вложенное")).IsTrue();
    }

    [Test]
    public async Task IsPseudoName_RejectsRealParameterNamesAndEmptyInput()
    {
        await Assert.That(PseudoParameter.IsPseudoName("Комментарии", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(PseudoParameter.IsPseudoName(null, StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(PseudoParameter.IsPseudoName(string.Empty, StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(PseudoParameter.IsPseudoName("   ", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    [Test]
    public async Task Name_ComparesCanonicalNameAndAliasesOnly()
    {
        var parameter = new PseudoParameterName("Nested", "Вложенное");

        await Assert.That(parameter.Matches("Nested", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(parameter.Matches("вложенное", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(parameter.Matches("Nested ", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(parameter.Matches(null, StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
