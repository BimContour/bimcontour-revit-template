using System.Text.Json.Nodes;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.ParameterChecker.Core;

namespace BimContour.Revit.ParameterChecker.Core.Tests;

public sealed class TextParameterEditTests
{
    [Test]
    public async Task ValidInputPassesRules()
    {
        var input = new SetTextParameterInput
        {
            ElementIds = new long[] { 10, 20 },
            ParameterName = " Mark ",
            Value = "A-101"
        };

        await Assert.That(TextParameterEditRules.Validate(input).IsValid).IsTrue();
    }

    [Test]
    public async Task EmptyValueIsAllowedToClearATextParameter()
    {
        var input = new SetTextParameterInput
        {
            ElementIds = new long[] { 10 },
            ParameterName = "Description",
            Value = string.Empty
        };

        await Assert.That(TextParameterEditRules.Validate(input).IsValid).IsTrue();
    }

    [Test]
    public async Task ValidationReportsEachInvalidField()
    {
        var input = new SetTextParameterInput
        {
            ElementIds = new long[] { 0, -1, 0 },
            ParameterName = "  ",
            Value = null!
        };
        var result = TextParameterEditRules.Validate(input);
        var fields = result.Issues.Select(issue => issue.Field).ToList();

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(fields.Contains("elementIds")).IsTrue();
        await Assert.That(fields.Contains("parameterName")).IsTrue();
        await Assert.That(fields.Contains("value")).IsTrue();
    }

    [Test]
    public async Task DuplicateIdsAndOversizedInputAreRejected()
    {
        var duplicate = TextParameterEditRules.Validate(new SetTextParameterInput
        {
            ElementIds = new long[] { 7, 7 },
            ParameterName = "Mark",
            Value = "X"
        });
        var oversized = TextParameterEditRules.Validate(new SetTextParameterInput
        {
            ElementIds = Enumerable.Range(1, TextParameterEditRules.MaxElements + 1).Select(i => (long)i).ToArray(),
            ParameterName = "Mark",
            Value = "X"
        });

        await Assert.That(duplicate.IsValid).IsFalse();
        await Assert.That(duplicate.Issues.Any(issue => issue.Field == "elementIds")).IsTrue();
        await Assert.That(oversized.IsValid).IsFalse();
    }

    [Test]
    public async Task SchemaIncludesTypedPropertiesAndMcpControlsWithoutExposingPrivateOperations()
    {
        var schema = OperationSchemaBinder.CreateSchema(typeof(SetTextParameterInput));

        await Assert.That(schema["properties"]?["elementIds"]?["items"]?["type"]?.GetValue<string>()).IsEqualTo("integer");
        await Assert.That(schema["properties"]?["parameterName"]?["type"]?.GetValue<string>()).IsEqualTo("string");
        await Assert.That(schema["properties"]?["excludedUniqueIds"]?["type"]?.GetValue<string>()).IsEqualTo("array");
        await Assert.That(schema["properties"]?["conflictPolicy"]?["enum"]).IsNotNull();
        await Assert.That(schema["properties"]?["conflictPolicy"]?["enum"]!.AsArray().Count).IsEqualTo(3);
        await Assert.That(schema["additionalProperties"]?.GetValue<bool>()).IsFalse();
    }

    [Test]
    public async Task ConflictPolicyAndExclusionsAreValidated()
    {
        var invalidPolicy = TextParameterEditRules.Validate(new SetTextParameterInput
        {
            ElementIds = new long[] { 10 },
            ParameterName = "Mark",
            Value = "X",
            ConflictPolicy = "ignore"
        });
        var invalidExclusion = TextParameterEditRules.Validate(new SetTextParameterInput
        {
            ElementIds = new long[] { 10 },
            ParameterName = "Mark",
            Value = "X",
            ExcludedUniqueIds = new[] { " " }
        });
        var valid = TextParameterEditRules.Validate(new SetTextParameterInput
        {
            ElementIds = new long[] { 10 },
            ParameterName = "Mark",
            Value = "X",
            ConflictPolicy = "review",
            ExcludedUniqueIds = new[] { "uid-10" }
        });

        await Assert.That(invalidPolicy.Issues.Any(issue => issue.Field == "conflictPolicy")).IsTrue();
        await Assert.That(invalidExclusion.Issues.Any(issue => issue.Field == "excludedUniqueIds")).IsTrue();
        await Assert.That(valid.IsValid).IsTrue();
    }
}
