#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.Access
{
    public class GetSelectedElementsCommand : McpCommandBase
    {
        private static readonly object _executionLock = new object();
        private GetSelectedElementsEventHandler _handler => (GetSelectedElementsEventHandler)Handler;

        public override string CommandName => "get_selected_elements";

        /// <summary>Reads the model or the UI only.</summary>
        public override bool IsReadOnly => true;

        public GetSelectedElementsCommand(UIApplication uiApp)
            : base(new GetSelectedElementsEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            lock (_executionLock)
            {
                try
                {
                    // 解析参数
                    int? limit = parameters?["limit"]?.Value<int>();

                    // 设置数量限制
                    _handler.Limit = limit;

                    // 触发外部事件并等待完成
                    if (RaiseAndWaitForCompletion(15000))
                    {
                        return _handler.ResultElements;
                    }
                    else
                    {
                        throw new TimeoutException(McpText.Say("Превышено время ожидания выбранных элементов.", "Timed out while reading the selected elements."));
                    }
                }
                catch (Exception ex)
                {
                    throw new Exception(McpText.Format("Не удалось получить выбранные элементы: {0}", "Failed to read the selected elements: {0}", ex.Message));
                }
            }
        }
    }
}
