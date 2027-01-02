using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length < 2) return Usage();
var mode = args[0];
if (mode is not ("--write" or "--check")) return Usage();
var baseline = Path.GetFullPath(args[1]);
var roots = args.Skip(2).Select(Path.GetFullPath).Where(Directory.Exists).ToList();
if (roots.Count == 0) { Console.Error.WriteLine("No source directories found."); return 2; }

var entries = new SortedSet<string>(StringComparer.Ordinal);
foreach (var file in roots.SelectMany(root => Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
             .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                            && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
{
    var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();
    foreach (var type in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
    {
        if (!IsPublic(type.Modifiers) || IsTestName(type.Identifier.ValueText)) continue;
        var ns = NamespaceOf(type);
        var name = string.IsNullOrEmpty(ns) ? TypeName(type) : ns + "." + TypeName(type);
        var kind = type switch { InterfaceDeclarationSyntax => "interface", StructDeclarationSyntax => "struct", EnumDeclarationSyntax => "enum", RecordDeclarationSyntax => "record", _ => "class" };
        var bases = (type.BaseList is null ? "" : " : " + Normalize(type.BaseList.Types.ToString()));
        entries.Add($"type {kind} {name}{TypeParameters(type)}{bases}{Obsolete(type)}");
        if (type is EnumDeclarationSyntax enumDeclaration)
        {
            foreach (var member in enumDeclaration.Members) entries.Add($"enum-member {name}.{member.Identifier.ValueText}");
            continue;
        }
        foreach (var member in ((TypeDeclarationSyntax)type).Members)
        {
            if (member is BaseTypeDeclarationSyntax nested && IsPublic(nested.Modifiers))
            {
                // Nested public types are also visited by DescendantNodes; record their membership here.
                entries.Add($"nested {name} -> {TypeName(nested)}");
                continue;
            }
            if (!IsMemberPublic(member, type)) continue;
            entries.Add(MemberSignature(name, member));
        }
    }
}

if (mode == "--write")
{
    Directory.CreateDirectory(Path.GetDirectoryName(baseline)!);
    File.WriteAllLines(baseline, entries);
    Console.WriteLine($"Wrote {entries.Count} public API entries to {baseline}.");
    return 0;
}
if (!File.Exists(baseline)) { Console.Error.WriteLine($"Missing API baseline {baseline}. Run check script with -Update to review and accept additions."); return 2; }
var previous = new HashSet<string>(File.ReadAllLines(baseline).Where(line => line.Trim().Length > 0), StringComparer.Ordinal);
var removed = previous.Where(entry => !entries.Contains(entry)).OrderBy(entry => entry, StringComparer.Ordinal).ToList();
var added = entries.Where(entry => !previous.Contains(entry)).OrderBy(entry => entry, StringComparer.Ordinal).ToList();
Console.WriteLine($"Public API: {previous.Count} baseline, {entries.Count} current, {removed.Count} removed/changed, {added.Count} added.");
foreach (var entry in added.Take(80)) Console.WriteLine("+ " + entry);
foreach (var entry in removed) Console.WriteLine("- BREAKING " + entry);
return removed.Count == 0 ? 0 : 1;

static int Usage() { Console.Error.WriteLine("Usage: ApiCompat --write|--check <baseline.txt> <source-dir>..."); return 2; }
static bool IsPublic(SyntaxTokenList modifiers) => modifiers.Any(token => token.Text is "public" or "protected");
static bool IsTestName(string name) => name.EndsWith("Tests", StringComparison.Ordinal);
static bool IsMemberPublic(MemberDeclarationSyntax member, BaseTypeDeclarationSyntax owner)
{
    if (member is ConstructorDeclarationSyntax constructor) return IsPublic(constructor.Modifiers);
    if (owner is InterfaceDeclarationSyntax) return true;
    return member.Modifiers.Any(token => token.Text is "public" or "protected");
}
static string TypeName(BaseTypeDeclarationSyntax type) => type.Identifier.ValueText + (type is TypeDeclarationSyntax declaration && declaration.TypeParameterList is not null ? declaration.TypeParameterList.ToString() : "");
static string TypeParameters(BaseTypeDeclarationSyntax type) => type is TypeDeclarationSyntax { ConstraintClauses.Count: > 0 } declaration ? " where " + string.Join(" ", declaration.ConstraintClauses.Select(item => Normalize(item.ToString()))) : "";
static string MethodTypeParameters(MethodDeclarationSyntax method) => (method.TypeParameterList?.ToString() ?? "") + (method.ConstraintClauses.Count > 0 ? " where " + string.Join(" ", method.ConstraintClauses.Select(item => Normalize(item.ToString()))) : "");
static string NamespaceOf(SyntaxNode node)
{
    var names = node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(item => item.Name.ToString());
    return string.Join(".", names);
}
static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim();
static string Obsolete(SyntaxNode node) => node is MemberDeclarationSyntax declaration && declaration.AttributeLists.SelectMany(list => list.Attributes).Any(attr => attr.Name.ToString().EndsWith("Obsolete", StringComparison.Ordinal) || attr.Name.ToString().EndsWith("ObsoleteAttribute", StringComparison.Ordinal)) ? " [Obsolete]" : "";
static string MemberSignature(string owner, MemberDeclarationSyntax member)
{
    var obsolete = Obsolete(member);
    return member switch
    {
        MethodDeclarationSyntax method => $"method {Normalize(method.ReturnType.ToString())} {owner}.{method.Identifier.ValueText}{MethodTypeParameters(method)}{Normalize(method.ParameterList.ToString())}{obsolete}",
        PropertyDeclarationSyntax property => $"property {Normalize(property.Type.ToString())} {owner}.{property.Identifier.ValueText} {(property.AccessorList?.Accessors.Any(a => a.Keyword.Text == "get") == true ? "get" : "")}{(property.AccessorList?.Accessors.Any(a => a.Keyword.Text == "set") == true ? "set" : "")}{obsolete}",
        FieldDeclarationSyntax field when field.Modifiers.Any(token => token.Text == "const") => $"const {Normalize(field.Declaration.Type.ToString())} {owner}.{field.Declaration.Variables.First().Identifier.ValueText}{obsolete}",
        EventFieldDeclarationSyntax evt => $"event {Normalize(evt.Declaration.Type.ToString())} {owner}.{evt.Declaration.Variables.First().Identifier.ValueText}{obsolete}",
        ConstructorDeclarationSyntax ctor => $"ctor {owner}{Normalize(ctor.ParameterList.ToString())}{obsolete}",
        IndexerDeclarationSyntax indexer => $"indexer {Normalize(indexer.Type.ToString())} {owner}{Normalize(indexer.ParameterList.ToString())}{obsolete}",
        _ => $"{member.Kind()} {owner} {Normalize(member.ToString())} {obsolete}"
    };
}
