using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace BimContour.Revit.Host.Diagnostics;

/// <summary>
///     Logs every first-chance managed exception of the Revit process — once per distinct
///     (type + stack trace), capped at <see cref="MaxDistinct"/> entries — to
///     <c>C:\Users\Public\Documents\BimContour\Host\logs\BimContour.Exceptions.log</c>. Revit's own journal records a
///     managed exception only as a bare <c>0xe0434352</c> code without a stack, so when Revit
///     dies with the "unrecoverable error" dialog this file is the only place that says what
///     actually threw. The handler is a pure best-effort observer: it must never throw and
///     never runs user code, so the process behavior is unchanged by its presence.
/// </summary>
internal static class ExceptionLog
{
    private const string LogFileName = "BimContour.Exceptions.log";
    private const int MaxDistinct = 512;

    private static readonly HashSet<string> Seen = new();

    /// <summary>Subscribes to the AppDomain first-chance exception event. Idempotent via the event itself.</summary>
    public static void Start()
    {
        try
        {
            AppDomain.CurrentDomain.FirstChanceException -= OnFirstChanceException;
            AppDomain.CurrentDomain.FirstChanceException += OnFirstChanceException;
        }
        catch (Exception exception)
        {
            HostLog.AppendLine(LogFileName, $"subscribe failed: {exception.Message}");
        }
    }

    public static void Stop()
    {
        try
        {
            AppDomain.CurrentDomain.FirstChanceException -= OnFirstChanceException;
        }
        catch
        {
            // Best effort — shutdown diagnostics must never take down the host.
        }
    }

    private static void OnFirstChanceException(object? sender, FirstChanceExceptionEventArgs args)
    {
        try
        {
            var exception = args.Exception;
            var key = exception.GetType().FullName + "|" + exception.StackTrace;
            if (!Seen.Add(key) || Seen.Count > MaxDistinct) return;

            HostLog.AppendLine(LogFileName, exception.ToString());
        }
        catch
        {
            // The diagnostics logger must never throw.
        }
    }
}
