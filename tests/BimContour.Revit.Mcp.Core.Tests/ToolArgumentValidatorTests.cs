using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The bridge validates a request against the tool's declared arguments before the Revit thread
///     sees it: a typo, a missing wrapper property or a wrong JSON type becomes a precise error instead
///     of a ported command failing deep inside with a confusing trace.
/// </summary>
public sealed class ToolArgumentValidatorTests
{
    private static McpToolDefinition DeleteTool()
        => new(
            "delete_element",
            readOnly: false,
            new ToolText("Удалить элементы.", "Delete elements."),
            new ToolArgument[]
            {
                new(
                    "elementIds",
                    ToolArgumentType.Array,
                    new ToolText("Id элементов.", "Element ids."),
                    required: true,
                    itemType: ToolArgumentType.Integer)
            });

    private static McpToolDefinition OptionalTool()
        => new(
            "get_selected_elements",
            readOnly: true,
            new ToolText("Выделение.", "Selection."),
            new ToolArgument[]
            {
                new("limit", ToolArgumentType.Integer, new ToolText("Лимит.", "Limit.")),
                new("useLeader", ToolArgumentType.Boolean, new ToolText("Выноска.", "Leader."))
            });

    [Test]
    public async Task ValidRequestHasNoErrors()
    {
        var errors = ToolArgumentValidator.Validate(
            new JObject { ["elementIds"] = new JArray(1, 2, 3) },
            DeleteTool());

        await Assert.That(errors.Count).IsEqualTo(0);
    }

    [Test]
    public async Task UnknownArgumentIsReportedByName()
    {
        var errors = ToolArgumentValidator.Validate(
            new JObject { ["elementIds"] = new JArray(1), ["elementids"] = new JArray(2) },
            DeleteTool());

        var error = errors.Single();
        await Assert.That(error.Kind).IsEqualTo(ToolArgumentErrorKind.UnknownArgument);
        await Assert.That(error.ArgumentName).IsEqualTo("elementids");
    }

    [Test]
    public async Task MissingRequiredArgumentIsReported()
    {
        var errors = ToolArgumentValidator.Validate(new JObject(), DeleteTool());

        var error = errors.Single();
        await Assert.That(error.Kind).IsEqualTo(ToolArgumentErrorKind.MissingArgument);
        await Assert.That(error.ArgumentName).IsEqualTo("elementIds");
    }

    [Test]
    public async Task ExplicitNullCountsAsMissing()
    {
        var errors = ToolArgumentValidator.Validate(
            new JObject { ["elementIds"] = JValue.CreateNull() },
            DeleteTool());

        await Assert.That(errors.Single().Kind).IsEqualTo(ToolArgumentErrorKind.MissingArgument);
    }

    [Test]
    public async Task WrongItemTypeIsReportedWithTheActualType()
    {
        var errors = ToolArgumentValidator.Validate(
            new JObject { ["elementIds"] = new JArray(1, "two") },
            DeleteTool());

        var error = errors.Single();
        await Assert.That(error.Kind).IsEqualTo(ToolArgumentErrorKind.WrongType);
        await Assert.That(error.Expected).IsEqualTo(ToolArgumentType.Array);
        await Assert.That(error.Actual).IsEqualTo("array");
    }

    [Test]
    public async Task WholeNumberFloatIsAcceptedAsInteger()
    {
        var errors = ToolArgumentValidator.Validate(
            new JObject { ["limit"] = 12.0 },
            OptionalTool());

        await Assert.That(errors.Count).IsEqualTo(0);
    }

    [Test]
    public async Task FractionalFloatIsRejectedForIntegerArgument()
    {
        var errors = ToolArgumentValidator.Validate(
            new JObject { ["limit"] = 12.5 },
            OptionalTool());

        var error = errors.Single();
        await Assert.That(error.Kind).IsEqualTo(ToolArgumentErrorKind.WrongType);
        await Assert.That(error.ArgumentName).IsEqualTo("limit");
        await Assert.That(error.Actual).IsEqualTo("number");
    }

    [Test]
    public async Task WrongScalarTypeIsReported()
    {
        var errors = ToolArgumentValidator.Validate(
            new JObject { ["useLeader"] = "yes" },
            OptionalTool());

        var error = errors.Single();
        await Assert.That(error.Kind).IsEqualTo(ToolArgumentErrorKind.WrongType);
        await Assert.That(error.ArgumentName).IsEqualTo("useLeader");
        await Assert.That(error.Actual).IsEqualTo("string");
    }

    [Test]
    public async Task FreeFormToolSkipsValidation()
    {
        var definition = new McpToolDefinition(
            "create_grid",
            readOnly: false,
            new ToolText("Оси.", "Grid."),
            allowUnknownArguments: true);

        var errors = ToolArgumentValidator.Validate(
            new JObject { ["spacing"] = 6000, ["xCount"] = 5, ["unknownExtra"] = true },
            definition);

        await Assert.That(errors.Count).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyParametersOfAToolWithoutArgumentsAreValid()
    {
        var definition = new McpToolDefinition(
            "get_current_view_info",
            readOnly: true,
            new ToolText("Вид.", "View."));

        var errors = ToolArgumentValidator.Validate(new JObject(), definition);

        await Assert.That(errors.Count).IsEqualTo(0);
    }

    [Test]
    public async Task UnknownArgumentOnAToolWithoutArgumentsIsReported()
    {
        var definition = new McpToolDefinition(
            "get_current_view_info",
            readOnly: true,
            new ToolText("Вид.", "View."));

        var errors = ToolArgumentValidator.Validate(new JObject { ["viewId"] = 42 }, definition);

        await Assert.That(errors.Single().Kind).IsEqualTo(ToolArgumentErrorKind.UnknownArgument);
    }
}
