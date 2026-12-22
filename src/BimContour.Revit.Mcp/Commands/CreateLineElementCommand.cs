#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Models.Common;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands
{
    public class CreateLineElementCommand : McpCommandBase
    {
        private CreateLineElementEventHandler _handler => (CreateLineElementEventHandler)Handler;

        /// <summary>
        /// 命令名称
        /// </summary>
        public override string CommandName => "create_line_based_element";

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="uiApp">Revit UIApplication</param>
        public CreateLineElementCommand(UIApplication uiApp)
            : base(new CreateLineElementEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                List<LineElement> data = new List<LineElement>();
                // 解析参数
                data = parameters["data"].ToObject<List<LineElement>>();
                if (data == null)
                    throw new ArgumentNullException(nameof(data));

                // 设置线状构件体参数
                _handler.SetParameters(data);

                // 触发外部事件并等待完成
                if (RaiseAndWaitForCompletion(10000))
                {
                    return _handler.Result;
                }
                else
                {
                    throw new TimeoutException(McpText.Say("Превышено время ожидания создания линейного элемента.", "Timed out while creating the line-based element."));
                }
            }
            catch (Exception ex)
            {
                throw new Exception(McpText.Format("Не удалось создать линейный элемент: {0}", "Failed to create the line-based element: {0}", ex.Message));
            }
        }
    }
}
