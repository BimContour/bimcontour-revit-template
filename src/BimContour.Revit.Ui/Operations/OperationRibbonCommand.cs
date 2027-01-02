using System;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.UI;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.Ui.Operations;

/// <summary>
///     Hot-reload-compatible ribbon adapter on the shared operation dispatcher. The command lives
///     in the stamped module assembly, while routing, transactions and progress live in the stable
///     platform and shared Ui. <see cref="HotCommand"/> still selects the newest module build
///     before <see cref="RunOwn"/> reaches this adapter.
/// </summary>
public abstract class OperationRibbonCommand<TInput, TResult> : HotCommand
{
    /// <summary>Returns the typed operation the button invokes (registered by the module at startup).</summary>
    protected abstract IRevitOperation<TInput, TResult> GetOperation(UIApplication application);

    /// <summary>
    ///     Collects the typed input from the live selection or a dialog. Return false when the user
    ///     cancelled before execution; no progress window or transaction is opened then.
    /// </summary>
    protected abstract bool TryCreateInput(
        UIApplication application,
        IRevitOperation<TInput, TResult> operation,
        out TInput input);

    /// <summary>When true the command first runs a rollback preview and hands it to <see cref="OnPreviewReady"/>.</summary>
    protected virtual bool PreviewBeforeCommit => false;

    /// <inheritdoc />
    protected override void RunOwn(UIApplication application)
    {
        var isRussian = application.Application.Language == LanguageType.Russian;
        IRevitOperation<TInput, TResult> operation;
        TInput input;
        try
        {
            operation = GetOperation(application);
            if (!TryCreateInput(application, operation, out input!)) return;
        }
        catch (Exception exception)
        {
            TaskDialog.Show("BimContour", isRussian
                ? "Не удалось подготовить операцию: " + exception.Message
                : "The operation could not be prepared: " + exception.Message);
            return;
        }

        OperationExecutionResult<TResult> result;
        try
        {
            if (PreviewBeforeCommit)
            {
                var preview = OperationRibbonRunner.RunPreview(application, operation, input);
                if (preview.Status == OperationExecutionStatus.Previewed && preview.PreviewTicket is not null)
                {
                    OnPreviewReady(application, operation, input, preview);
                    return;
                }

                OnCompleted(application, preview);
                return;
            }

            result = OperationRibbonRunner.Run(application, operation, input);
        }
        catch (Exception exception)
        {
            TaskDialog.Show("BimContour", isRussian
                ? "Операция завершилась ошибкой: " + exception.Message
                : "The operation failed: " + exception.Message);
            return;
        }

        OnCompleted(application, result);
    }

    /// <summary>Shows a review for a successful rollback preview; the default reports completion.</summary>
    protected virtual void OnPreviewReady(
        UIApplication application,
        IRevitOperation<TInput, TResult> operation,
        TInput input,
        OperationExecutionResult<TResult> preview)
        => OnCompleted(application, preview);

    /// <summary>Reports the final outcome after the progress window has closed.</summary>
    protected virtual void OnCompleted(UIApplication application, OperationExecutionResult<TResult> result)
    {
        var isRussian = application.Application.Language == LanguageType.Russian;
        if (result.Status == OperationExecutionStatus.Cancelled)
        {
            TaskDialog.Show("BimContour", isRussian ? "Операция отменена." : "The operation was cancelled.");
            return;
        }

        if (result.Status == OperationExecutionStatus.Failed)
        {
            TaskDialog.Show("BimContour", result.Error?.Message
                                           ?? (isRussian ? "Операция завершилась ошибкой." : "The operation failed."));
        }
    }
}
