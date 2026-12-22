#nullable disable
using System;
using System.Collections.Generic;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.Mcp.Services
{
    /// <summary>
    ///     Lists the documents open in Revit with the facts a client needs to choose one: title, path,
    ///     whether it is the active document, read-only state, worksharing and family-document flag.
    /// </summary>
    /// <remarks>
    ///     Document wrappers are not stable between API contexts, so the active document is matched by
    ///     <see cref="DocumentIdentity" /> (path + title) computed here, on the Revit thread.
    /// </remarks>
    public class ListDocumentsEventHandler : IWaitableExternalEventHandler
    {
        private readonly ManualResetEvent _resetEvent = new(false);

        /// <summary>The open documents, or an empty list when the read failed.</summary>
        public IReadOnlyList<object> ResultInfo { get; private set; } = Array.Empty<object>();

        public bool WaitForCompletion(int timeoutMilliseconds = 10000)
        {
            _resetEvent.Reset();
            return _resetEvent.WaitOne(timeoutMilliseconds);
        }

        public void Execute(UIApplication app)
        {
            try
            {
                var activeKey = DocumentIdentity.Key(app.ActiveUIDocument?.Document);
                var documents = new List<object>();

                foreach (Document document in app.Application.Documents)
                {
                    documents.Add(new
                    {
                        title = document.Title,
                        path = document.PathName,
                        isActive = string.Equals(DocumentIdentity.Key(document), activeKey, StringComparison.Ordinal),
                        isReadOnly = document.IsReadOnly,
                        isWorkshared = document.IsWorkshared,
                        isFamilyDocument = document.IsFamilyDocument
                    });
                }

                ResultInfo = documents;
            }
            finally
            {
                _resetEvent.Set();
            }
        }

        public string GetName() => McpText.Say("Список документов", "Document list");
    }
}
