#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.Access
{
    public class GetAvailableFamilyTypesCommand : McpCommandBase
    {
        private static readonly object _executionLock = new object();
        private GetAvailableFamilyTypesEventHandler _handler => (GetAvailableFamilyTypesEventHandler)Handler;

        public override string CommandName => "get_available_family_types";

        /// <summary>Reads the model or the UI only.</summary>
        public override bool IsReadOnly => true;

        public GetAvailableFamilyTypesCommand(UIApplication uiApp)
            : base(new GetAvailableFamilyTypesEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            lock (_executionLock)
            {
                try
                {
                    // 解析参数
                    List<string> categoryList = parameters?["categoryList"]?.ToObject<List<string>>() ?? new List<string>();
                    string familyNameFilter = parameters?["familyNameFilter"]?.Value<string>();
                    int? limit = parameters?["limit"]?.Value<int>();

                    // 设置查询参数
                    _handler.CategoryList = categoryList;
                    _handler.FamilyNameFilter = familyNameFilter;
                    _handler.Limit = limit;

                    // 触发外部事件并等待完成，最多等待15秒
                    if (RaiseAndWaitForCompletion(15000))
                    {
                        return _handler.ResultFamilyTypes;
                    }
                    else
                    {
                        throw new TimeoutException(McpText.Say("Превышено время ожидания типоразмеров семейств.", "Timed out while reading the available family types."));
                    }
                }
                catch (Exception ex)
                {
                    throw new Exception(McpText.Format("Не удалось получить типоразмеры семейств: {0}", "Failed to read the available family types: {0}", ex.Message));
                }
            }
        }
    }
}
