using System;
using System.Collections.Generic;

namespace BimContour.Revit.Abstractions;

/// <summary>
///     Optional extension of <see cref="IBimContourSkill" />: the skill declares its tool arguments so
///     the MCP bridge can publish an <c>inputSchema</c> and reject a malformed request before it
///     reaches the Revit thread. A skill that does not implement this interface keeps the permissive
///     schema and receives whatever the client sent.
/// </summary>
/// <remarks>
///     Argument values arrive normalized as strings (<see cref="BimContourSkillArguments" />), so a
///     declared argument is either a single string or an array of strings. Descriptions are resolved
///     by the skill itself through <see cref="BimContourSkillContext.IsRussian" />.
/// </remarks>
public interface IBimContourSkillWithArguments
{
    /// <summary>The arguments the skill understands, in the order they should be shown.</summary>
    IReadOnlyList<BimContourSkillArgument> Arguments { get; }
}

/// <summary>One declared argument of a plugin skill.</summary>
public sealed class BimContourSkillArgument
{
    /// <summary>Creates the argument description.</summary>
    /// <param name="name">The JSON property name the skill reads.</param>
    /// <param name="description">The hint shown to the AI client in the tool schema.</param>
    /// <param name="required">Whether the skill refuses to run without the argument.</param>
    /// <param name="isArray">Whether the argument is an array of strings rather than a single string.</param>
    public BimContourSkillArgument(string name, string description, bool required = false, bool isArray = false)
    {
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Argument name must not be empty.", nameof(name))
            : name;
        Description = description ?? string.Empty;
        Required = required;
        IsArray = isArray;
    }

    /// <summary>The JSON property name.</summary>
    public string Name { get; }

    /// <summary>The hint shown to the AI client.</summary>
    public string Description { get; }

    /// <summary>Whether the skill refuses to run without the argument.</summary>
    public bool Required { get; }

    /// <summary>Whether the argument is an array of strings.</summary>
    public bool IsArray { get; }
}
