using System;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.UI;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.Ui.Operations;

/// <summary>
///     Runs a typed operation for a ribbon entry point with the shared progress window, a fresh
///     cancellation token and the dispatcher owned by the stable platform. The window lives on its
///     own STA thread, so it keeps repainting while the Revit thread performs the work.
/// </summary>
public static class OperationRibbonRunner
{
    /// <summary>Dispatches one ribbon invocation and maps its progress to the shared presenter.</summary>
    public static OperationExecutionResult<TResult> Run<TInput, TResult>(
        UIApplication application,
        IRevitOperation<TInput, TResult> operation,
        TInput input)
        => RunCore(application, operation, input, preview: false, ticket: null);

    /// <summary>Runs a real rollback preview and returns its change set and preview ticket.</summary>
    public static OperationExecutionResult<TResult> RunPreview<TInput, TResult>(
        UIApplication application,
        IRevitOperation<TInput, TResult> operation,
        TInput input)
        => RunCore(application, operation, input, preview: true, ticket: null);

    /// <summary>Commits a reviewed preview with its ticket; the dispatcher rechecks freshness first.</summary>
    public static OperationExecutionResult<TResult> RunCommit<TInput, TResult>(
        UIApplication application,
        IRevitOperation<TInput, TResult> operation,
        TInput input,
        OperationPreviewTicket? ticket)
        => RunCore(application, operation, input, preview: false, ticket: ticket);

    private static OperationExecutionResult<TResult> RunCore<TInput, TResult>(
        UIApplication application,
        IRevitOperation<TInput, TResult> operation,
        TInput input,
        bool preview,
        OperationPreviewTicket? ticket)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));
        if (operation is null) throw new ArgumentNullException(nameof(operation));

        var isRussian = application.Application.Language == LanguageType.Russian;
        var presenter = new ProgressWindowService();
        presenter.Show(operation.Metadata.Title, application.MainWindowHandle, isRussian ? "Отмена" : "Cancel");
        var cancellation = presenter.Token;
        try
        {
            var progress = new RelayProgress(value =>
                presenter.Report(Describe(value, isRussian), value.Processed, value.Total));
            var request = new OperationRequest(operation.Metadata.Id, input)
            {
                Source = OperationInvocationSource.Ribbon,
                Cancellation = cancellation,
                Progress = progress,
                Preview = preview,
                PreviewTicket = ticket,
                RequestId = "ribbon-" + Guid.NewGuid().ToString("N").Substring(0, 8)
            };
            var runtime = new RevitOperationRuntime(application);
            var dispatcher = new OperationDispatcher(OperationHub.Registry, runtime);
            return new OperationExecutionResult<TResult>(dispatcher.Execute(request));
        }
        finally
        {
            presenter.Close();
        }
    }

    private static string Describe(OperationProgress progress, bool isRussian)
    {
        if (!string.IsNullOrWhiteSpace(progress.Message)) return progress.Message;
        return progress.Stage switch
        {
            OperationProgressStage.Starting => isRussian ? "Подготовка…" : "Preparing…",
            OperationProgressStage.Validating => isRussian ? "Проверка аргументов…" : "Validating arguments…",
            OperationProgressStage.Executing => isRussian ? "Выполнение…" : "Running…",
            OperationProgressStage.Verifying => isRussian ? "Проверка результата…" : "Verifying the result…",
            OperationProgressStage.Committing => isRussian ? "Фиксация изменений…" : "Committing changes…",
            OperationProgressStage.RollingBack => isRussian ? "Откат изменений…" : "Rolling back changes…",
            OperationProgressStage.Completed => isRussian ? "Готово" : "Done",
            OperationProgressStage.Cancelled => isRussian ? "Отменено" : "Cancelled",
            _ => isRussian ? "Ошибка" : "Failed"
        };
    }

    private sealed class RelayProgress : IProgress<OperationProgress>
    {
        private readonly Action<OperationProgress> _onReport;
        public RelayProgress(Action<OperationProgress> onReport) => _onReport = onReport;
        public void Report(OperationProgress value) => _onReport(value);
    }
}
