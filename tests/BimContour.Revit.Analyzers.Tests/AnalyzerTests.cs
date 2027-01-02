using System.Collections.Immutable;
using BimContour.Revit.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace BimContour.Revit.Analyzers.Tests;

public sealed class AnalyzerTests
{
    private const string Stubs = """
        namespace Autodesk.Revit.DB
        {
            public class Document { }
            public class ElementId
            {
                public int IntegerValue => 0;
                public long Value => 0;
            }
        }
        namespace Autodesk.Revit.UI
        {
            public interface IExternalCommand { }
            public class Application
            {
                public event System.EventHandler Idling;
                public void Raise() { Idling?.Invoke(this, System.EventArgs.Empty); }
            }
        }
        namespace Autodesk.Revit.Attributes
        {
            public enum TransactionMode { Manual, ReadOnly }
            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class TransactionAttribute : System.Attribute
            {
                public TransactionAttribute(TransactionMode mode) { }
            }
        }
        namespace Nice3point.Revit.Toolkit.External
        {
            public abstract class ExternalCommand { public abstract void Execute(); }
        }
        namespace BimContour.Revit.Ui.HotReload
        {
            public abstract class HotCommand : Nice3point.Revit.Toolkit.External.ExternalCommand { }
        }
        namespace BimContour.Revit.Operations.Core
        {
            public readonly struct OperationId
            {
                public static OperationId Parse(string value) => default;
            }
        }
        """;

    private static readonly ImmutableArray<DiagnosticAnalyzer> AllAnalyzers = ImmutableArray.Create<DiagnosticAnalyzer>(
        new CoreBoundaryAnalyzer(),
        new CommandDeclarationAnalyzer(),
        new ElementIdCompatibilityAnalyzer(),
        new ThreadingAndRetentionAnalyzer(),
        new WpfResourcePathAnalyzer(),
        new DuplicateOperationIdAnalyzer());

    private static ImmutableArray<MetadataReference> References()
    {
        var trusted = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty;
        return trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToImmutableArray();
    }

    private static CSharpCompilation Compilation(string source, string assemblyName = "Sample.Module")
    {
        // Mark the shared contract stubs as generated so the analyzers do not report on them.
        var stubs = CSharpSyntaxTree.ParseText(Stubs,
            new CSharpParseOptions(LanguageVersion.Latest), path: "Contracts.g.cs");
        var tree = CSharpSyntaxTree.ParseText(source,
            new CSharpParseOptions(LanguageVersion.Latest), path: "Test.cs");
        return CSharpCompilation.Create(assemblyName, new[] { stubs, tree }, References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source, string assemblyName = "Sample.Module")
    {
        var compilation = Compilation(source, assemblyName);
        var withAnalyzers = compilation.WithAnalyzers(AllAnalyzers);
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    [Test]
    public async Task CoreBoundaryFlagsRevitUsingButAllowsModuleAdapter()
    {
        const string body = "public sealed class Rules { }";
        var violating = await Analyze("using Autodesk.Revit.DB;\n" + body, "Sample.Core");
        var allowed = await Analyze("using Autodesk.Revit.DB;\n" + body, "Sample.Module");
        var coreWithoutRevit = await Analyze("using System;\n" + body, "Sample.Core");

        await Assert.That(violating.Any(item => item.Id == "BIMC001")).IsTrue();
        await Assert.That(allowed.Any(item => item.Id == "BIMC001")).IsFalse();
        await Assert.That(coreWithoutRevit.Any(item => item.Id == "BIMC001")).IsFalse();
    }

    [Test]
    public async Task DirectExternalCommandIsFlaggedButHotCommandWithTransactionIsClean()
    {
        var direct = await Analyze("""
            using Autodesk.Revit.Attributes;
            [Transaction(TransactionMode.Manual)]
            public sealed class LegacyCommand : Nice3point.Revit.Toolkit.External.ExternalCommand
            {
                public override void Execute() { }
            }
            """);
        var hot = await Analyze("""
            using Autodesk.Revit.Attributes;
            using BimContour.Revit.Ui.HotReload;
            [Transaction(TransactionMode.Manual)]
            public sealed class ModernCommand : HotCommand
            {
                public override void Execute() { }
            }
            """);
        var manualMode = await Analyze("""
            [Autodesk.Revit.Attributes.Transaction(Autodesk.Revit.Attributes.TransactionMode.ReadOnly)]
            public sealed class MissingUsingCommand : Nice3point.Revit.Toolkit.External.ExternalCommand
            {
                public override void Execute() { }
            }
            """);

        await Assert.That(direct.Any(item => item.Id == "BIMC002")).IsTrue();
        await Assert.That(direct.Any(item => item.Id == "BIMC008")).IsFalse();
        await Assert.That(hot.Any(item => item.Id is "BIMC002" or "BIMC008")).IsFalse();
        await Assert.That(manualMode.Any(item => item.Id == "BIMC008")).IsFalse();
    }

    [Test]
    public async Task MissingTransactionDeclarationIsFlagged()
    {
        var diagnostics = await Analyze("""
            using BimContour.Revit.Ui.HotReload;
            public sealed class NoTransactionCommand : HotCommand
            {
                public override void Execute() { }
            }
            """);

        var diagnostic = diagnostics.Single(item => item.Id == "BIMC008");
        await Assert.That(diagnostic.GetMessage()).Contains("NoTransactionCommand");
    }

    [Test]
    public async Task ElementIdDirectValueIsFlaggedAndCompatHelperIsAllowed()
    {
        var violating = await Analyze("""
            using Autodesk.Revit.DB;
            public sealed class Reader
            {
                public long Read(ElementId id) => id.IntegerValue + id.Value;
            }
            """);
        var allowed = await Analyze("""
            using Autodesk.Revit.DB;
            public static class RevitIdCompat
            {
                public static long ToInt64(ElementId id) => id.Value;
            }
            """);

        await Assert.That(violating.Count(item => item.Id == "BIMC003")).IsEqualTo(2);
        await Assert.That(allowed.Any(item => item.Id == "BIMC003")).IsFalse();
    }

    [Test]
    public async Task TaskRunRetainedDocumentAndUnreleasedEventAreFlagged()
    {
        var diagnostics = await Analyze("""
            using System.Threading.Tasks;
            using Autodesk.Revit.DB;
            using Autodesk.Revit.UI;
            public sealed class Leaky
            {
                private Document _document;
                public Document Current => _document;
                public void Start(Application app)
                {
                    app.Idling += OnIdling;
                    Task.Run(() => { });
                }
                private void OnIdling(object sender, System.EventArgs args) { }
            }
            """);

        await Assert.That(diagnostics.Any(item => item.Id == "BIMC004")).IsTrue();
        await Assert.That(diagnostics.Count(item => item.Id == "BIMC005")).IsEqualTo(2);
        await Assert.That(diagnostics.Any(item => item.Id == "BIMC009")).IsTrue();
    }

    [Test]
    public async Task MatchingUnsubscribeAndStaticOrLocalDocumentAvoidLifetimeWarnings()
    {
        var diagnostics = await Analyze("""
            using Autodesk.Revit.DB;
            using Autodesk.Revit.UI;
            public sealed class Clean
            {
                private static Document Document;
                public void Wire(Application app)
                {
                    app.Idling += OnIdling;
                    app.Idling -= OnIdling;
                    Document local = null;
                    local = new Document();
                }
                private void OnIdling(object sender, System.EventArgs args) { }
            }
            """);

        await Assert.That(diagnostics.Any(item => item.Id is "BIMC004" or "BIMC005" or "BIMC009")).IsFalse();
    }

    [Test]
    public async Task AbsolutePackUriIsFlaggedAndRelativeResourceIsAllowed()
    {
        var violating = await Analyze("""public sealed class Images { public string Bad => "/Sample.123;component/Icons/Icon.png"; }""");
        var allowed = await Analyze("""public sealed class Images { public string Good => "Icons/Icon.png"; }""");

        await Assert.That(violating.Any(item => item.Id == "BIMC006")).IsTrue();
        await Assert.That(allowed.Any(item => item.Id == "BIMC006")).IsFalse();
    }

    [Test]
    public async Task DuplicateOperationIdWithinProjectIsFlaggedAndDistinctIdsAreClean()
    {
        var duplicate = await Analyze("""
            using BimContour.Revit.Operations.Core;
            public static class Ids
            {
                public static OperationId A = OperationId.Parse("sample.action");
                public static OperationId B = OperationId.Parse("sample.action");
            }
            """);
        var distinct = await Analyze("""
            using BimContour.Revit.Operations.Core;
            public static class Ids
            {
                public static OperationId A = OperationId.Parse("sample.action");
                public static OperationId B = OperationId.Parse("sample.other");
            }
            """);

        await Assert.That(duplicate.Count(item => item.Id == "BIMC007")).IsEqualTo(1);
        await Assert.That(distinct.Any(item => item.Id == "BIMC007")).IsFalse();
    }

    [Test]
    public async Task TransactionCodeFixAddsUsingAndManualAttribute()
    {
        const string source = """
            using BimContour.Revit.Ui.HotReload;
            public sealed class NoTransactionCommand : HotCommand
            {
                public override void Execute() { }
            }
            """;
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Create(),
            "FixSample", "FixSample", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest)));
        foreach (var reference in References()) project = project.AddMetadataReference(reference);
        var document = project.AddDocument("Command.cs", Stubs + "\n" + source);
        var compilation = await document.Project.GetCompilationAsync();
        var diagnostics = await compilation!.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new CommandDeclarationAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
        var diagnostic = diagnostics.Single(item => item.Id == "BIMC008");
        var actions = new List<CodeAction>();
        var fix = new TransactionCodeFix();
        await fix.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic,
            (action, _) => actions.Add(action), CancellationToken.None));
        await Assert.That(actions.Count).IsEqualTo(1);

        var operations = await actions[0].GetOperationsAsync(CancellationToken.None);
        var apply = operations.OfType<ApplyChangesOperation>().Single();
        var changed = apply.ChangedSolution.GetDocument(document.Id)!;
        var text = (await changed.GetTextAsync()).ToString();
        await Assert.That(text).Contains("using Autodesk.Revit.Attributes;");
        await Assert.That(text).Contains("[Transaction(TransactionMode.Manual)]");
        await Assert.That(text).Contains("class NoTransactionCommand");
    }
}
