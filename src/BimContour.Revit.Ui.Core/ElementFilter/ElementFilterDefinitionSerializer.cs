using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BimContour.Revit.Ui.Core.ElementFilter;

/// <summary>
///     Persists <see cref="ElementFilterDefinition" /> as camelCase JSON with enums stored as names,
///     so a saved filter stays readable and survives enum reordering. Both directions return
///     <see langword="null" /> instead of throwing: a missing or corrupt payload must not prevent a
///     plugin window from opening.
/// </summary>
public static class ElementFilterDefinitionSerializer
{
    // Plain options only: no explicit resolver, MakeReadOnly or custom encoder. They bind to
    // whichever System.Text.Json the shared Revit process loaded first and fail during static
    // initialization (see AssignerJson in BimContour.Revit.AssignerClass.Core).
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Serializes a definition; returns <see langword="null" /> when it cannot be written.</summary>
    public static string? Serialize(ElementFilterDefinition? definition)
    {
        if (definition is null) return null;

        try
        {
            return JsonSerializer.Serialize(ToDto(definition), SerializerOptions);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Deserializes a definition; returns <see langword="null" /> when the payload is empty or
    ///     malformed. Null collections and null rule entries read as absent.
    /// </summary>
    public static ElementFilterDefinition? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            // IsNullOrWhiteSpace carries no NotNullWhen annotation on netstandard2.0.
            var dto = JsonSerializer.Deserialize<DefinitionDto>(json!, SerializerOptions);
            if (dto is null) return null;

            var categoryKeys = (dto.CategoryKeys ?? new List<string>())
                .Where(key => key is not null)
                .ToArray();
            var rules = (dto.Rules ?? new List<RuleDto>())
                .Where(rule => rule?.ParameterName is not null)
                .Select(rule => new ParameterEqualityRule(
                    rule!.ParameterName!,
                    rule.Value ?? string.Empty,
                    rule.Operator,
                    rule.Tolerance ?? ParameterEqualityRule.DefaultTolerance))
                .ToArray();

            return new ElementFilterDefinition(categoryKeys, rules, dto.Logic);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static DefinitionDto ToDto(ElementFilterDefinition definition)
    {
        return new DefinitionDto
        {
            Logic = definition.Logic,
            CategoryKeys = definition.CategoryKeys.ToList(),
            Rules = definition.Rules
                .Select(rule => new RuleDto
                {
                    ParameterName = rule.ParameterName,
                    Value = rule.Value,
                    Operator = rule.Operator,
                    Tolerance = rule.Tolerance
                })
                .ToList()
        };
    }

    private sealed class DefinitionDto
    {
        public ElementFilterLogic Logic { get; set; }

        public List<string>? CategoryKeys { get; set; }

        public List<RuleDto>? Rules { get; set; }
    }

    private sealed class RuleDto
    {
        public string? ParameterName { get; set; }

        public string? Value { get; set; }

        public ParameterRuleOperator Operator { get; set; }

        public double? Tolerance { get; set; }
    }
}
