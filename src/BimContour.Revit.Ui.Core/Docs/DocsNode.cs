using System.Collections.Generic;

namespace BimContour.Revit.Ui.Docs;

/// <summary>
///     A node of the instruction tree: either a folder grouping documents, or a markdown document.
/// </summary>
public sealed class DocsNode
{
    private readonly List<DocsNode> _children = new List<DocsNode>();

    /// <summary>
    ///     Creates a node.
    /// </summary>
    /// <param name="name">The display name shown in the tree.</param>
    /// <param name="isFolder">Whether the node is a folder rather than a document.</param>
    /// <param name="filePath">The absolute path of the markdown file, or <see langword="null" /> for folders.</param>
    public DocsNode(string name, bool isFolder, string? filePath)
    {
        Name = name;
        IsFolder = isFolder;
        FilePath = filePath;
    }

    /// <summary>
    ///     Gets the display name shown in the tree.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Gets whether the node is a folder.
    /// </summary>
    public bool IsFolder { get; }

    /// <summary>
    ///     Gets the absolute path of the markdown file, or <see langword="null" /> for folders.
    /// </summary>
    public string? FilePath { get; }

    /// <summary>
    ///     Gets the child nodes.
    /// </summary>
    public IReadOnlyList<DocsNode> Children => _children;

    internal void Add(DocsNode child) => _children.Add(child);
}
