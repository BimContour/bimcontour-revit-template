using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class ElementFilterDefinitionTests
{
    [Test]
    public async Task Empty_HasNoCategoriesNorRules()
    {
        var definition = ElementFilterDefinition.Empty;

        await Assert.That(definition.IsEmpty).IsTrue();
        await Assert.That(definition.CategoryKeys.Count).IsEqualTo(0);
        await Assert.That(definition.Rules.Count).IsEqualTo(0);
        await Assert.That(definition.Logic).IsEqualTo(ElementFilterLogic.And);
    }

    [Test]
    public async Task CategoryWithoutRules_IsNotEmpty()
    {
        var definition = new ElementFilterDefinition(new[] { "OST_Walls" }, Array.Empty<ParameterEqualityRule>());

        await Assert.That(definition.IsEmpty).IsFalse();
    }

    [Test]
    public async Task RuleWithoutCategories_IsNotEmpty()
    {
        var definition = new ElementFilterDefinition(
            Array.Empty<string>(),
            new[] { new ParameterEqualityRule("Имя", "Стена") });

        await Assert.That(definition.IsEmpty).IsFalse();
    }

    [Test]
    public async Task Constructor_CopiesInputCollections()
    {
        var categoryKeys = new List<string> { "OST_Walls" };
        var rules = new List<ParameterEqualityRule> { new("Имя", "Стена") };

        var definition = new ElementFilterDefinition(categoryKeys, rules);

        categoryKeys.Add("OST_Doors");
        rules.Clear();

        await Assert.That(definition.CategoryKeys.Count).IsEqualTo(1);
        await Assert.That(definition.Rules.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Constructor_NullCategoryKeys_Throws()
    {
        await Assert.That(() => new ElementFilterDefinition(null!, Array.Empty<ParameterEqualityRule>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Constructor_NullRules_Throws()
    {
        await Assert.That(() => new ElementFilterDefinition(Array.Empty<string>(), null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Constructor_NullCategoryKeyEntry_Throws()
    {
        await Assert.That(() => new ElementFilterDefinition(
                new string[] { null! },
                Array.Empty<ParameterEqualityRule>()))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Constructor_NullRuleEntry_Throws()
    {
        await Assert.That(() => new ElementFilterDefinition(
                Array.Empty<string>(),
                new ParameterEqualityRule[] { null! }))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Clone_CreatesIndependentCollectionsAndRules()
    {
        var original = new ElementFilterDefinition(
            new[] { "OST_Walls", "OST_Doors" },
            new[] { new ParameterEqualityRule("Имя", "Стена", ParameterRuleOperator.Contains, 0.5) },
            ElementFilterLogic.Or);

        var clone = original.Clone();

        await Assert.That(clone).IsNotSameReferenceAs(original);
        await Assert.That(clone.CategoryKeys).IsNotSameReferenceAs(original.CategoryKeys);
        await Assert.That(clone.Rules).IsNotSameReferenceAs(original.Rules);
        await Assert.That(clone.Rules[0]).IsNotSameReferenceAs(original.Rules[0]);
        await Assert.That(clone.Rules[0].ParameterName).IsEqualTo("Имя");
        await Assert.That(clone.Rules[0].Value).IsEqualTo("Стена");
        await Assert.That(clone.Rules[0].Operator).IsEqualTo(ParameterRuleOperator.Contains);
        await Assert.That(clone.Rules[0].Tolerance).IsEqualTo(0.5);
        await Assert.That(clone.Logic).IsEqualTo(ElementFilterLogic.Or);
        await Assert.That(clone.CategoryKeys).IsEquivalentTo(new[] { "OST_Walls", "OST_Doors" });
    }
}
