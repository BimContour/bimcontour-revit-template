using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace BimContour.Revit.Ui.Docs;

/// <summary>
///     Scans a directory of markdown documents and builds the instruction tree. Documents are grouped
///     by their folders (folders first), ordered by an optional leading number in the file name, and the
///     number is stripped from the display name.
/// </summary>
public sealed class DocsCatalog
{
    private static readonly Regex NumericPrefix = new Regex(@"^\s*(\d+)\s*[.\-_]", RegexOptions.Compiled);
    private static readonly Regex DisplayPrefix = new Regex(@"^\s*\d+\s*[.\-_]\s*", RegexOptions.Compiled);
    private static readonly IComparer<string> NameComparer = Comparer<string>.Create(CompareNames);

    /// <summary>
    ///     Builds the tree of markdown documents under the given root directory. Returns an empty tree
    ///     when the directory is missing or unreadable.
    /// </summary>
    public IReadOnlyList<DocsNode> Build(string rootDirectory)
    {
        try
        {
            return BuildLevel(rootDirectory);
        }
        catch (IOException)
        {
            return Array.Empty<DocsNode>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<DocsNode>();
        }
    }

    private static IReadOnlyList<DocsNode> BuildLevel(string directory)
    {
        var nodes = new List<DocsNode>();

        foreach (var subdirectory in Directory.EnumerateDirectories(directory).OrderBy(name => name, NameComparer))
        {
            var children = BuildLevel(subdirectory);
            if (children.Count == 0) continue;

            var folder = new DocsNode(DisplayName(Path.GetFileName(subdirectory)), true, null);
            foreach (var child in children)
                folder.Add(child);

            nodes.Add(folder);
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.md").OrderBy(name => name, NameComparer))
        {
            nodes.Add(new DocsNode(DisplayName(Path.GetFileNameWithoutExtension(file)), false, file));
        }

        return nodes;
    }

    private static string DisplayName(string raw)
    {
        return DisplayPrefix.Replace(raw, string.Empty).TrimStart();
    }

    private static int CompareNames(string x, string y)
    {
        var xNumber = PrefixNumber(x);
        var yNumber = PrefixNumber(y);
        if (xNumber.HasValue || yNumber.HasValue)
        {
            var byNumber = (xNumber ?? int.MaxValue).CompareTo(yNumber ?? int.MaxValue);
            if (byNumber != 0) return byNumber;
        }

        return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
    }

    private static int? PrefixNumber(string name)
    {
        var match = NumericPrefix.Match(name);
        return match.Success && int.TryParse(match.Groups[1].Value, out var number)
            ? number
            : (int?)null;
    }
}
