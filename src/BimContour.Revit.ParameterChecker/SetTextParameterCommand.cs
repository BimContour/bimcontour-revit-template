using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.ParameterChecker.Core;
using BimContour.Revit.ParameterChecker.Views;
using BimContour.Revit.Ui.Operations;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ParameterChecker;

/// <summary>
///     Ribbon entry point of the reference operation. It collects typed input, runs a rollback
///     preview with progress, opens the modeless review, and commits only after explicit approval.
///     Locate, recompute and commit run through <see cref="RevitTaskExecutor"/> so every Revit API
///     call after the ribbon click has a valid Revit-thread context.
/// </summary>
[UsedImplicitly]
[Transaction(TransactionMode.Manual)]
public sealed class SetTextParameterCommand : OperationRibbonCommand<SetTextParameterInput, SetTextParameterResult>
{
    private static OperationReviewWindow? _shownWindow;

    protected override bool PreviewBeforeCommit => true;

    protected override IRevitOperation<SetTextParameterInput, SetTextParameterResult> GetOperation(UIApplication application)
        => new SetTextParameterOperation(ParameterCheckerPlugin.IsRussian);

    protected override bool TryCreateInput(
        UIApplication application,
        IRevitOperation<SetTextParameterInput, SetTextParameterResult> operation,
        out SetTextParameterInput input)
    {
        input = new SetTextParameterInput();
        var russian = ParameterCheckerPlugin.IsRussian;
        var uiDocument = application.ActiveUIDocument;
        var selection = uiDocument?.Selection.GetElementIds();
        if (uiDocument?.Document is null || selection is null || selection.Count == 0)
        {
            TaskDialog.Show("BimContour", russian
                ? "Откройте документ и выделите один или несколько элементов."
                : "Open a document and select one or more elements.");
            return false;
        }

        if (selection.Count > TextParameterEditRules.MaxElements)
        {
            TaskDialog.Show("BimContour", russian
                ? "Выбрано слишком много элементов. Максимум за один запуск: " + TextParameterEditRules.MaxElements + "."
                : "Too many elements are selected. The maximum per run is " + TextParameterEditRules.MaxElements + ".");
            return false;
        }

        var dialog = new SetTextParameterWindow(russian, selection.Count);
        WindowOwner.Ensure(dialog, application.MainWindowHandle);
        if (dialog.ShowDialog() != true) return false;

        input = new SetTextParameterInput
        {
            ElementIds = selection.Select(RevitIdCompat.ToInt64).ToArray(),
            ParameterName = dialog.ParameterName,
            Value = dialog.ParameterValue,
            ConflictPolicy = dialog.ConflictPolicy
        };
        return true;
    }

    protected override void OnPreviewReady(
        UIApplication application,
        IRevitOperation<SetTextParameterInput, SetTextParameterResult> operation,
        SetTextParameterInput input,
        OperationExecutionResult<SetTextParameterResult> preview)
    {
        _shownWindow?.Hide();
        var russian = ParameterCheckerPlugin.IsRussian;
        var window = new OperationReviewWindow(russian);
        _shownWindow = window;
        var session = new ReviewSession(application, operation, input)
        {
            Preview = preview
        };
        var supportsExclusions = operation is IRevitExcludableOperation<SetTextParameterInput>;
        window.LocateRequested = row => Locate(session, window, row);
        window.RecomputeRequested = excluded => Recompute(session, window, excluded, supportsExclusions);
        window.ApproveRequested = () => Approve(session, window, supportsExclusions);
        window.Bind(ReviewTitle(operation, russian), preview.ChangeSet, supportsExclusions);
        window.ShowOwned(application.MainWindowHandle);
    }

    private static void Locate(ReviewSession session, OperationReviewWindow window, OperationReviewRow row)
    {
        Host.GetService<RevitTaskExecutor>().Post(() =>
        {
            string message;
            var isError = false;
            try
            {
                var application = session.Application;
                var uiDocument = application.ActiveUIDocument;
                if (uiDocument?.Document is null)
                {
                    message = T(session.Russian, "Нет активного документа.", "There is no active document.");
                    isError = true;
                }
                else if (!string.Equals(RevitOperationRuntime.DocumentKey(uiDocument.Document), session.Preview.DocumentKey, StringComparison.Ordinal))
                {
                    message = T(session.Russian, "Предпросмотр относится к другому документу. Модель не изменена.",
                        "The preview belongs to another document. The model was not changed.");
                    isError = true;
                }
                else if (!long.TryParse(row.DisplayId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rawId))
                {
                    message = T(session.Russian, "У строки нет локального ID элемента.", "This row has no document-local element ID.");
                    isError = true;
                }
                else
                {
                    ElementId id;
                    try
                    {
                        id = RevitIdCompat.FromInt64(rawId);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        id = ElementId.InvalidElementId;
                    }
                    var element = id == ElementId.InvalidElementId ? null : uiDocument.Document.GetElement(id);
                    if (element is null || !string.Equals(element.UniqueId, row.StableId, StringComparison.Ordinal))
                    {
                        message = T(session.Russian, "Элемент больше не существует или был заменён.", "The element no longer exists or was replaced.");
                        isError = true;
                    }
                    else
                    {
                        uiDocument.Selection.SetElementIds(new[] { id });
                        uiDocument.ShowElements(id);
                        message = T(session.Russian, "Элемент выделен и показан в Revit.", "The element was selected and shown in Revit.");
                    }
                }
            }
            catch (Exception exception)
            {
                message = T(session.Russian, "Не удалось показать элемент: ", "Could not locate the element: ") + exception.Message;
                isError = true;
            }
            window.Dispatcher.InvokeIfNeeded(() => window.ShowStatus(message, isError));
        });
    }

    private static void Recompute(
        ReviewSession session,
        OperationReviewWindow window,
        IReadOnlyList<string> excludedIds,
        bool supportsExclusions)
    {
        if (!supportsExclusions || session.Operation is not IRevitExcludableOperation<SetTextParameterInput> excludable)
        {
            window.SetBusy(false);
            window.ShowStatus(T(session.Russian, "Исключения не поддерживаются этой операцией.", "Exclusions are not supported by this operation."), true);
            return;
        }

        foreach (var id in excludedIds) session.Excluded.Add(id);
        var reduced = excludable.WithExcludedTargets(session.OriginalInput, session.Excluded);
        Host.GetService<RevitTaskExecutor>().Post(() =>
        {
            OperationExecutionResult<SetTextParameterResult> preview;
            try
            {
                preview = OperationRibbonRunner.RunPreview(session.Application, session.Operation, reduced);
            }
            catch (Exception exception)
            {
                window.Dispatcher.InvokeIfNeeded(() =>
                {
                    window.SetBusy(false);
                    window.ShowStatus(T(session.Russian, "Ошибка пересчёта: ", "Recompute failed: ") + exception.Message, true);
                });
                return;
            }

            window.Dispatcher.InvokeIfNeeded(() =>
            {
                if (preview.Status == OperationExecutionStatus.Previewed && preview.PreviewTicket is not null)
                {
                    session.CurrentInput = reduced;
                    session.Preview = preview;
                    window.Bind(ReviewTitle(session.Operation, session.Russian), preview.ChangeSet, supportsExclusions);
                    window.ShowStatus(T(session.Russian, "Предпросмотр пересчитан с учётом исключений. Проверьте изменения снова.",
                        "The preview was recomputed with the exclusions. Review the changes again."));
                }
                else
                {
                    window.SetBusy(false);
                    window.ShowStatus(preview.Error?.Message
                                      ?? T(session.Russian, "Не удалось пересчитать предпросмотр.", "Could not recompute the preview."), true);
                }
            });
        });
    }

    private void Approve(ReviewSession session, OperationReviewWindow window, bool supportsExclusions)
    {
        var ticket = session.Preview.PreviewTicket;
        var input = session.CurrentInput;
        var operation = session.Operation;
        var application = session.Application;
        Host.GetService<RevitTaskExecutor>().Post(() =>
        {
            OperationExecutionResult<SetTextParameterResult> result;
            try
            {
                result = OperationRibbonRunner.RunCommit(application, operation, input, ticket);
            }
            catch (Exception exception)
            {
                window.Dispatcher.InvokeIfNeeded(() =>
                {
                    window.SetBusy(false);
                    window.ShowStatus(T(session.Russian, "Ошибка применения: ", "Apply failed: ") + exception.Message, true);
                });
                return;
            }

            if (result.Error?.Code == OperationErrorCodes.StalePreview)
            {
                OperationExecutionResult<SetTextParameterResult> refreshed;
                try
                {
                    refreshed = OperationRibbonRunner.RunPreview(application, operation, input);
                }
                catch (Exception exception)
                {
                    window.Dispatcher.InvokeIfNeeded(() =>
                    {
                        window.SetBusy(false);
                        window.ShowStatus(T(session.Russian, "Модель изменилась, но новый предпросмотр не удался: ",
                            "The model changed and the fresh preview failed: ") + exception.Message, true);
                    });
                    return;
                }

                window.Dispatcher.InvokeIfNeeded(() =>
                {
                    if (refreshed.Status == OperationExecutionStatus.Previewed && refreshed.PreviewTicket is not null)
                    {
                        session.Preview = refreshed;
                        window.Bind(ReviewTitle(operation, session.Russian), refreshed.ChangeSet, supportsExclusions);
                        window.ShowStatus(T(session.Russian,
                            "Модель или ограничения изменились после предпросмотра. Показан новый предпросмотр — проверьте его снова. Коммит не выполнялся.",
                            "The model or constraints changed after the preview. A fresh preview is shown; review it again. Nothing was committed."), true);
                    }
                    else
                    {
                        window.SetBusy(false);
                        window.ShowStatus(refreshed.Error?.Message
                                          ?? T(session.Russian, "Не удалось обновить предпросмотр.", "Could not refresh the preview."), true);
                    }
                });
                return;
            }

            window.Dispatcher.InvokeIfNeeded(() =>
            {
                if (result.Committed || result.Status == OperationExecutionStatus.Succeeded)
                {
                    window.Hide();
                    OnCompleted(application, result);
                }
                else if (result.Status == OperationExecutionStatus.Cancelled)
                {
                    window.SetBusy(false);
                    window.ShowStatus(T(session.Russian,
                        "Операция отменена, изменения откатаны. Модель не изменена; можно повторить применение или отклонить предпросмотр.",
                        "The operation was cancelled and rolled back. The model is unchanged; you can retry Apply or reject the preview."), true);
                }
                else
                {
                    window.SetBusy(false);
                    window.ShowStatus(result.Error?.Message
                                      ?? T(session.Russian, "Операция не применена; модель не изменена.", "The operation was not applied; the model is unchanged."), true);
                }
            });
        });
    }

    protected override void OnCompleted(UIApplication application, OperationExecutionResult<SetTextParameterResult> result)
    {
        if (result.Status is OperationExecutionStatus.Failed or OperationExecutionStatus.Cancelled)
        {
            base.OnCompleted(application, result);
            return;
        }

        var summary = result.Result;
        if (summary is null) return;
        var russian = ParameterCheckerPlugin.IsRussian;
        var text = russian
            ? string.Format(CultureInfo.InvariantCulture,
                "Операция завершена. Запрошено элементов: {0}; изменено: {1}; без изменений: {2}; пропущено: {3}.",
                summary.Requested, summary.Changed, summary.Unchanged, summary.Skipped)
            : string.Format(CultureInfo.InvariantCulture,
                "Operation completed. Requested: {0}; changed: {1}; unchanged: {2}; skipped: {3}.",
                summary.Requested, summary.Changed, summary.Unchanged, summary.Skipped);
        if (result.Verification is { IsFailed: false, Detail: not null })
            text += Environment.NewLine + result.Verification.Detail;
        TaskDialog.Show("BimContour", text);
    }

    private static string ReviewTitle(IRevitOperation<SetTextParameterInput, SetTextParameterResult> operation, bool russian)
        => operation.Metadata.Title + (russian ? " — проверка изменений" : " — review changes");

    private static string T(bool russian, string ru, string en) => russian ? ru : en;

    private sealed class ReviewSession
    {
        public ReviewSession(
            UIApplication application,
            IRevitOperation<SetTextParameterInput, SetTextParameterResult> operation,
            SetTextParameterInput input)
        {
            Application = application;
            Operation = operation;
            OriginalInput = input;
            CurrentInput = input;
            Russian = ParameterCheckerPlugin.IsRussian;
        }

        public UIApplication Application { get; }
        public IRevitOperation<SetTextParameterInput, SetTextParameterResult> Operation { get; }
        public SetTextParameterInput OriginalInput { get; }
        public SetTextParameterInput CurrentInput { get; set; }
        public OperationExecutionResult<SetTextParameterResult> Preview { get; set; } = null!;
        public HashSet<string> Excluded { get; } = new(StringComparer.Ordinal);
        public bool Russian { get; }
    }
}
