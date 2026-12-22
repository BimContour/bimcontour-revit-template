using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace BimContour.Revit.Mcp.Server;

/// <summary>
///     Compiles the body of a <c>send_code</c> script into an assembly the Revit-side bridge can load.
/// </summary>
/// <remarks>
///     Compilation runs in the stdio server process, never inside Revit: the bridge only receives the
///     resulting bytes (see <c>McpAssemblyExecutor</c>). The wrapper gives the agent a fixed entry
///     point — <c>public static string Execute(Document document, object[] parameters)</c> — and a
///     small, predictable set of usings; the references come from the running Revit session
///     (<c>bridge_status.apiAssemblies</c>), so the script compiles against the exact API version.
/// </remarks>
internal static class ScriptCompiler
{
    private const string Header =
        "// Compiled by BimContour MCP; the user allowed code execution in the plugin settings.\n"
        + "using System;\n"
        + "using System.Collections.Generic;\n"
        + "using System.Linq;\n"
        + "using Newtonsoft.Json.Linq;\n"
        + "using Autodesk.Revit.DB;\n"
        + "using Autodesk.Revit.UI;\n"
        + "namespace McpScript\n"
        + "{\n"
        + "    public static class Script\n"
        + "    {\n"
        + "        public static string Execute(Document document, object[] parameters)\n"
        + "        {\n";

    private const string Footer = "\n        }\n    }\n}\n";

    /// <summary>The number of template lines before the user body; diagnostics are reported relative to it.</summary>
    private static readonly int HeaderLineCount = Header.Count(character => character == '\n');

    /// <summary>Compiles the script body.</summary>
    /// <param name="code">The body of <c>Execute(Document document, object[] parameters)</c>.</param>
    /// <param name="apiAssemblyPaths">The Revit API assembly paths reported by the bridge.</param>
    /// <returns>The assembly bytes, or a human-readable compilation error.</returns>
    public static (byte[]? Assembly, string? Error) Compile(string code, IReadOnlyList<string> apiAssemblyPaths)
    {
        var source = Header + code + Footer;

        var parseOptions = new CSharpParseOptions(documentationMode: DocumentationMode.None);
        var tree = CSharpSyntaxTree.ParseText(source, parseOptions);
        var compilation = CSharpCompilation.Create(
            "McpScript_" + Guid.NewGuid().ToString("N"),
            new[] { tree },
            CollectReferences(apiAssemblyPaths),
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release,
                allowUnsafe: false,
                nullableContextOptions: NullableContextOptions.Disable));

        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success)
        {
            var errors = result.Diagnostics
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .Select(FormatDiagnostic)
                .Take(20)
                .ToList();

            return (null, string.Join(Environment.NewLine, errors));
        }

        return (stream.ToArray(), null);
    }

    private static string FormatDiagnostic(Diagnostic diagnostic)
    {
        var line = diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1;
        var userLine = line - HeaderLineCount;

        return userLine > 0
            ? $"строка {userLine}: {diagnostic.GetMessage()} ({diagnostic.Id})"
            : $"{diagnostic.GetMessage()} ({diagnostic.Id})";
    }

    private static IReadOnlyList<MetadataReference> CollectReferences(IReadOnlyList<string> apiAssemblyPaths)
    {
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || !seen.Add(path!)) return;
            paths.Add(path!);
        }

        foreach (var apiPath in apiAssemblyPaths) Add(apiPath);

        // The wrapper offers Newtonsoft.Json.Linq to the script; the assembly may not be loaded in
        // the server process yet, so reference it explicitly instead of relying on GetAssemblies.
        Add(typeof(Newtonsoft.Json.Linq.JObject).Assembly.Location);

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic) continue;

            try
            {
                Add(assembly.Location);
            }
            catch (NotSupportedException)
            {
                // A dynamic or byte-loaded assembly has no location; the compiler does not need it.
            }
        }

        // Facades that hold the BCL types Roslyn may bind through even when no assembly uses them yet.
        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
        if (!string.IsNullOrEmpty(runtimeDirectory))
        {
            foreach (var facade in new[] { "System.Runtime.dll", "netstandard.dll", "System.Core.dll" })
                Add(Path.Combine(runtimeDirectory, facade));
        }

        return paths.Select(path => MetadataReference.CreateFromFile(path)).ToList();
    }
}
