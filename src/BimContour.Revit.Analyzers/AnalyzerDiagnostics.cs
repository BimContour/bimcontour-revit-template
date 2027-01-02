using Microsoft.CodeAnalysis;

namespace BimContour.Revit.Analyzers;

internal static class AnalyzerDiagnostics
{
    private const string Category = "BimContour.Architecture";

    public static readonly DiagnosticDescriptor CoreBoundary = new(
        "BIMC001",
        "Core project must not reference the Revit API",
        "'{0}' is a Revit-free Core project but references '{1}'. Move Revit adapters into the module project.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "*.Core projects stay independent of the Revit API so rules, schemas and operation policy can be tested without Revit.");

    public static readonly DiagnosticDescriptor HotCommand = new(
        "BIMC002",
        "External command should use HotCommand",
        "Command '{0}' derives directly from ExternalCommand and bypasses the hot-reload route. Derive from HotCommand or OperationRibbonCommand.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "BimContour modules route ribbon clicks to the newest stamped build through HotCommand/OperationRibbonCommand.");

    public static readonly DiagnosticDescriptor ElementIdCompatibility = new(
        "BIMC003",
        "Use the version-neutral ElementId helper",
        "'{0}' uses ElementId.{1} directly. Use RevitIdCompat/ElementIdCompat so Revit 2022–2027 stay compatible.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "ElementId.Value is 64-bit from Revit 2024; IntegerValue is deprecated. A version-neutral helper keeps modules source-compatible.");

    public static readonly DiagnosticDescriptor UnsafeThreadAccess = new(
        "BIMC004",
        "Revit work must not be started with Task.Run/Thread",
        "'{0}' starts background work that must not touch Revit objects. Use RevitTaskExecutor, an ExternalEvent or the shared operation dispatcher.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The Revit API is thread-affine. This heuristic flags Task.Run/Task.Factory.StartNew/Thread starts in modules; it cannot prove what the lambda body touches.");

    public static readonly DiagnosticDescriptor RetainedDocument = new(
        "BIMC005",
        "Do not retain a Revit Document in a field or property",
        "'{0}' stores a Document reference as a {1}. Store its document key/UniqueIds and resolve the live document per call.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Documents can close or be replaced while an add-in stays loaded; retaining one risks stale references and leaks.");

    public static readonly DiagnosticDescriptor AbsolutePackUri = new(
        "BIMC006",
        "Do not use an absolute pack URI for module resources",
        "The string '{0}' contains an absolute assembly pack URI. Use a relative resource path so stamped Debug assemblies keep loading.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Debug module assemblies are stamped; /Assembly;component/... pack URIs break at runtime.");

    public static readonly DiagnosticDescriptor DuplicateOperationId = new(
        "BIMC007",
        "Duplicate operation id in this project",
        "Operation id '{0}' is used more than once in this project. Use a unique stable id for every operation.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The runtime registry rejects duplicate ids across owners; this compile-time check catches duplicates inside one project.");

    public static readonly DiagnosticDescriptor MissingTransactionAttribute = new(
        "BIMC008",
        "Revit command needs a transaction declaration",
        "Command '{0}' has no [Transaction(...)] attribute. Declare Manual, ReadOnly or the minimum mode the command needs.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Explicit transaction mode documents whether a command may change the model and lets Revit enforce it.");

    public static readonly DiagnosticDescriptor EventLifetime = new(
        "BIMC009",
        "Event subscription has no matching unsubscribe",
        "Subscription to '{0}' in '{1}' has no matching '-=' in this project. Unsubscribe in shutdown/dispose to avoid retaining a module build.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Heuristic: a '-=' elsewhere in the same type suppresses the warning; dynamic subscription ownership still needs review.");

    public static readonly DiagnosticDescriptor ExtraManifest = new(
        "BIMC010",
        "Module project must not contain an extra .addin manifest",
        "Project '{0}' contains {1} .addin manifest(s). Only the host owns a manifest; a module is loaded by the host.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "BimContour keeps a single host add-in manifest. Extra manifests can register a second add-in.");
}
