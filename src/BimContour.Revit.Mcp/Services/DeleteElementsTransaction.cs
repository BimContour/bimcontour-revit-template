using Autodesk.Revit.DB;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Mcp.Utils;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Services;

/// <summary>
///     The document-level implementation of the legacy <c>delete_element</c> tool. It has no UI or
///     external-event dependency so the transaction outcome can be exercised by Revit API tests.
/// </summary>
public static class DeleteElementsTransaction
{
    public static JObject Execute(Document doc, IEnumerable<string?> rawElementIds, bool supports64BitIds)
    {
        if (doc is null) throw new ArgumentNullException(nameof(doc));
        if (rawElementIds is null) throw new ArgumentNullException(nameof(rawElementIds));

        var requested = new List<long>();
        var seen = new HashSet<long>();
        var invalid = new List<string>();
        var missing = new List<long>();
        var duplicates = new List<long>();

        foreach (var raw in rawElementIds)
        {
            var text = raw ?? string.Empty;
            if (!ElementIdValue.TryParse(text, out var id, out _)
                || !ElementIdValue.IsSupportedValue(id, supports64BitIds))
            {
                invalid.Add(text);
                continue;
            }

            if (!seen.Add(id))
            {
                duplicates.Add(id);
                continue;
            }

            requested.Add(id);
            if (doc.GetElement(ElementIdCompat.From(id)) is null) missing.Add(id);
        }

        if (invalid.Count > 0 || missing.Count > 0 || requested.Count == 0)
        {
            var code = requested.Count == 0 && invalid.Count == 0 && missing.Count == 0
                ? "empty_request"
                : invalid.Count > 0 ? "invalid_ids" : "not_found";
            return Failure(code, "Invalid or missing element IDs. Nothing was deleted.", invalid, missing,
                duplicates, requested, committed: false);
        }

        using var tx = new Transaction(doc, "MCP: Delete elements");
        tx.Start();
        var deletedIds = doc.Delete(requested.Select(ElementIdCompat.From).ToList())
            .Select(id => id.GetValue())
            .Distinct()
            .OrderBy(id => id)
            .ToList();
        var status = tx.Commit();

        if (status != TransactionStatus.Committed)
        {
            var failed = Failure("commit_failed",
                $"Revit did not commit the deletion (status {status}). The model is unchanged.",
                invalid, missing, duplicates, requested, committed: false);
            failed["transactionStatus"] = status.ToString();
            return failed;
        }

        var requestedSet = new HashSet<long>(requested);
        return new JObject
        {
            ["ok"] = true,
            ["committed"] = true,
            ["deleted"] = true,
            ["count"] = deletedIds.Count,
            ["requestedIds"] = NumberArray(requested),
            ["deletedIds"] = NumberArray(deletedIds),
            ["dependentIds"] = NumberArray(deletedIds.Where(id => !requestedSet.Contains(id))),
            ["duplicateIds"] = NumberArray(duplicates.Distinct())
        };
    }

    private static JObject Failure(
        string code,
        string message,
        IEnumerable<string> invalid,
        IEnumerable<long> missing,
        IEnumerable<long> duplicates,
        IEnumerable<long> requested,
        bool committed) => new()
        {
            ["ok"] = false,
            ["committed"] = committed,
            ["deleted"] = false,
            ["count"] = 0,
            ["requestedIds"] = NumberArray(requested),
            ["deletedIds"] = new JArray(),
            ["dependentIds"] = new JArray(),
            ["missingIds"] = NumberArray(missing),
            ["invalidIds"] = new JArray(invalid),
            ["duplicateIds"] = NumberArray(duplicates.Distinct()),
            ["error"] = new JObject { ["code"] = code, ["message"] = message }
        };

    private static JArray NumberArray(IEnumerable<long> values) => new(values.Cast<object>().ToArray());
}
