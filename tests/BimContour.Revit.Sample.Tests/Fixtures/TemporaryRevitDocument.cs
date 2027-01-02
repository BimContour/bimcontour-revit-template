using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Sample.Tests.Fixtures;

/// <summary>
///     Owns one throwaway document for a Revit-hosted test. Disposal closes it without saving even
///     when the test failed; transactions started by <see cref="Run"/> roll back on exceptions.
/// </summary>
public sealed class TemporaryRevitDocument : IDisposable
{
    private bool _disposed;

    public TemporaryRevitDocument(Application application, UnitSystem units = UnitSystem.Metric)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));
        Document = application.NewProjectDocument(units);
    }

    public Document Document { get; }
    public string Title => Document.Title;

    /// <summary>Runs a change in one transaction and rolls it back when the action or commit fails.</summary>
    public void Run(string name, Action<Document> action)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));
        using var transaction = new Transaction(Document, name);
        transaction.Start();
        try
        {
            action(Document);
            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
                throw new InvalidOperationException("The fixture transaction was not committed: " + status + ".");
        }
        catch
        {
            try
            {
                if (transaction.HasStarted() && !transaction.HasEnded()) transaction.RollBack();
            }
            catch
            {
                // Preserve the original test failure; disposal still closes the document without saving.
            }
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (Document.IsValidObject) Document.Close(false);
        }
        catch
        {
            // Cleanup must never hide the test result or leave a failing teardown exception.
        }
    }
}
