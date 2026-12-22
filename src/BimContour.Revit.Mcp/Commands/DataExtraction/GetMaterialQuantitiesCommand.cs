#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services.DataExtraction;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.DataExtraction
{
    public class GetMaterialQuantitiesCommand : McpCommandBase
    {
        private GetMaterialQuantitiesEventHandler _handler => (GetMaterialQuantitiesEventHandler)Handler;

        public override string CommandName => "get_material_quantities";

        /// <summary>Reads the model or the UI only.</summary>
        public override bool IsReadOnly => true;

        public GetMaterialQuantitiesCommand(UIApplication uiApp)
            : base(new GetMaterialQuantitiesEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                // Parse parameters
                List<string> categoryFilters = parameters?["categoryFilters"]?.ToObject<List<string>>();
                bool selectedElementsOnly = parameters?["selectedElementsOnly"]?.Value<bool>() ?? false;

                // Set parameters
                _handler.SetParameters(categoryFilters, selectedElementsOnly);

                // Execute and wait
                if (RaiseAndWaitForCompletion(120000)) // 120 second timeout for large projects
                {
                    return _handler.ResultInfo;
                }
                else
                {
                    throw new TimeoutException("Material quantities calculation timed out");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to get material quantities: {ex.Message}");
            }
        }
    }
}
