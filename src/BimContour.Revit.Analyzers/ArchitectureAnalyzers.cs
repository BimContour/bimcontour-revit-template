using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace BimContour.Revit.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CoreBoundaryAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(AnalyzerDiagnostics.CoreBoundary);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.AssemblyName is null
                || !start.Compilation.AssemblyName.EndsWith(".Core", StringComparison.OrdinalIgnoreCase)) return;
            start.RegisterSyntaxNodeAction(syntaxContext =>
            {
                var usingDirective = (UsingDirectiveSyntax)syntaxContext.Node;
                var name = usingDirective.Name?.ToString() ?? string.Empty;
                if (!name.StartsWith("Autodesk.Revit", StringComparison.Ordinal)) return;
                syntaxContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.CoreBoundary,
                    usingDirective.Name!.GetLocation(), start.Compilation.AssemblyName, name));
            }, SyntaxKind.UsingDirective);
            start.RegisterSyntaxNodeAction(syntaxContext =>
            {
                var qualified = (QualifiedNameSyntax)syntaxContext.Node;
                if (!string.Equals(qualified.Left.ToString(), "Autodesk.Revit", StringComparison.Ordinal)) return;
                syntaxContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.CoreBoundary,
                    qualified.GetLocation(), start.Compilation.AssemblyName, qualified.ToString()));
            }, SyntaxKind.QualifiedName);
        });
    }
}

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CommandDeclarationAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(AnalyzerDiagnostics.HotCommand, AnalyzerDiagnostics.MissingTransactionAttribute);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(symbolContext =>
        {
            if (symbolContext.Symbol is not INamedTypeSymbol type
                || type.TypeKind != TypeKind.Class || type.IsAbstract) return;
            if (type.Locations.Length == 0 || !type.Locations[0].IsInSource) return;

            var bases = new List<INamedTypeSymbol>();
            for (var current = type.BaseType; current is not null; current = current.BaseType) bases.Add(current);
            var directExternal = bases.Any(baseType =>
                baseType.Name == "ExternalCommand"
                && baseType.ContainingNamespace.ToDisplayString() == "Nice3point.Revit.Toolkit.External");
            var implementsExternal = type.AllInterfaces.Any(item =>
                item.Name == "IExternalCommand"
                && item.ContainingNamespace.ToDisplayString() == "Autodesk.Revit.UI");
            var usesHotRoute = bases.Any(baseType =>
                baseType.Name is "HotCommand" or "OperationRibbonCommand"
                && baseType.ContainingNamespace.ToDisplayString().StartsWith("BimContour.Revit", StringComparison.Ordinal));

            if (directExternal && !usesHotRoute)
                symbolContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.HotCommand, type.Locations[0], type.Name));

            if (directExternal || implementsExternal || bases.Any(baseType => baseType.Name == "HotCommand"))
            {
                var hasTransaction = type.GetAttributes().Any(attribute =>
                    attribute.AttributeClass?.Name == "TransactionAttribute"
                    && attribute.AttributeClass.ContainingNamespace.ToDisplayString() == "Autodesk.Revit.Attributes");
                if (!hasTransaction)
                    symbolContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.MissingTransactionAttribute, type.Locations[0], type.Name));
            }
        }, SymbolKind.NamedType);
    }
}

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ElementIdCompatibilityAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(AnalyzerDiagnostics.ElementIdCompatibility);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(syntaxContext =>
        {
            var access = (MemberAccessExpressionSyntax)syntaxContext.Node;
            var member = access.Name.Identifier.ValueText;
            if (member is not ("IntegerValue" or "Value")) return;
            var semantic = syntaxContext.SemanticModel;
            var receiverType = semantic.GetTypeInfo(access.Expression).Type;
            if (receiverType?.Name != "ElementId"
                || receiverType.ContainingNamespace.ToDisplayString() != "Autodesk.Revit.DB") return;
            var containing = semantic.GetEnclosingSymbol(access.SpanStart)?.ContainingType;
            if (containing is not null && (containing.Name.EndsWith("IdCompat", StringComparison.Ordinal)
                                           || containing.Name.EndsWith("ElementIdExtensions", StringComparison.Ordinal))) return;
            syntaxContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.ElementIdCompatibility,
                access.Name.GetLocation(), containing?.Name ?? "<unknown>", member));
        }, SyntaxKind.SimpleMemberAccessExpression);
    }
}

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ThreadingAndRetentionAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(
        AnalyzerDiagnostics.UnsafeThreadAccess, AnalyzerDiagnostics.RetainedDocument, AnalyzerDiagnostics.EventLifetime);

    private static readonly HashSet<string> ObservedEvents = new(StringComparer.Ordinal)
    {
        "Idling", "DocumentOpened", "DocumentChanged", "DocumentClosing", "ViewActivated", "DialogBoxShowing", "Closing", "Closed"
    };

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var unsubscriptions = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
            var subscriptions = new ConcurrentBag<(Location Location, string Event, string Type)>();

            start.RegisterSyntaxNodeAction(syntaxContext =>
            {
                var startsWork = false;
                if (syntaxContext.Node is InvocationExpressionSyntax invocation)
                {
                    var text = invocation.Expression.ToString();
                    startsWork = text.EndsWith("Task.Run", StringComparison.Ordinal)
                                 || text.EndsWith("Task.Factory.StartNew", StringComparison.Ordinal)
                                 || text.EndsWith("new Thread", StringComparison.Ordinal);
                }
                else if (syntaxContext.Node is ObjectCreationExpressionSyntax creation)
                {
                    startsWork = creation.Type.ToString().EndsWith("Thread", StringComparison.Ordinal);
                }

                if (!startsWork) return;
                var containing = syntaxContext.SemanticModel.GetEnclosingSymbol(syntaxContext.Node.SpanStart)?.ContainingType;
                syntaxContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.UnsafeThreadAccess,
                    syntaxContext.Node.GetLocation(), containing?.Name ?? "<unknown>"));
            }, SyntaxKind.InvocationExpression, SyntaxKind.ObjectCreationExpression);

            start.RegisterSymbolAction(symbolContext =>
            {
                if (symbolContext.Symbol is not INamedTypeSymbol type) return;
                foreach (var member in type.GetMembers())
                {
                    ITypeSymbol? memberType = member switch
                    {
                        IFieldSymbol field => field.Type,
                        IPropertySymbol property => property.Type,
                        _ => null
                    };
                    if (memberType?.Name != "Document"
                        || memberType.ContainingNamespace.ToDisplayString() != "Autodesk.Revit.DB") continue;
                    if (member.IsStatic) continue;
                    if (type.Locations.Length == 0 || !type.Locations[0].IsInSource) continue;
                    symbolContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.RetainedDocument,
                        member.Locations[0], type.Name, member.Kind.ToString().ToLowerInvariant()));
                }
            }, SymbolKind.NamedType);

            start.RegisterSyntaxNodeAction(syntaxContext =>
            {
                var assignment = (AssignmentExpressionSyntax)syntaxContext.Node;
                if (assignment.Left is not MemberAccessExpressionSyntax left) return;
                var eventName = left.Name.Identifier.ValueText;
                if (!ObservedEvents.Contains(eventName)) return;
                var type = syntaxContext.SemanticModel.GetEnclosingSymbol(assignment.SpanStart)?.ContainingType?.Name ?? "<unknown>";
                var key = type + "|" + eventName;
                if (assignment.IsKind(SyntaxKind.AddAssignmentExpression))
                    subscriptions.Add((left.Name.GetLocation(), eventName, type));
                else if (assignment.IsKind(SyntaxKind.SubtractAssignmentExpression))
                    unsubscriptions[key] = 0;
            }, SyntaxKind.AddAssignmentExpression, SyntaxKind.SubtractAssignmentExpression);

            start.RegisterCompilationEndAction(endContext =>
            {
                var reported = new HashSet<string>(StringComparer.Ordinal);
                foreach (var subscription in subscriptions)
                {
                    var key = subscription.Type + "|" + subscription.Event;
                    if (unsubscriptions.ContainsKey(key) || !reported.Add(key)) continue;
                    endContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.EventLifetime,
                        subscription.Location, subscription.Event, subscription.Type));
                }
            });
        });
    }
}

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class WpfResourcePathAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(AnalyzerDiagnostics.AbsolutePackUri);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(syntaxContext =>
        {
            var literal = (LiteralExpressionSyntax)syntaxContext.Node;
            if (literal.Token.Value is not string text) return;
            if (!text.StartsWith("/", StringComparison.Ordinal) || text.IndexOf(";component/", StringComparison.OrdinalIgnoreCase) < 0) return;
            syntaxContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.AbsolutePackUri, literal.GetLocation(), text));
        }, SyntaxKind.StringLiteralExpression);
    }
}

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DuplicateOperationIdAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(AnalyzerDiagnostics.DuplicateOperationId);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var ids = new ConcurrentBag<(Location Location, string Id)>();
            start.RegisterSyntaxNodeAction(syntaxContext =>
            {
                var invocation = (InvocationExpressionSyntax)syntaxContext.Node;
                if (invocation.Expression is not MemberAccessExpressionSyntax access
                    || access.Name.Identifier.ValueText != "Parse"
                    || !access.Expression.ToString().EndsWith("OperationId", StringComparison.Ordinal)) return;
                if (invocation.ArgumentList.Arguments.Count == 0) return;
                if (invocation.ArgumentList.Arguments[0].Expression is not LiteralExpressionSyntax literal
                    || literal.Token.Value is not string id) return;
                ids.Add((invocation.GetLocation(), id));
            }, SyntaxKind.InvocationExpression);
            start.RegisterCompilationEndAction(endContext =>
            {
                foreach (var group in ids.GroupBy(item => item.Id, StringComparer.Ordinal).Where(group => group.Count() > 1))
                {
                    foreach (var duplicate in group.Skip(1))
                        endContext.ReportDiagnostic(Diagnostic.Create(AnalyzerDiagnostics.DuplicateOperationId, duplicate.Location, duplicate.Id));
                }
            });
        });
    }
}
