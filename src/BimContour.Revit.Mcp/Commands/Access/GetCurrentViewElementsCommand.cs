#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.Access
{
    public class GetCurrentViewElementsCommand : McpCommandBase
    {
        private GetCurrentViewElementsEventHandler _handler => (GetCurrentViewElementsEventHandler)Handler;

        public override string CommandName => "get_current_view_elements";

        /// <summary>Reads the model or the UI only.</summary>
        public override bool IsReadOnly => true;

        public GetCurrentViewElementsCommand(UIApplication uiApp)
            : base(new GetCurrentViewElementsEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                // 解析参数
                List<string> modelCategoryList = parameters?["modelCategoryList"]?.ToObject<List<string>>() ?? new List<string>();
                List<string> annotationCategoryList = parameters?["annotationCategoryList"]?.ToObject<List<string>>() ?? new List<string>();
                bool includeHidden = parameters?["includeHidden"]?.Value<bool>() ?? false;
                int limit = parameters?["limit"]?.Value<int>() ?? 100;

                // 任意共享/项目参数：parameterNames 列出需要的名字，includeAllParameters 返回全部
                // Arbitrary shared/project parameters: `parameterNames` asks for specific names,
                // `includeAllParameters` returns every instance and type parameter.
                List<string> parameterNames = parameters?["parameterNames"]?.ToObject<List<string>>() ?? new List<string>();
                bool includeAllParameters = parameters?["includeAllParameters"]?.Value<bool>() ?? false;

                // 设置查询参数
                _handler.SetQueryParameters(modelCategoryList, annotationCategoryList, includeHidden, limit,
                    parameterNames, includeAllParameters);

                // 触发外部事件并等待完成
                if (RaiseAndWaitForCompletion(60000)) // Ожидание 60 с: чтение элементов вида может быть долгим.
                {
                    return _handler.ResultInfo;
                }
                else
                {
                    throw new TimeoutException(McpText.Say("Превышено время ожидания элементов активного вида.", "Timed out while reading the elements of the active view."));
                }
            }
            catch (Exception ex)
            {
                throw new Exception(McpText.Format("Не удалось получить элементы активного вида: {0}", "Failed to read the elements of the active view: {0}", ex.Message));
            }
        }
    }
}
