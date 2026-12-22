#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Models.Common;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands
{
    public class OperateElementCommand : McpCommandBase
    {
        private OperateElementEventHandler _handler => (OperateElementEventHandler)Handler;

        /// <summary>
        /// 命令名称
        /// </summary>
        public override string CommandName => "operate_element";

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="uiApp">Revit UIApplication</param>
        public OperateElementCommand(UIApplication uiApp)
            : base(new OperateElementEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                OperationSetting data = new OperationSetting();
                // 解析参数
                data = parameters["data"].ToObject<OperationSetting>();
                if (data == null)
                    throw new ArgumentNullException(nameof(data));

                // 设置点状构件体参数
                _handler.SetParameters(data);

                // 触发外部事件并等待完成
                if (RaiseAndWaitForCompletion(10000))
                {
                    return _handler.Result;
                }
                else
                {
                    throw new TimeoutException(McpText.Say("Превышено время ожидания операции с элементами.", "Timed out while operating on the elements."));
                }
            }
            catch (Exception ex)
            {
                throw new Exception(McpText.Format("Не удалось выполнить операцию с элементами: {0}", "Failed to operate on the elements: {0}", ex.Message));
            }
        }
    }
}
