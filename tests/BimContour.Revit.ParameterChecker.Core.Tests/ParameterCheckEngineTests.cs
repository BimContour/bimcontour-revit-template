using BimContour.Revit.ParameterChecker.Core;

namespace BimContour.Revit.ParameterChecker.Core.Tests;

public sealed class ParameterCheckEngineTests
{
    private readonly ParameterCheckEngine _engine = new();

    [Test]
    public async Task Check_CompleteRequiredValuesAndNoPlaceholders_ReportsClean()
    {
        var element = Element(101, new ParameterObservation("Mark", "A-101"), new ParameterObservation("Comments", "Approved"));
        var rules = ParameterCheckRules.FromText("Mark", "TBD; TODO");

        var report = _engine.Check(new[] { element }, rules);

        await Assert.That(report.ElementsChecked).IsEqualTo(1);
        await Assert.That(report.IssuesFound).IsEqualTo(0);
        await Assert.That(report.IsClean).IsTrue();
    }

    [Test]
    public async Task Check_MissingRequiredParameter_ReportsMissingWithTheRuleName()
    {
        var element = Element(7, new ParameterObservation("Comments", "Ready"));
        var rules = ParameterCheckRules.Create(new[] { "Mark" }, null);

        var report = _engine.Check(new[] { element }, rules);

        var issue = report.Issues.Single();
        await Assert.That(issue.Kind).IsEqualTo(ParameterIssueKind.Missing);
        await Assert.That(issue.ParameterName).IsEqualTo("Mark");
        await Assert.That(issue.Value).IsEqualTo(string.Empty);
        await Assert.That(issue.Element.UniqueId).IsEqualTo("uid-7");
        await Assert.That(report.MissingCount).IsEqualTo(1);
    }

    [Test]
    public async Task Check_EmptyAndWhitespaceRequiredValues_ReportEmpty()
    {
        var elements = new[]
        {
            Element(1, new ParameterObservation("Mark", string.Empty)),
            Element(2, new ParameterObservation("Mark", "   ")),
            Element(3, new ParameterObservation("Mark", null))
        };
        var rules = ParameterCheckRules.Create(new[] { "Mark" }, null);

        var report = _engine.Check(elements, rules);

        await Assert.That(report.ElementsChecked).IsEqualTo(3);
        await Assert.That(report.IssuesFound).IsEqualTo(3);
        await Assert.That(report.Issues.All(issue => issue.Kind == ParameterIssueKind.Empty)).IsTrue();
        await Assert.That(report.EmptyCount).IsEqualTo(3);
    }

    [Test]
    public async Task Check_RequiredNameDiffersByCaseAndSpaces_StillMatches()
    {
        var element = Element(1, new ParameterObservation("  mArK ", "A-1"));
        var rules = ParameterCheckRules.Create(new[] { " MARK " }, null);

        var report = _engine.Check(new[] { element }, rules);

        await Assert.That(report.IsClean).IsTrue();
    }

    [Test]
    public async Task Check_DuplicateObservationsWithOneFilledValue_SatisfyRequiredRule()
    {
        var element = Element(1, new ParameterObservation("Mark", " "), new ParameterObservation("Mark", "A-2"));
        var rules = ParameterCheckRules.Create(new[] { "Mark" }, null);

        var report = _engine.Check(new[] { element }, rules);

        await Assert.That(report.IsClean).IsTrue();
    }

    [Test]
    public async Task Check_PlaceholderInAnyParameter_IsReportedCaseInsensitively()
    {
        var element = Element(5, new ParameterObservation("Mark", "A-5"), new ParameterObservation("Comments", " todo "), new ParameterObservation("Finish", "tBd"));
        var rules = ParameterCheckRules.FromText("Mark", "TBD;TODO");

        var report = _engine.Check(new[] { element }, rules);

        await Assert.That(report.IssuesFound).IsEqualTo(2);
        await Assert.That(report.PlaceholderCount).IsEqualTo(2);
        await Assert.That(report.Issues.All(issue => issue.Kind == ParameterIssueKind.Placeholder)).IsTrue();
        await Assert.That(report.Issues[0].ParameterName).IsEqualTo("Comments");
        await Assert.That(report.Issues[0].Value).IsEqualTo("todo");
        await Assert.That(report.Issues[1].ParameterName).IsEqualTo("Finish");
    }

    [Test]
    public async Task Check_RequiredParameterHoldingPlaceholder_IsReportedOnceAsPlaceholder()
    {
        var element = Element(3, new ParameterObservation("Mark", "TBD"));
        var rules = ParameterCheckRules.FromText("Mark", "TBD");

        var report = _engine.Check(new[] { element }, rules);

        var issue = report.Issues.Single();
        await Assert.That(issue.Kind).IsEqualTo(ParameterIssueKind.Placeholder);
        await Assert.That(issue.ParameterName).IsEqualTo("Mark");
        await Assert.That(report.EmptyCount).IsEqualTo(0);
    }

    [Test]
    public async Task Check_EmptyValueMatchingNoPlaceholder_OnlyReportsRequiredEmptyIssue()
    {
        var element = Element(3, new ParameterObservation("Mark", " "));
        var rules = ParameterCheckRules.FromText("Mark", " ");

        var report = _engine.Check(new[] { element }, rules);

        await Assert.That(report.Issues.Single().Kind).IsEqualTo(ParameterIssueKind.Empty);
        await Assert.That(rules.PlaceholderValues.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Check_MultipleElementsAndRules_AggregatesCounts()
    {
        var elements = new[]
        {
            Element(20, new ParameterObservation("Mark", "A-20"), new ParameterObservation("Comments", "TBD")),
            Element(10, new ParameterObservation("Comments", "")),
            Element(30, new ParameterObservation("Mark", "A-30"), new ParameterObservation("Comments", "Done"))
        };
        var rules = ParameterCheckRules.FromText("Mark\nComments", "TBD; N/A");

        var report = _engine.Check(elements, rules);

        await Assert.That(report.ElementsChecked).IsEqualTo(3);
        await Assert.That(report.IssuesFound).IsEqualTo(3);
        await Assert.That(report.MissingCount).IsEqualTo(1);
        await Assert.That(report.EmptyCount).IsEqualTo(1);
        await Assert.That(report.PlaceholderCount).IsEqualTo(1);
        await Assert.That(string.Join(",", report.Issues.Select(issue => issue.Element.Id + ":" + issue.Kind)))
            .IsEqualTo("10:Empty,10:Missing,20:Placeholder");
    }

    [Test]
    public async Task Check_NoRulesConfigured_ReturnsCleanReport()
    {
        var element = Element(1, new ParameterObservation("Mark", "TBD"));
        var rules = ParameterCheckRules.FromText(null, null);

        var report = _engine.Check(new[] { element }, rules);

        await Assert.That(report.ElementsChecked).IsEqualTo(1);
        await Assert.That(report.IsClean).IsTrue();
    }

    [Test]
    public async Task Check_NullArguments_Throw()
    {
        var rules = ParameterCheckRules.Create(null, null);
        await Assert.That(() => _engine.Check(null!, rules)).Throws<ArgumentNullException>();
        await Assert.That(() => _engine.Check(Array.Empty<ElementSnapshot>(), null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Rules_ParseTextAndNormalizeDuplicates()
    {
        var rules = ParameterCheckRules.FromText(" Mark ; mark\r\nComments;; ", " TBD\nTODO; tbd ; ");

        await Assert.That(string.Join("|", rules.RequiredParameters)).IsEqualTo("Mark|Comments");
        await Assert.That(string.Join("|", rules.PlaceholderValues)).IsEqualTo("TBD|TODO");
    }

    [Test]
    public async Task Observation_EmptyName_ThrowsAndNullValueBecomesEmpty()
    {
        await Assert.That(() => new ParameterObservation(" ", "x")).Throws<ArgumentException>();
        var observation = new ParameterObservation(" Mark ", null);
        await Assert.That(observation.Name).IsEqualTo("Mark");
        await Assert.That(observation.Value).IsEqualTo(string.Empty);
    }

    private static ElementSnapshot Element(long id, params ParameterObservation[] parameters)
        => new(id, "uid-" + id, "Element " + id, "Walls", parameters);
}
