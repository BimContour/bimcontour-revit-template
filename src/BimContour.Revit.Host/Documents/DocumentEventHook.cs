using System;
using System.Windows.Threading;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Hooks the Revit document lifecycle events (created/opened/closed) for the tab colorizer.
///     Handlers marshal to the UI dispatcher — Revit document events can arrive outside the WPF
///     dispatcher — and register the document pointer in the palette so its slot matches the true
///     open order. Revit event args are valid only inside the callback: the Document is read
///     synchronously and the dispatched lambda receives the value, never the args.
/// </summary>
internal sealed class DocumentEventHook
{
    private readonly ControlledApplication _application;
    private readonly Dispatcher _dispatcher;
    private readonly Action _refreshRequested;

    public DocumentEventHook(ControlledApplication application, Dispatcher dispatcher, Action refreshRequested)
    {
        _application = application;
        _dispatcher = dispatcher;
        _refreshRequested = refreshRequested;
    }

    public void Hook()
    {
        try
        {
            _application.DocumentOpened += OnDocumentOpened;
            _application.DocumentCreated += OnDocumentCreated;
            _application.DocumentClosed += OnDocumentClosed;
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"subscribe: {exception.Message}");
        }
    }

    public void Unhook()
    {
        try
        {
            _application.DocumentOpened -= OnDocumentOpened;
            _application.DocumentCreated -= OnDocumentCreated;
            _application.DocumentClosed -= OnDocumentClosed;
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"unsubscribe: {exception.Message}");
        }
    }

    private void OnDocumentOpened(object? sender, DocumentOpenedEventArgs args)
    {
        // Revit event args are only valid while the callback runs: the Document must be read
        // here, synchronously. A deferred read of args.Document inside the dispatched lambda
        // hits an invalid proxy and throws InvalidObjectException on the dispatcher — which
        // takes down Revit with the "unrecoverable error" dialog. The handler itself is
        // guarded as well: nothing from this hook may propagate into Revit's event dispatch.
        try
        {
            var document = args.Document;
            RunOnUiThread(() => RegisterOpenedDocument(document));
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"opened: {exception.Message}");
        }
    }

    private void OnDocumentCreated(object? sender, DocumentCreatedEventArgs args)
    {
        try
        {
            var document = args.Document;
            RunOnUiThread(() => RegisterOpenedDocument(document));
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"created: {exception.Message}");
        }
    }

    private void OnDocumentClosed(object? sender, DocumentClosedEventArgs args)
        // DocumentClosedEventArgs carries only a DocumentId, not the Document — the closed
        // document's pointer is pruned by TabPalette.KeepOnly once its tabs leave the visual
        // tree. Just request the refresh pass.
        => RunOnUiThread(_refreshRequested);

    private void RegisterOpenedDocument(Document document)
    {
        try
        {
            var pointer = TabDocumentMapper.GetDocumentPointer(document);
            if (pointer is not null) TabPalette.EnsureDocument(pointer.Value);
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"opened: {exception.Message}");
        }

        _refreshRequested();
    }

    private void RunOnUiThread(Action action)
    {
        try
        {
            if (_dispatcher.HasShutdownStarted) return;
            // The dispatched callback is guarded too: BeginInvoke only queues, so an exception
            // thrown later by the callback would land unhandled on the dispatcher (Revit's
            // crash protection) instead of inside this try.
            _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    TabColorizer.Log($"dispatch: {exception.Message}");
                }
            });
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"dispatch: {exception.Message}");
        }
    }
}
