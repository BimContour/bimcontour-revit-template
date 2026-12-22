#nullable disable
using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.Access
{
    public class ListDocumentsCommand : McpCommandBase
    {
        private ListDocumentsEventHandler TypedHandler => (ListDocumentsEventHandler)Handler;

        public override string CommandName => "list_documents";

        /// <summary>Reads the open documents only.</summary>
        public override bool IsReadOnly => true;

        public ListDocumentsCommand(UIApplication uiApp)
            : base(new ListDocumentsEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                if (RaiseAndWaitForCompletion(15000))
                    return TypedHandler.ResultInfo;

                throw new TimeoutException(McpText.Say(
                    "Превышено время ожидания списка документов.",
                    "Timed out while reading the document list."));
            }
            catch (Exception ex)
            {
                throw new Exception(McpText.Format(
                    "Не удалось получить список документов: {0}",
                    "Failed to read the document list: {0}",
                    ex.Message));
            }
        }
    }
}
