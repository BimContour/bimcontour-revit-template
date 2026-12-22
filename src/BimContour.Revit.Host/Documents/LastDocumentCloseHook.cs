using System;
using System.Windows.Threading;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB.Events;
using BimContour.Revit.Ui.Windows;
using Nice3point.Revit.Toolkit;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Hides every modeless plugin window when the last document closes — the ModPlus mechanic:
///     document-bound windows must not outlive the document they were opened for. The windows are
///     hidden, not closed: plugin windows are session-long singletons, and a real close would
///     break the next command run (see <see cref="ModelessWindowRegistry"/>). Revit document
///     events can arrive outside the WPF dispatcher (see <see cref="DocumentEventHook"/>), so the
///     hide is marshalled to the UI thread; the empty-check reads application state synchronously
///     inside the callback and only the result crosses to the dispatcher.
/// </summary>
internal sealed class LastDocumentCloseHook
{
    private readonly ControlledApplication _application;
    private readonly Dispatcher _dispatcher;

    public LastDocumentCloseHook(ControlledApplication application, Dispatcher dispatcher)
    {
        _application = application;
        _dispatcher = dispatcher;
    }

    public void Hook()
    {
        try
        {
            _application.DocumentClosed += OnDocumentClosed;
        }
        catch (Exception exception)
        {
            HostLog.Write($"BimContour.Revit.Host: last-document hook subscribe: {exception.Message}");
        }
    }

    public void Unhook()
    {
        try
        {
            _application.DocumentClosed -= OnDocumentClosed;
        }
        catch (Exception exception)
        {
            HostLog.Write($"BimContour.Revit.Host: last-document hook unsubscribe: {exception.Message}");
        }
    }

    private void OnDocumentClosed(object? sender, DocumentClosedEventArgs args)
    {
        // If Documents.IsEmpty proves to report false here in manual testing (the closed document
        // still present in the set when DocumentClosed fires), fall back to DocumentClosing
        // instead: hide the windows when application.Documents.Size == 1 — the document being
        // closed is the last one.
        try
        {
            // The open-documents set lives on ApplicationServices.Application, not on
            // ControlledApplication (the compile-time reference assemblies model the two as
            // unrelated types); RevitApiContext.Application provides the live instance. The
            // callback runs inside the Revit API context, which that access requires.
            var lastDocumentClosed = RevitApiContext.Application.Documents.IsEmpty;
            if (!lastDocumentClosed) return;
            RunOnUiThread(ModelessWindowRegistry.HideAll);
        }
        catch (Exception exception)
        {
            HostLog.Write($"BimContour.Revit.Host: last-document close: {exception.Message}");
        }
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
                    HostLog.Write($"BimContour.Revit.Host: last-document close dispatch: {exception.Message}");
                }
            });
        }
        catch (Exception exception)
        {
            HostLog.Write($"BimContour.Revit.Host: last-document close dispatch: {exception.Message}");
        }
    }
}
