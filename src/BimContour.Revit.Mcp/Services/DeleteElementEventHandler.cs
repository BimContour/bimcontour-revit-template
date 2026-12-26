using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Services;

public sealed class DeleteElementEventHandler : IWaitableExternalEventHandler
{
    public string[] ElementIds { get; set; } = Array.Empty<string>();
    public JObject? Result { get; private set; }
    private readonly ManualResetEventSlim _completed = new();

    public bool WaitForCompletion(int timeoutMilliseconds = 10000) => _completed.Wait(timeoutMilliseconds);

    public void Execute(UIApplication app)
    {
        _completed.Reset();
        Result = null;
        try
        {
            var doc = app.ActiveUIDocument?.Document
                      ?? throw new InvalidOperationException("Delete requires an active document.");
            Result = DeleteElementsTransaction.Execute(doc, ElementIds, ElementIdCompat.Supports64BitIds);
        }
        catch (Exception exception)
        {
            Result = new JObject
            {
                ["ok"] = false,
                ["committed"] = false,
                ["deleted"] = false,
                ["count"] = 0,
                ["deletedIds"] = new JArray(),
                ["dependentIds"] = new JArray(),
                ["error"] = new JObject { ["code"] = "delete_failed", ["message"] = exception.Message }
            };
        }
        finally
        {
            _completed.Set();
        }
    }

    public string GetName() => McpText.Say("Удаление элементов", "Delete elements");
}
