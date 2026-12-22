using BimContour.Revit.Ui.Core.Tables;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class ColumnFilterMatcherTests
{
    [Test]
    public async Task Equals_ComparesCaseInsensitively()
    {
        var condition = new ColumnFilterCondition(ColumnFilterOperator.Equals, "Дубль");

        await Assert.That(ColumnFilterMatcher.Matches("дубль", condition)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("Дубль", condition)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("дублик", condition)).IsFalse();
    }

    [Test]
    public async Task NotEquals_ExcludesTheValue()
    {
        var condition = new ColumnFilterCondition(ColumnFilterOperator.NotEquals, "Дубль");

        await Assert.That(ColumnFilterMatcher.Matches("Дубль", condition)).IsFalse();
        await Assert.That(ColumnFilterMatcher.Matches("Основной", condition)).IsTrue();
    }

    [Test]
    public async Task ContainsAndNotContains_UseSubstring()
    {
        var contains = new ColumnFilterCondition(ColumnFilterOperator.Contains, "бал");
        var notContains = new ColumnFilterCondition(ColumnFilterOperator.NotContains, "бал");

        await Assert.That(ColumnFilterMatcher.Matches("Балка", contains)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("Дверь", contains)).IsFalse();
        await Assert.That(ColumnFilterMatcher.Matches("Балка", notContains)).IsFalse();
        await Assert.That(ColumnFilterMatcher.Matches("Дверь", notContains)).IsTrue();
    }

    [Test]
    public async Task IsEmpty_MatchesNullEmptyAndWhitespace()
    {
        var isEmpty = new ColumnFilterCondition(ColumnFilterOperator.IsEmpty);
        var isNotEmpty = new ColumnFilterCondition(ColumnFilterOperator.IsNotEmpty);

        foreach (var text in new[] { null, string.Empty, "   " })
        {
            await Assert.That(ColumnFilterMatcher.Matches(text, isEmpty)).IsTrue();
            await Assert.That(ColumnFilterMatcher.Matches(text, isNotEmpty)).IsFalse();
        }

        await Assert.That(ColumnFilterMatcher.Matches("12.5", isEmpty)).IsFalse();
        await Assert.That(ColumnFilterMatcher.Matches("12.5", isNotEmpty)).IsTrue();
    }

    [Test]
    public async Task IncompleteCondition_IsIgnored()
    {
        var conditions = new[]
        {
            new ColumnFilterCondition(ColumnFilterOperator.Equals, "  ")
        };

        await Assert.That(ColumnFilterMatcher.Matches("Дверь", conditions, ColumnFilterLogic.All)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("Дверь", conditions, ColumnFilterLogic.Any)).IsTrue();
    }

    [Test]
    public async Task AllLogic_RequiresEveryCondition()
    {
        var conditions = new[]
        {
            new ColumnFilterCondition(ColumnFilterOperator.NotEquals, "999"),
            new ColumnFilterCondition(ColumnFilterOperator.Contains, "бал")
        };

        await Assert.That(ColumnFilterMatcher.Matches("Балка", conditions, ColumnFilterLogic.All)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("Балка 999", conditions, ColumnFilterLogic.All)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("999", conditions, ColumnFilterLogic.All)).IsFalse();
        await Assert.That(ColumnFilterMatcher.Matches("Дверь", conditions, ColumnFilterLogic.All)).IsFalse();
    }

    [Test]
    public async Task AnyLogic_AcceptsOneMatchingCondition()
    {
        var conditions = new[]
        {
            new ColumnFilterCondition(ColumnFilterOperator.Equals, "Балка"),
            new ColumnFilterCondition(ColumnFilterOperator.IsEmpty)
        };

        await Assert.That(ColumnFilterMatcher.Matches("Балка", conditions, ColumnFilterLogic.Any)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("", conditions, ColumnFilterLogic.Any)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("Дверь", conditions, ColumnFilterLogic.Any)).IsFalse();
    }

    [Test]
    public async Task NoCompleteConditions_MatchEveryCell()
    {
        var empty = Array.Empty<ColumnFilterCondition>();

        await Assert.That(ColumnFilterMatcher.Matches(null, empty, ColumnFilterLogic.All)).IsTrue();
        await Assert.That(ColumnFilterMatcher.Matches("x", empty, ColumnFilterLogic.Any)).IsTrue();
    }
}
