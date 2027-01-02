using System.Text.Json.Nodes;
using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations.Core.Tests;

public sealed class OperationRegistryAndSchemaTests
{
    [Test]
    public async Task OperationIdAcceptsCanonicalAndRejectsUnsafeValues()
    {
        await Assert.That(OperationId.Parse("parameterchecker.set_text_parameter").Value)
            .IsEqualTo("parameterchecker.set_text_parameter");
        await Assert.That(OperationId.TryParse("Bad Upper", out _)).IsFalse();
        await Assert.That(OperationId.TryParse(".leading", out _)).IsFalse();
        await Assert.That(OperationId.TryParse("trailing-", out _)).IsFalse();
        await Assert.That(OperationId.TryParse(new string('a', 129), out _)).IsFalse();
    }

    [Test]
    public async Task DuplicateIdFromAnotherOwnerIsRejected()
    {
        var registry = new OperationRegistry();
        using var first = registry.Register("module-a", new[] { TestOperations.Echo() });

        var rejected = false;
        try
        {
            registry.Register("module-b", new[] { TestOperations.Echo() });
        }
        catch (DuplicateOperationException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
        await Assert.That(registry.Snapshot().Count).IsEqualTo(1);
    }

    [Test]
    public async Task DuplicateIdInsideOneRegistrationSetIsRejected()
    {
        var registry = new OperationRegistry();
        var rejected = false;
        try
        {
            registry.Register("module-a", new[] { TestOperations.Echo(), TestOperations.Echo() });
        }
        catch (DuplicateOperationException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
        await Assert.That(registry.Snapshot().Count).IsEqualTo(0);
    }

    [Test]
    public async Task HotReloadReplacesTheSameOwnerAndStaleHandleDoesNotRemoveNewBuild()
    {
        var registry = new OperationRegistry();
        var old = registry.Register("module-a", new[] { TestOperations.Echo() });
        var echo = TestOperations.Echo();
        var replacement = registry.Register("module-a", new[] { echo });

        old.Dispose();
        await Assert.That(registry.TryGet(TestOperations.EchoId, out var current)).IsTrue();
        await Assert.That(ReferenceEquals(current, echo)).IsTrue();

        replacement.Dispose();
        await Assert.That(registry.TryGet(TestOperations.EchoId, out _)).IsFalse();
    }

    [Test]
    public async Task OperationsArePrivateUntilExplicitlyExposedToMcp()
    {
        var registry = new OperationRegistry();
        using var handle = registry.Register("module-a", new[] { TestOperations.Echo(), TestOperations.Write(new FakeRuntime()) });

        await Assert.That(registry.Snapshot().Count).IsEqualTo(2);
        await Assert.That(registry.ExposedToMcp().Count).IsEqualTo(0);
        await Assert.That(registry.TryGetMcpTool(OperationMcpProtocol.ToolName(TestOperations.WriteId), out _)).IsFalse();

        var exposed = TestOperations.Echo(exposed: true);
        registry.Register("module-a", new[] { exposed });
        await Assert.That(registry.ExposedToMcp().Count).IsEqualTo(1);
        await Assert.That(registry.TryGetMcpTool(exposed.McpToolName, out var resolved)).IsTrue();
        await Assert.That(ReferenceEquals(resolved, exposed)).IsTrue();
    }

    [Test]
    public async Task SchemaIsDerivedFromInputDtoAndDisallowsUnknownFields()
    {
        var schema = OperationSchemaBinder.CreateSchema(typeof(SetTextInput));

        await Assert.That(schema["type"]?.GetValue<string>()).IsEqualTo("object");
        await Assert.That(schema["additionalProperties"]?.GetValue<bool>()).IsFalse();
        await Assert.That(schema["properties"]?["elementIds"]?["type"]?.GetValue<string>()).IsEqualTo("array");
        await Assert.That(schema["properties"]?["elementIds"]?["items"]?["type"]?.GetValue<string>()).IsEqualTo("integer");
        await Assert.That(schema["properties"]?["value"]?["type"]?.GetValue<string>()).IsEqualTo("string");
        await Assert.That(schema["properties"]?["value"]?["description"]?.GetValue<string>()).IsEqualTo("New text value.");
        var required = schema["required"] as JsonArray;
        await Assert.That(required).IsNotNull();
        await Assert.That(required!.Count).IsEqualTo(2);
    }

    [Test]
    public async Task BinderRejectsMissingWrongTypeAndUnknownArguments()
    {
        var missing = OperationSchemaBinder.TryBind(TestOperations.Json("{\"value\":\"x\"}"), typeof(SetTextInput), out _, out var missingIssues);
        var wrong = OperationSchemaBinder.TryBind(TestOperations.Json("{\"elementIds\":[\"1\"],\"value\":\"x\"}"), typeof(SetTextInput), out _, out var wrongIssues);
        var unknown = OperationSchemaBinder.TryBind(TestOperations.Json("{\"elementIds\":[1],\"value\":\"x\",\"extra\":true}"), typeof(SetTextInput), out _, out var unknownIssues);

        await Assert.That(missing.IsValid).IsFalse();
        await Assert.That(missingIssues.Any(issue => issue.Field == "elementIds")).IsTrue();
        await Assert.That(wrong.IsValid).IsFalse();
        await Assert.That(wrongIssues.Any(issue => issue.Field == "elementIds[0]")).IsTrue();
        await Assert.That(unknown.IsValid).IsFalse();
        await Assert.That(unknownIssues.Any(issue => issue.Code == "unknown_argument")).IsTrue();
    }

    [Test]
    public async Task BinderProducesTypedInputFromCamelCaseJson()
    {
        var validation = OperationSchemaBinder.TryBind(
            TestOperations.Json("{\"elementIds\":[10,20],\"value\":\"done\"}"),
            typeof(SetTextInput),
            out var raw,
            out var issues);

        await Assert.That(validation.IsValid).IsTrue();
        await Assert.That(issues.Count).IsEqualTo(0);
        var input = raw as SetTextInput;
        await Assert.That(input).IsNotNull();
        await Assert.That(input!.ElementIds.Length).IsEqualTo(2);
        await Assert.That(input.Value).IsEqualTo("done");
    }

    [Test]
    public async Task CanonicalJsonIgnoresPropertyOrderAndWhitespace()
    {
        var left = OperationJson.Canonicalize(TestOperations.Json("{ \"b\": 2, \"a\": { \"y\": true, \"x\": [1, 2] } }"));
        var right = OperationJson.Canonicalize(TestOperations.Json("{\"a\":{\"x\":[1,2],\"y\":true},\"b\":2}"));
        await Assert.That(left).IsEqualTo(right);
    }

    [Test]
    public async Task McpCatalogListsOnlyExposedOperationsAndAddsTransportControls()
    {
        var registry = new OperationRegistry();
        using var handle = registry.Register("tests", new[]
        {
            TestOperations.Echo(exposed: false),
            TestOperations.Write(new FakeRuntime(), exposed: true)
        });

        var tools = OperationMcpCatalog.Tools(registry);
        await Assert.That(tools.Count).IsEqualTo(1);
        await Assert.That(tools[0].Name).IsEqualTo(OperationMcpProtocol.ToolName(TestOperations.WriteId));
        await Assert.That(tools[0].ReadOnly).IsFalse();
        await Assert.That(tools[0].InputSchema["properties"]?["dryRun"]?["type"]?.GetValue<string>()).IsEqualTo("boolean");
        await Assert.That(tools[0].InputSchema["properties"]?["approvalToken"]?["type"]?.GetValue<string>()).IsEqualTo("string");
        await Assert.That(tools[0].InputSchema["additionalProperties"]?.GetValue<bool>()).IsFalse();
        await Assert.That(tools[0].InputSchema["properties"]?[OperationMcpProtocol.DryRunArgument]).IsNotNull();
    }

    [Test]
    public async Task McpBindStripsTransportFieldsAndRejectsUnknownBusinessFields()
    {
        var registry = new OperationRegistry();
        using var handle = registry.Register("tests", new[] { TestOperations.Write(new FakeRuntime(), exposed: true) });
        var registration = registry.ExposedToMcp().Single();

        var validation = OperationMcpCatalog.BindArguments(
            registration,
            TestOperations.Json("{\"elementIds\":[1],\"value\":\"x\",\"dryRun\":true,\"approvalToken\":\"opv_x\"}"),
            out var input,
            out var dryRun,
            out var token,
            out _);
        var invalid = OperationMcpCatalog.BindArguments(
            registration,
            TestOperations.Json("{\"elementIds\":[1],\"value\":\"x\",\"dryRun\":true,\"extra\":1}"),
            out _,
            out _,
            out _,
            out var invalidIssues);

        await Assert.That(validation.IsValid).IsTrue();
        await Assert.That(dryRun).IsTrue();
        await Assert.That(token).IsEqualTo("opv_x");
        await Assert.That(input is SetTextInput).IsTrue();
        await Assert.That(invalid.IsValid).IsFalse();
        await Assert.That(invalidIssues.Any(issue => issue.Code == "unknown_argument")).IsTrue();
    }
}
