using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class ElementFilterDefinitionSerializerTests
{
    [Test]
    public async Task RoundTrip_PreservesEveryField()
    {
        var original = new ElementFilterDefinition(
            new[] { "OST_Walls", "OST_Doors" },
            new[]
            {
                new ParameterEqualityRule("Имя", "Стена", ParameterRuleOperator.Contains),
                new ParameterEqualityRule("Высота", "3000", ParameterRuleOperator.GreaterOrEqual, 0.01)
            },
            ElementFilterLogic.Or);

        var json = ElementFilterDefinitionSerializer.Serialize(original);
        var restored = ElementFilterDefinitionSerializer.Deserialize(json!);

        await Assert.That(json).IsNotNull();
        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Logic).IsEqualTo(ElementFilterLogic.Or);
        await Assert.That(restored.CategoryKeys).IsEquivalentTo(new[] { "OST_Walls", "OST_Doors" });
        await Assert.That(restored.Rules.Count).IsEqualTo(2);
        await Assert.That(restored.Rules[0].ParameterName).IsEqualTo("Имя");
        await Assert.That(restored.Rules[0].Value).IsEqualTo("Стена");
        await Assert.That(restored.Rules[0].Operator).IsEqualTo(ParameterRuleOperator.Contains);
        await Assert.That(restored.Rules[0].Tolerance).IsEqualTo(ParameterEqualityRule.DefaultTolerance);
        await Assert.That(restored.Rules[1].ParameterName).IsEqualTo("Высота");
        await Assert.That(restored.Rules[1].Operator).IsEqualTo(ParameterRuleOperator.GreaterOrEqual);
        await Assert.That(restored.Rules[1].Tolerance).IsEqualTo(0.01);
    }

    [Test]
    public async Task Serialize_WritesEnumsAsNames()
    {
        var definition = new ElementFilterDefinition(
            Array.Empty<string>(),
            new[] { new ParameterEqualityRule("Высота", "3000", ParameterRuleOperator.GreaterOrEqual) },
            ElementFilterLogic.Or);

        var json = ElementFilterDefinitionSerializer.Serialize(definition);

        await Assert.That(json).Contains("\"Or\"");
        await Assert.That(json).Contains("\"GreaterOrEqual\"");
    }

    [Test]
    public async Task PresenceOperator_RoundTripsAsExists()
    {
        var definition = new ElementFilterDefinition(
            Array.Empty<string>(),
            new[] { new ParameterEqualityRule("Demo_Назначение", string.Empty, ParameterRuleOperator.Exists) });

        var json = ElementFilterDefinitionSerializer.Serialize(definition);
        var restored = ElementFilterDefinitionSerializer.Deserialize(json!);

        await Assert.That(json).Contains("\"Exists\"");
        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules[0].Operator).IsEqualTo(ParameterRuleOperator.Exists);
        await Assert.That(restored.Rules[0].Value).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Serialize_Null_ReturnsNull()
    {
        await Assert.That(ElementFilterDefinitionSerializer.Serialize(null)).IsNull();
    }

    [Test]
    public async Task Deserialize_NullOrEmpty_ReturnsNull()
    {
        await Assert.That(ElementFilterDefinitionSerializer.Deserialize(null)).IsNull();
        await Assert.That(ElementFilterDefinitionSerializer.Deserialize(string.Empty)).IsNull();
        await Assert.That(ElementFilterDefinitionSerializer.Deserialize("   ")).IsNull();
    }

    [Test]
    public async Task Deserialize_MalformedJson_ReturnsNull()
    {
        await Assert.That(ElementFilterDefinitionSerializer.Deserialize("{not json")).IsNull();
    }

    [Test]
    public async Task Deserialize_UnknownEnumValue_ReturnsNull()
    {
        await Assert.That(ElementFilterDefinitionSerializer.Deserialize("""{"logic":"Xor"}""")).IsNull();
    }

    [Test]
    public async Task Deserialize_MissingCollections_ProducesEmptyDefinition()
    {
        var definition = ElementFilterDefinitionSerializer.Deserialize("{}");

        await Assert.That(definition).IsNotNull();
        await Assert.That(definition!.IsEmpty).IsTrue();
    }

    [Test]
    public async Task Deserialize_NullEntriesAndMissingTolerance_AreHandled()
    {
        const string json = """
                            {
                              "categoryKeys": [null, "OST_Walls"],
                              "rules": [
                                null,
                                { "parameterName": "Высота", "value": "3000" },
                                { "parameterName": null, "value": "ignored" }
                              ]
                            }
                            """;

        var definition = ElementFilterDefinitionSerializer.Deserialize(json);

        await Assert.That(definition).IsNotNull();
        await Assert.That(definition!.CategoryKeys).IsEquivalentTo(new[] { "OST_Walls" });
        await Assert.That(definition.Rules.Count).IsEqualTo(1);
        await Assert.That(definition.Rules[0].ParameterName).IsEqualTo("Высота");
        await Assert.That(definition.Rules[0].Operator).IsEqualTo(ParameterRuleOperator.Equals);
        await Assert.That(definition.Rules[0].Tolerance).IsEqualTo(ParameterEqualityRule.DefaultTolerance);
    }
}
