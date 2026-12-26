//-:cnd:noEmit
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Collects the failures Revit raises while a transaction (or file open) commits, so the caller
///     can map them onto its result rows afterwards. Duplicate parameter value warnings are deleted
///     on the spot — a routine side effect of batch parameter writes; every other failure is left
///     for Revit's standard processing and only recorded.
/// </summary>
/// <remarks>
///     This is a deliberate departure from the revit-failure-handling skill, which prescribes
///     <c>RevitApiContext.BeginFailureSuppressionScope</c>: suppression resolves failures without
///     reporting them, while the plugins need the <c>GetFailingElementIds</c> mapping to turn
///     commit-time failures into failed result rows (ModPlus mechanics). The collector subscribes to
///     the application-level <see cref="Application.FailuresProcessing" /> event, which Revit raises
///     during its standard failure-processing cycle — transactions must therefore NOT set
///     <c>FailureHandlingOptions</c>, or the same failures would be handled twice. The class lives
///     in the shared UI assembly (precedent <see cref="RevitTaskExecutor" />) and uses raw Revit API
///     like <c>BimContourPanel</c>, because BimContour.Revit.Ui stays free of Nice3point.Extensions (sealing
///     policy). Revit event args are valid only inside the callback: every value is read
///     synchronously into plain fields (pattern <c>DocumentEventHook</c>), and the handler is
///     guarded so nothing propagates into Revit's event dispatch. Per-operation
///     <c>new</c> + <c>using</c>; the class is not registered in DI.
/// </remarks>
public sealed class FailureCollector : IDisposable
{
    /// <summary>How many failure entries are kept; everything beyond is counted only.</summary>
    public const int MaxCollected = 200;

    private readonly Application _application;
    private readonly List<CollectedFailure> _failures = new();
    private bool _disposed;

    public FailureCollector(Application application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _application.FailuresProcessing += OnFailuresProcessing;
    }

    /// <summary>The collected failures, capped at <see cref="MaxCollected" />.</summary>
    public IReadOnlyList<CollectedFailure> Failures => _failures;

    /// <summary>Every failure message seen, including those past the cap.</summary>
    public int MessageCount { get; private set; }

    /// <summary>Unsubscribes from <see cref="Application.FailuresProcessing" />.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _application.FailuresProcessing -= OnFailuresProcessing;
    }

    /// <summary>
    ///     Formats the collected failures as user-facing lines («Предупреждение Revit: …» /
    ///     «Ошибка Revit: …»), deduplicated by text. Element ids are deliberately not resolved to
    ///     element names: the description text already identifies the problem.
    /// </summary>
    public static IReadOnlyList<string> Describe(IReadOnlyList<CollectedFailure> failures) =>
        failures
            .Select(failure => Prefix(failure.Severity) + failure.DescriptionText)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    ///     Appends a failure description to an existing result reason, keeping the original first.
    /// </summary>
    public static string AppendReason(string? existing, string text) =>
        string.IsNullOrWhiteSpace(existing) ? text : existing + "; " + text;

    private static string Prefix(FailureSeverity severity) =>
        severity == FailureSeverity.Warning ? "Предупреждение Revit: " : "Ошибка Revit: ";

    private void OnFailuresProcessing(object? sender, FailuresProcessingEventArgs args)
    {
        try
        {
            var accessor = args.GetFailuresAccessor();
            foreach (var message in accessor.GetFailureMessages())
            {
                MessageCount++;
                var severity = message.GetSeverity();

                // A duplicate parameter value is the routine outcome of batch writes into a
                // uniqueness-constrained parameter; the warning is resolved so it never reaches
                // the user's warning list, and it is not reported as a failure.
                if (severity == FailureSeverity.Warning && IsDuplicateValue(message))
                {
                    accessor.DeleteWarning(message);
                    continue;
                }

                if (_failures.Count >= MaxCollected) continue;

                var description = message.GetDescriptionText();
                foreach (var id in message.GetFailingElementIds())
                {
                    var elementId = ElementIdValue(id);
                    if (elementId < 0) continue; // InvalidElementId (-1): no element to map onto
                    if (_failures.Count >= MaxCollected) break;
                    _failures.Add(new CollectedFailure(elementId, description, severity));
                }
            }
        }
        catch
        {
            // The collector must never propagate into Revit's event dispatch; a failed read only
            // drops the record (pattern DocumentEventHook).
        }
    }

    private static bool IsDuplicateValue(FailureMessageAccessor message) =>
        message.GetFailureDefinitionId() == BuiltInFailures.GeneralFailures.DuplicateValue;

    private static long ElementIdValue(ElementId id)
    {
#if REVIT2024_OR_GREATER
        return id.Value;
#else
        return id.IntegerValue;
#endif
    }
}

/// <summary>
///     One failure collected from Revit's <see cref="Application.FailuresProcessing" /> event: a
///     plain snapshot of the values read synchronously inside the callback.
/// </summary>
public sealed class CollectedFailure
{
    public CollectedFailure(long elementId, string descriptionText, FailureSeverity severity)
    {
        ElementId = elementId;
        DescriptionText = descriptionText ?? string.Empty;
        Severity = severity;
    }

    /// <summary>The Revit id of one failing element; never <see cref="ElementId.InvalidElementId" />.</summary>
    public long ElementId { get; }

    public string DescriptionText { get; }

    public FailureSeverity Severity { get; }
}
