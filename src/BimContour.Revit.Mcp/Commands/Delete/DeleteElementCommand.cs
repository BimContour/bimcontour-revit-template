#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.Delete
{
    public class DeleteElementCommand : McpCommandBase
    {
        private static readonly object _executionLock = new object();
        private DeleteElementEventHandler _handler => (DeleteElementEventHandler)Handler;

        public override string CommandName => "delete_element";

        public DeleteElementCommand(UIApplication uiApp)
            : base(new DeleteElementEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            lock (_executionLock)
            {
                try
                {
                    // 解析数组参数
                    var elementIds = parameters?["elementIds"]?.ToObject<string[]>();
                    if (elementIds == null || elementIds.Length == 0)
                    {
                        throw new ArgumentException(McpText.Say("Список id элементов пуст.", "The element id list is empty."));
                    }

                    // 设置要删除的元素ID数组
                    _handler.ElementIds = elementIds;

                    // 触发外部事件并等待完成
                    if (RaiseAndWaitForCompletion(15000))
                    {
                        if (_handler.IsSuccess)
                        {
                            return new { deleted = true, count = _handler.DeletedCount };
                        }
                        else
                        {
                            throw new Exception(McpText.Say("Не удалось удалить элементы.", "Failed to delete the elements."));
                        }
                    }
                    else
                    {
                        throw new TimeoutException(McpText.Say("Превышено время ожидания удаления элементов.", "Timed out while deleting the elements."));
                    }
                }
                catch (Exception ex)
                {
                    throw new Exception(McpText.Format("Не удалось удалить элементы: {0}", "Failed to delete the elements: {0}", ex.Message));
                }
            }
        }
    }
}
