#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services.DataExtraction;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.DataExtraction
{
    public class AnalyzeModelStatisticsCommand : McpCommandBase
    {
        private AnalyzeModelStatisticsEventHandler _handler => (AnalyzeModelStatisticsEventHandler)Handler;

        public override string CommandName => "analyze_model_statistics";

        /// <summary>Reads the model or the UI only.</summary>
        public override bool IsReadOnly => true;

        public AnalyzeModelStatisticsCommand(UIApplication uiApp)
            : base(new AnalyzeModelStatisticsEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                // Parse parameters
                bool includeDetailedTypes = parameters?["includeDetailedTypes"]?.Value<bool>() ?? true;

                // Set parameters
                _handler.SetParameters(includeDetailedTypes);

                // Execute and wait
                if (RaiseAndWaitForCompletion(120000)) // 120 second timeout for large models
                {
                    return _handler.ResultInfo;
                }
                else
                {
                    throw new TimeoutException("Model statistics analysis timed out");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to analyze model statistics: {ex.Message}");
            }
        }
    }
}
