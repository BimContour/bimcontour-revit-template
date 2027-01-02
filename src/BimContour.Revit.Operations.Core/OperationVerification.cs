using System.Text.Json.Nodes;

namespace BimContour.Revit.Operations.Core;

/// <summary>Outcome of reading a committed operation result back from the model.</summary>
public sealed class OperationVerification
{
    public const string PassedStatus = "passed";
    public const string FailedStatus = "failed";
    public const string SkippedStatus = "skipped";
    public const string NotSupportedStatus = "not_supported";

    private OperationVerification(string status, string? detail, JsonNode? observed)
    {
        Status = status;
        Detail = detail;
        Observed = observed;
    }

    public string Status { get; }
    public string? Detail { get; }
    public JsonNode? Observed { get; }
    public bool IsFailed => Status == FailedStatus;

    public static OperationVerification Pass(string? detail = null, JsonNode? observed = null)
        => new(PassedStatus, detail, observed);

    public static OperationVerification Fail(string detail, JsonNode? observed = null)
        => new(FailedStatus, detail, observed);

    public static OperationVerification Skip(string detail) => new(SkippedStatus, detail, null);
    public static OperationVerification NotSupported() => new(NotSupportedStatus, null, null);

    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["status"] = Status,
            ["detail"] = Detail
        };
        if (Observed is not null) json["observed"] = Observed.DeepClone();
        return json;
    }
}
