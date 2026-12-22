using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class ParameterEqualityRuleTests
{
    [Test]
    public async Task Constructor_AppliesDefaults()
    {
        var rule = new ParameterEqualityRule("Имя", "Стена");

        await Assert.That(rule.ParameterName).IsEqualTo("Имя");
        await Assert.That(rule.Value).IsEqualTo("Стена");
        await Assert.That(rule.Operator).IsEqualTo(ParameterRuleOperator.Equals);
        await Assert.That(rule.Tolerance).IsEqualTo(ParameterEqualityRule.DefaultTolerance);
    }

    [Test]
    public async Task Constructor_NullParameterName_Throws()
    {
        await Assert.That(() => new ParameterEqualityRule(null!, "Стена"))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Constructor_NullValue_BecomesEmpty()
    {
        var rule = new ParameterEqualityRule("Имя", null!);

        await Assert.That(rule.Value).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Clone_CopiesEveryField()
    {
        var original = new ParameterEqualityRule("Высота", "3000", ParameterRuleOperator.Greater, 0.01);

        var clone = original.Clone();

        await Assert.That(clone).IsNotSameReferenceAs(original);
        await Assert.That(clone.ParameterName).IsEqualTo("Высота");
        await Assert.That(clone.Value).IsEqualTo("3000");
        await Assert.That(clone.Operator).IsEqualTo(ParameterRuleOperator.Greater);
        await Assert.That(clone.Tolerance).IsEqualTo(0.01);
    }
}
