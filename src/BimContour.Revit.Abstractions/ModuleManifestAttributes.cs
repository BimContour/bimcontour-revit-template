using System;

namespace BimContour.Revit.Abstractions;

/// <summary>
///     Declares the stable module manifest. Assembly-level metadata is read by the host before any
///     plugin is instantiated; missing legacy attributes are treated as a compatible legacy module.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class BimContourModuleAttribute : Attribute
{
    public BimContourModuleAttribute(string id, string version)
    {
        Id = id;
        Version = version;
    }

    /// <summary>Stable lower-case dotted id, for example <c>bimcontour.parameterchecker</c>.</summary>
    public string Id { get; }

    /// <summary>Semantic module version, for example <c>1.0.0</c>.</summary>
    public string Version { get; }

    /// <summary>Human-readable module title; defaults to the id.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Version range of compatible hosts; default any. Example <c>&gt;=1.0.0 &lt;2.0.0</c>.</summary>
    public string SupportedHostVersions { get; set; } = "*";

    /// <summary>Inclusive Revit years, e.g. <c>2022-2027</c> or <c>2024,2025</c>.</summary>
    public string SupportedRevitVersions { get; set; } = "*";

    /// <summary>Comma-separated capabilities this module provides.</summary>
    public string Capabilities { get; set; } = "";
}

/// <summary>Declares one module dependency and the semantic version range it accepts.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class BimContourModuleDependencyAttribute : Attribute
{
    public BimContourModuleDependencyAttribute(string id, string versionRange = "*")
    {
        Id = id;
        VersionRange = versionRange;
    }

    public string Id { get; }
    public string VersionRange { get; }
}
