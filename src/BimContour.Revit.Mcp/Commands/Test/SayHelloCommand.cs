#nullable disable
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Services;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Commands.Test
{
    public class SayHelloCommand : McpCommandBase
    {
        private static readonly object _executionLock = new object();
        private SayHelloEventHandler _handler => (SayHelloEventHandler)Handler;

        public override string CommandName => "say_hello";

        /// <summary>Reads the model or the UI only.</summary>
        public override bool IsReadOnly => true;

        public SayHelloCommand(UIApplication uiApp)
            : base(new SayHelloEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            lock (_executionLock)
            {
                try
                {
                    // Parse optional message parameter
                    string message = "Hello MCP!";
                    if (parameters?["message"] != null)
                    {
                        message = parameters["message"].ToString();
                    }

                    _handler.Message = message;

                    if (RaiseAndWaitForCompletion(15000))
                    {
                        return new { success = true, message = message };
                    }
                    else
                    {
                        throw new TimeoutException("Say hello operation timed out");
                    }
                }
                catch (Exception ex)
                {
                    throw new Exception($"Say hello failed: {ex.Message}");
                }
            }
        }
    }
}
