#nullable disable
using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.Access
{
    /// <summary>
    ///     Activates an already open document of the same Revit session, so the following commands work
    ///     with it. Revit has no API to «set» the active document: the supported route is
    ///     <c>UIApplication.OpenAndActivateDocument</c>, hence this command instead of a parameter on
    ///     every tool.
    /// </summary>
    public class ActivateDocumentCommand : McpCommandBase
    {
        private ActivateDocumentEventHandler TypedHandler => (ActivateDocumentEventHandler)Handler;

        public override string CommandName => "activate_document";

        /// <summary>Only changes the active document.</summary>
        public override bool IsReadOnly => true;

        public ActivateDocumentCommand(UIApplication uiApp)
            : base(new ActivateDocumentEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            var document = parameters?["document"]?.Value<string>();
            if (string.IsNullOrWhiteSpace(document))
                throw new ArgumentException(McpText.Say(
                    "Не указан документ: передайте путь или заголовок из list_documents.",
                    "The document is missing: pass a path or title from list_documents."));

            TypedHandler.Prepare(document);

            try
            {
                if (RaiseAndWaitForCompletion(30000))
                {
                    if (!string.IsNullOrWhiteSpace(TypedHandler.ErrorMessage))
                        throw new InvalidOperationException(TypedHandler.ErrorMessage);

                    return TypedHandler.ResultInfo;
                }

                throw new TimeoutException(McpText.Say(
                    "Превышено время ожидания активации документа.",
                    "Timed out while activating the document."));
            }
            catch (Exception ex) when (ex is not InvalidOperationException || ex.Message != TypedHandler.ErrorMessage)
            {
                throw new InvalidOperationException(McpText.Format(
                    "Не удалось активировать документ: {0}",
                    "Failed to activate the document: {0}",
                    ex.Message), ex);
            }
        }
    }
}
