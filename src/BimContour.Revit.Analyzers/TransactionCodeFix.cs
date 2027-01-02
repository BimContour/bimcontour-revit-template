using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace BimContour.Revit.Analyzers;

/// <summary>Safe fix for BIMC008: add an explicit manual transaction declaration to a command.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(TransactionCodeFix))]
[Shared]
public sealed class TransactionCodeFix : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("BIMC008");

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null) return;
        var diagnostic = context.Diagnostics[0];
        var node = root.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<TypeDeclarationSyntax>();
        if (node is null) return;
        context.RegisterCodeFix(
            CodeAction.Create(
                "Add [Transaction(TransactionMode.Manual)]",
                cancellationToken => AddAttributeAsync(context.Document, node, cancellationToken),
                nameof(TransactionCodeFix)),
            diagnostic);
    }

    private static async Task<Document> AddAttributeAsync(Document document, TypeDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var attribute = SyntaxFactory.Attribute(
            SyntaxFactory.ParseName("Transaction"),
            SyntaxFactory.AttributeArgumentList(SyntaxFactory.SingletonSeparatedList(
                SyntaxFactory.AttributeArgument(SyntaxFactory.ParseExpression("TransactionMode.Manual")))));
        var attributeList = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(attribute))
            .WithAdditionalAnnotations(Formatter.Annotation);
        var updatedDeclaration = node.AddAttributeLists(attributeList);

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null) return document;
        root = root.ReplaceNode(node, updatedDeclaration);
        var compilationUnit = (CompilationUnitSyntax)root;
        if (!compilationUnit.Usings.Any(item => item.Name?.ToString() == "Autodesk.Revit.Attributes"))
            compilationUnit = compilationUnit.AddUsings(SyntaxFactory.UsingDirective(SyntaxFactory.ParseName("Autodesk.Revit.Attributes")));
        return document.WithSyntaxRoot(compilationUnit);
    }
}
