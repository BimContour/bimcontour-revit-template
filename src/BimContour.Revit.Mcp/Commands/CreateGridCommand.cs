#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Models.Architecture;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands
{
    public class CreateGridCommand : McpCommandBase
    {
        private CreateGridEventHandler _handler => (CreateGridEventHandler)Handler;

        /// <summary>
        /// Command name for MCP protocol
        /// </summary>
        public override string CommandName => "create_grid";

        /// <summary>
        /// Constructor
        /// </summary>
        /// <param name="uiApp">Revit UIApplication</param>
        public CreateGridCommand(UIApplication uiApp)
            : base(new CreateGridEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                // Parse parameters
                GridCreationInfo data = parameters.ToObject<GridCreationInfo>();

                if (data == null)
                    throw new ArgumentNullException(nameof(data), "Grid creation data is null");

                // Validate before processing
                if (!data.Validate(out string validationError))
                {
                    throw new ArgumentException($"Invalid grid parameters: {validationError}");
                }

                // Set parameters and trigger event
                _handler.SetParameters(data);

                // Wait for completion with 10 second timeout
                if (RaiseAndWaitForCompletion(10000))
                {
                    return _handler.Result;
                }
                else
                {
                    throw new TimeoutException("Grid creation operation timed out");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to create grid system: {ex.Message}");
            }
        }
    }
}
