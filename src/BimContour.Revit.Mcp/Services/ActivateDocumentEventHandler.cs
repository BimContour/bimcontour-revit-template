#nullable disable
using System;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.Mcp.Services
{
    /// <summary>
    ///     Activates an open document on the Revit thread. The target must be already open: the bridge
    ///     never opens files on disk, it only moves focus inside the running session.
    /// </summary>
    public class ActivateDocumentEventHandler : IWaitableExternalEventHandler
    {
        private readonly ManualResetEvent _resetEvent = new(false);

        private string _requested = string.Empty;

        /// <summary>The active document after the call, or null when activation failed.</summary>
        public object ResultInfo { get; private set; }

        /// <summary>The reason activation failed, or null on success.</summary>
        public string ErrorMessage { get; private set; }

        public void Prepare(string document)
        {
            _requested = document ?? string.Empty;
            _resetEvent.Reset();
        }

        public bool WaitForCompletion(int timeoutMilliseconds = 10000)
            => _resetEvent.WaitOne(timeoutMilliseconds);

        public void Execute(UIApplication app)
        {
            try
            {
                var documents = app.Application.Documents.Cast<Document>().ToList();
                var target = documents.FirstOrDefault(document =>
                                 string.Equals(document.PathName, _requested, StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(document.Title, _requested, StringComparison.OrdinalIgnoreCase));

                if (target is null)
                {
                    ErrorMessage = McpText.Format(
                        "Документ «{0}» не открыт в Revit. Открытые: {1}. Откройте нужную модель вручную.",
                        "The document '{0}' is not open in Revit. Open documents: {1}. Open the model manually.",
                        _requested,
                        documents.Count == 0
                            ? McpText.Say("нет", "none")
                            : string.Join(", ", documents.Select(document => document.Title)));
                    return;
                }

                var targetKey = DocumentIdentity.Key(target);
                var active = app.ActiveUIDocument?.Document;
                var alreadyActive = string.Equals(DocumentIdentity.Key(active), targetKey, StringComparison.Ordinal);

                if (!alreadyActive)
                {
                    if (string.IsNullOrWhiteSpace(target.PathName))
                    {
                        ErrorMessage = McpText.Say(
                            "Документ ещё не сохранён на диск: Revit не может переключиться на него через API. Сохраните его и повторите.",
                            "The document has never been saved: Revit cannot switch to it through the API. Save it and retry.");
                        return;
                    }

                    app.OpenAndActivateDocument(target.PathName);
                }

                ResultInfo = new
                {
                    activated = true,
                    alreadyActive,
                    title = target.Title,
                    path = target.PathName
                };
            }
            catch (Exception exception)
            {
                ErrorMessage = exception.Message;
            }
            finally
            {
                _resetEvent.Set();
            }
        }

        public string GetName() => McpText.Say("Активация документа", "Document activation");
    }
}
