using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.UI;

namespace BimContour.Revit.Ui.Progress;

/// <summary>Delayed, non-cancellable progress for synchronous plugin work without a known total.</summary>
public static class BusyProgress
{
    internal static readonly DelayedProgressGate Gate = new(400);

    /// <summary>Begin in Revit API context. Dispose when the command finishes, including on failure.</summary>
    public static IDisposable Begin(UIApplication? application)
    {
        var owner = IntPtr.Zero;
        var russian = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
        if (application is not null)
        {
            try
            {
                owner = application.MainWindowHandle;
                russian = application.Application.Language == LanguageType.Russian;
            }
            catch (Exception exception) { System.Diagnostics.Trace.WriteLine(exception); }
        }
        return Begin(owner, "BimContour", russian);
    }

    internal static IDisposable Begin(IntPtr owner, string title, bool russian)
    {
        // The timer receives only immutable data. Never read WPF resources or the Revit API there.
        return Gate.Begin(() =>
        {
            // A disabled owner means Revit is waiting for a modal dialog. Do not cover that dialog
            // with a fallback progress window when the user is reading or entering input.
            if (owner != IntPtr.Zero && !IsWindowEnabled(owner)) return EmptyDisposable.Instance;
            var session = new ProgressSession(title, owner, string.Empty, null, null);
            session.SetReport(russian ? "Выполняется операция…" : "Working…", 0, 0);
            session.Start();
            return session;
        });
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr window);

    private sealed class EmptyDisposable : IDisposable
    {
        internal static readonly EmptyDisposable Instance = new();
        public void Dispose() { }
    }
}
