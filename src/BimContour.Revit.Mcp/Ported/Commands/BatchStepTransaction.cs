using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
///     Isolates one write step of a continue-on-error batch inside the outer transaction. Disposing
///     without <see cref="Commit" /> rolls the step back, so a parameter changed before an exception
///     cannot leak into the final commit.
/// </summary>
public sealed class BatchStepTransaction : IDisposable
{
    private SubTransaction? _transaction;

    public BatchStepTransaction(Document document, bool enabled)
    {
        if (!enabled) return;
        _transaction = new SubTransaction(document ?? throw new ArgumentNullException(nameof(document)));
        _transaction.Start();
    }

    /// <summary>Makes the step's changes part of the enclosing transaction.</summary>
    public void Commit()
    {
        if (_transaction is null) return;
        if (_transaction.Commit() != TransactionStatus.Committed)
            throw new InvalidOperationException("The batch step did not commit.");
    }

    public void Dispose()
    {
        _transaction?.Dispose();
        _transaction = null;
    }
}
