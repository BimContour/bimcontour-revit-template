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
    public class GetCurrentViewInfoCommand : McpCommandBase
    {
        private GetCurrentViewInfoEventHandler _handler => (GetCurrentViewInfoEventHandler)Handler;

        public override string CommandName => "get_current_view_info";

        /// <summary>Reads the model or the UI only.</summary>
        public override bool IsReadOnly => true;

        public GetCurrentViewInfoCommand(UIApplication uiApp)
            : base(new GetCurrentViewInfoEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            // 触发外部事件并等待完成
            if (RaiseAndWaitForCompletion(10000)) // Ожидание 10 с.
            {
                return _handler.ResultInfo;
            }
            else
            {
                throw new TimeoutException(McpText.Say("Превышено время ожидания сведений о виде.", "Timed out while reading the view info."));
            }
        }
    }
}
