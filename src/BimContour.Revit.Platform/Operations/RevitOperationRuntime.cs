using System;
using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui;

namespace BimContour.Revit.Operations;

/// <summary>
///     Revit-thread implementation of the portable dispatcher port. It reports the active document,
///     opens one named <see cref="Transaction"/> per model write and builds the typed Revit context.
/// </summary>
public sealed class RevitOperationRuntime : IOperationRuntime, IOperationHistoryRuntime
{
    private readonly UIApplication? _application;
    private readonly Document? _document;
    private readonly Action<OperationAuditRecord>? _audit;
    private readonly OperationHistoryFile? _history;

    public RevitOperationRuntime(
        UIApplication application,
        Action<OperationAuditRecord>? audit = null,
        OperationHistoryFile? history = null)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _audit = audit;
        _history = history ?? OperationHub.History;
    }

    /// <summary>
    ///     Headless document runtime for Revit-hosted tests: the same transactions and read-back
    ///     policy without a live UIApplication.
    /// </summary>
    public RevitOperationRuntime(
        Document document,
        Action<OperationAuditRecord>? audit = null,
        OperationHistoryFile? history = null)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _audit = audit;
        _history = history ?? OperationHub.History;
    }

    public OperationDocumentInfo GetActiveDocument()
    {
        var document = CurrentDocument;
        return new OperationDocumentInfo(DocumentKey(document), document?.IsReadOnly == true);
    }

    public IOperationTransaction BeginTransaction(OperationMetadata metadata, bool preview)
    {
        var document = CurrentDocument
                       ?? throw new OperationException(OperationErrorCodes.NoDocument,
                           "A model write requires an active document.");
        return new RevitOperationTransaction(document, "BimContour: " + metadata.Title);
    }

    public object? CreateNativeContext(OperationCallContext context)
        => new RevitOperationContext(_application, CurrentDocument, context);

    public void WriteAudit(OperationAuditRecord record) => _audit?.Invoke(record);

    public void WriteHistory(OperationHistoryEntry entry) => _history?.TryAppend(entry);

    private Document? CurrentDocument => _application?.ActiveUIDocument?.Document ?? _document;

    /// <summary>The document key used by approval bindings: its path, or its title when unsaved.</summary>
    public static string? DocumentKey(Document? document)
    {
        if (document is null) return null;
        try
        {
            return string.IsNullOrEmpty(document.PathName) ? document.Title : document.PathName;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>Wraps Revit's single transaction owned by the dispatcher.</summary>
internal sealed class RevitOperationTransaction : IOperationTransaction
{
    private readonly Transaction _transaction;
    private bool _disposed;

    public RevitOperationTransaction(Document document, string name)
    {
        _transaction = new Transaction(document, name);
        try
        {
            var options = _transaction.GetFailureHandlingOptions();
            options.SetClearAfterRollback(true);
            _transaction.SetFailureHandlingOptions(options);
            _transaction.Start();
        }
        catch
        {
            _transaction.Dispose();
            _disposed = true;
            throw;
        }
    }

    public bool IsActive => !_disposed && _transaction.HasStarted() && !_transaction.HasEnded();
    public string? FailureDetail { get; private set; }

    public bool Commit()
    {
        if (!IsActive)
        {
            FailureDetail = "NotStarted";
            return false;
        }
        var status = _transaction.Commit();
        FailureDetail = status.ToString();
        return status == TransactionStatus.Committed;
    }

    public void Rollback()
    {
        if (IsActive) _transaction.RollBack();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _transaction.Dispose();
    }
}

/// <summary>Process-wide registry shared by every module build, the ribbon adapter and the MCP bridge.</summary>
public static class OperationHub
{
    /// <summary>The single registry of this Revit process.</summary>
    public static OperationRegistry Registry { get; } = new();

    /// <summary>Local redacted history shared by ribbon and MCP runs (30-day retention).</summary>
    public static OperationHistoryFile History { get; } =
        new(Path.Combine(BimContourPaths.Host, "operations"));
}
