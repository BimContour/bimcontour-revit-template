#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
///     Workflow recipes ported from the upstream MCP server: read-only orchestration over already
///     verified kernel commands. They run inside Revit like any other command and compose the same
///     <c>get_model_health</c> and <c>check_clearance</c> commands the agent would call separately.
/// </summary>
public sealed class RecipeModelHealthTriageCommand : IRevitCommand
{
    private static readonly IReadOnlyDictionary<string, string> Actions = new Dictionary<string, string>
    {
        ["warnings_critical"] = "Open Manage > Warnings and clear the largest groups (duplicates, overlaps). Re-run with deep=true for the full breakdown.",
        ["warnings_high"] = "Review Manage > Warnings; resolve the biggest groups to keep the count under ~300.",
        ["file_large"] = "Split the model into linked files and purge unused content (>400-500 MB hurts open/sync).",
        ["imported_cad"] = "Replace imported CAD with LINKED CAD and remove embedded DWG/DXF geometry.",
        ["imported_images_pdfs"] = "Review imported images/PDFs; delete any that are not needed.",
        ["inplace_families_high"] = "Convert in-place families to loadable families where practical.",
        ["single_instance_groups"] = "Ungroup group types that are used only once.",
        ["empty_worksets"] = "Delete worksets that contain no elements.",
        ["unused_views_high"] = "Place useful views on sheets and delete the rest to declutter the browser.",
        ["purgeable_high"] = "Run Manage > Purge Unused to remove unused families, types, and materials.",
    };

    private static readonly IReadOnlyDictionary<string, int> SeverityRank = new Dictionary<string, int>
    {
        ["critical"] = 0,
        ["warning"] = 1,
        ["info"] = 2,
    };

    public string Name => "recipe_model_health_triage";

    public bool IsReadOnly => true;

    public string RiskLevel => "read";

    public ExecutionKind Execution => ExecutionKind.ReadOnly;

    public JsonNode? Execute(CommandContext ctx)
    {
        var deep = P.BoolOr(ctx.Parameters, "deep", false);
        var childContext = Child(ctx, new JsonObject { ["deep"] = deep });
        var data = new GetModelHealthCommand().Execute(childContext) as JsonObject
                   ?? throw new RevitCommandException("command_failed", "get_model_health returned no data.");

        var findings = new List<(int Rank, JsonObject Finding)>();

        if (data["scorecard"] is JsonObject scorecard
            && scorecard["flags"] is JsonArray flags)
        {
            foreach (var node in flags)
            {
                if (node is not JsonObject flag) continue;
                var code = flag["code"]?.GetValue<string>() ?? string.Empty;
                findings.Add((
                    Rank(flag["severity"]?.GetValue<string>()),
                    new JsonObject
                    {
                        ["severity"] = flag["severity"]?.DeepClone(),
                        ["code"] = code,
                        ["issue"] = flag["message"]?.DeepClone(),
                        ["recommendedAction"] = Actions.TryGetValue(code, out var action)
                            ? JsonValue.Create(action)
                            : JsonValue.Create("Review this metric and decide whether action is needed."),
                    }));
            }
        }

        var referencePlanes = data["complexity"] is JsonObject complexity
            ? Int(complexity["referencePlanesUnnamed"])
            : 0;
        if (referencePlanes > 50)
            findings.Add((
                SeverityRank["info"],
                new JsonObject
                {
                    ["severity"] = "info",
                    ["code"] = "unnamed_reference_planes",
                    ["issue"] = $"{referencePlanes} unnamed reference planes clutter the model.",
                    ["recommendedAction"] = "Name the reference planes you keep and delete the stray ones.",
                }));

        var ordered = findings.OrderBy(item => item.Rank).Select(item => (JsonNode?)item.Finding).ToArray();
        var findingsArray = new JsonArray(ordered);
        var grade = data["scorecard"] is JsonObject scorecardNode ? scorecardNode["grade"] : null;
        var score = data["scorecard"] is JsonObject scorecardNode2 ? scorecardNode2["score"] : null;

        return new JsonObject
        {
            ["grade"] = grade?.DeepClone(),
            ["score"] = score?.DeepClone(),
            ["findingCount"] = findingsArray.Count,
            ["findings"] = findingsArray,
            ["summary"] = findingsArray.Count == 0
                ? $"Model health {grade} ({score}/100) - no flagged issues."
                : $"Model health {grade} ({score}/100) - {findingsArray.Count} issue(s) to triage, most severe first.",
            ["keyMetrics"] = new JsonObject
            {
                ["warnings"] = data["warnings"] is JsonObject warnings ? warnings["total"]?.DeepClone() : null,
                ["warningsPerThousandElements"] = data["warnings"] is JsonObject warnings2
                    ? warnings2["perThousandElements"]?.DeepClone()
                    : null,
                ["elements"] = data["elements"] is JsonObject elements ? elements["total"]?.DeepClone() : null,
                ["importedCad"] = data["imports"] is JsonObject imports ? imports["cadImported"]?.DeepClone() : null,
                ["inPlaceFamilies"] = data["families"] is JsonObject families ? families["inPlace"]?.DeepClone() : null,
                ["viewsNotOnSheet"] = data["views"] is JsonObject views ? views["notOnSheet"]?.DeepClone() : null,
            },
        };
    }

    private static CommandContext Child(CommandContext parent, JsonObject parameters) => new()
    {
        App = parent.App,
        Doc = parent.Doc,
        Parameters = parameters,
        DryRun = parent.DryRun,
        Dialogs = parent.Dialogs,
        ConfirmDeletes = parent.ConfirmDeletes,
        Scans = parent.Scans,
    };

    private static int Rank(string? severity)
        => severity is not null && SeverityRank.TryGetValue(severity, out var rank) ? rank : 9;

    private static int Int(JsonNode? node)
    {
        try
        {
            return node?.GetValue<int>() ?? 0;
        }
        catch
        {
            return 0;
        }
    }
}

/// <summary>
///     Coordination clash sweep over several element-set pairs (host vs host, or host vs a linked
///     RVT). Each pair is a <c>check_clearance</c> call; a pair that fails is recorded and the sweep
///     continues. Returns a consolidated, prioritized report.
/// </summary>
public sealed class RecipeClashReviewCommand : IRevitCommand
{
    public string Name => "recipe_clash_review";

    public bool IsReadOnly => true;

    public string RiskLevel => "read";

    public ExecutionKind Execution => ExecutionKind.ReadOnly;

    public JsonNode? Execute(CommandContext ctx)
    {
        if (ctx.Parameters["pairs"] is not JsonArray pairs || pairs.Count == 0)
            throw new RevitCommandException("bad_request", "clash_review requires a non-empty 'pairs' array.");

        var pairReports = new JsonArray();
        var offenders = new List<Offender>();
        var totalHard = 0;
        var totalClearance = 0;

        for (var i = 0; i < pairs.Count; i++)
        {
            if (pairs[i] is not JsonObject pair) continue;

            var label = pair["label"]?.GetValue<string>() ?? $"pair {i + 1}";
            var parameters = new JsonObject();
            if (pair["setA"] is JsonNode setA) parameters["setA"] = setA.DeepClone();
            if (pair["setB"] is JsonNode setB) parameters["setB"] = setB.DeepClone();
            foreach (var key in new[] { "axis", "direction", "clearanceMm", "viewId", "sampleCount", "maxResults" })
                if (pair[key] is JsonNode value) parameters[key] = value.DeepClone();

            JsonObject data;
            try
            {
                var child = new CommandContext
                {
                    App = ctx.App,
                    Doc = ctx.Doc,
                    Parameters = parameters,
                    DryRun = ctx.DryRun,
                    Dialogs = ctx.Dialogs,
                    ConfirmDeletes = ctx.ConfirmDeletes,
                    Scans = ctx.Scans,
                };
                data = new CheckClearanceCommand().Execute(child) as JsonObject
                       ?? throw new RevitCommandException("command_failed", "check_clearance returned no data.");
            }
            catch (RevitCommandException exception)
            {
                pairReports.Add(new JsonObject
                {
                    ["label"] = label,
                    ["error"] = exception.Code,
                    ["message"] = exception.Message,
                });
                continue;
            }
            catch (Exception exception)
            {
                pairReports.Add(new JsonObject
                {
                    ["label"] = label,
                    ["error"] = "failed",
                    ["message"] = exception.Message,
                });
                continue;
            }

            var hard = 0;
            var clearance = 0;
            if (data["clashes"] is JsonArray clashes)
            {
                foreach (var node in clashes)
                {
                    if (node is not JsonObject clash) continue;
                    var isHard = clash["type"]?.GetValue<string>() == "hard_clash";
                    if (isHard) hard++;
                    else clearance++;

                    var elementA = clash["elementA"] as JsonObject;
                    var elementB = clash["elementB"] as JsonObject;
                    offenders.Add(new Offender(
                        isHard,
                        Double(clash["clearanceActualMm"]),
                        new JsonObject
                        {
                            ["pair"] = label,
                            ["severity"] = isHard ? "hard_clash" : "clearance_violation",
                            ["clearanceMm"] = clash["clearanceActualMm"]?.DeepClone(),
                            ["a"] = elementA?["id"]?.DeepClone(),
                            ["aCategory"] = elementA?["category"]?.DeepClone(),
                            ["aSource"] = elementA?["source"]?.DeepClone(),
                            ["b"] = elementB?["id"]?.DeepClone(),
                            ["bCategory"] = elementB?["category"]?.DeepClone(),
                            ["bSource"] = elementB?["source"]?.DeepClone(),
                            ["bLinkId"] = elementB?["linkId"]?.DeepClone(),
                        }));
                }
            }

            totalHard += hard;
            totalClearance += clearance;
            pairReports.Add(new JsonObject
            {
                ["label"] = label,
                ["hardClashes"] = hard,
                ["clearanceWarnings"] = clearance,
                ["limited"] = data["limited"]?.GetValue<bool>() ?? false,
            });
        }

        var ordered = offenders
            .OrderBy(offender => offender.Hard ? 0 : 1)
            .ThenBy(offender => offender.Hard ? 0 : offender.Clearance)
            .Take(50)
            .Select(offender => (JsonNode?)offender.Json)
            .ToArray();

        return new JsonObject
        {
            ["summary"] = $"{totalHard} hard clash(es), {totalClearance} clearance warning(s) across {pairs.Count} pair(s).",
            ["totalHardClashes"] = totalHard,
            ["totalClearanceWarnings"] = totalClearance,
            ["offenderCount"] = offenders.Count,
            ["pairs"] = pairReports,
            ["topOffenders"] = new JsonArray(ordered),
        };
    }

    private static double Double(JsonNode? node)
    {
        try
        {
            return node?.GetValue<double>() ?? double.PositiveInfinity;
        }
        catch
        {
            return double.PositiveInfinity;
        }
    }

    private sealed record Offender(bool Hard, double Clearance, JsonObject Json);
}

/// <summary>
///     Documentation-readiness recipe: one call returns what the agent would otherwise assemble
///     from a health scan and a sheet list — empty sheets, sheets without a title block, views not
///     on sheets and the current health grade. Read-only; composes <c>get_model_health</c> and
///     <c>list_sheets</c>.
/// </summary>
public sealed class RecipeDocumentationAuditCommand : IRevitCommand
{
    public string Name => "recipe_documentation_audit";

    public bool IsReadOnly => true;

    public string RiskLevel => "read";

    public ExecutionKind Execution => ExecutionKind.ReadOnly;

    public JsonNode? Execute(CommandContext ctx)
    {
        var deep = P.BoolOr(ctx.Parameters, "deep", false);
        var health = new GetModelHealthCommand().Execute(Child(ctx, new JsonObject { ["deep"] = deep })) as JsonObject
                     ?? throw new RevitCommandException("command_failed", "get_model_health returned no data.");
        var sheetData = new ListSheetsCommand().Execute(Child(ctx, new JsonObject())) as JsonObject
                        ?? throw new RevitCommandException("command_failed", "list_sheets returned no data.");
        var sheets = sheetData["sheets"] as JsonArray ?? new JsonArray();

        var emptySheets = new JsonArray();
        var sheetsWithoutTitleBlock = new JsonArray();
        foreach (var node in sheets)
        {
            if (node is not JsonObject sheet) continue;
            if (Int(sheet["viewportCount"]) == 0) emptySheets.Add(EmptySheet(sheet));
            if (sheet["titleBlockId"] is null) sheetsWithoutTitleBlock.Add(EmptySheet(sheet));
        }

        var scorecard = health["scorecard"] as JsonObject;
        var views = health["views"] as JsonObject;
        var grade = scorecard?["grade"]?.DeepClone();
        var score = scorecard?["score"]?.DeepClone();
        var sheetCount = Int(sheetData["count"]);

        return new JsonObject
        {
            ["summary"] = $"Sheets: {sheetCount}; without viewports: {emptySheets.Count}; "
                          + $"without title block: {sheetsWithoutTitleBlock.Count}. "
                          + $"Views: {Int(views?["totalViews"])}; not on a sheet: {Int(views?["notOnSheet"])}. "
                          + $"Model health: {Grade(grade, score)}.",
            ["grade"] = grade,
            ["score"] = score,
            ["sheetCount"] = sheetCount,
            ["emptySheets"] = emptySheets,
            ["sheetsWithoutTitleBlock"] = sheetsWithoutTitleBlock,
            ["views"] = views?.DeepClone(),
            ["warnings"] = (health["warnings"] as JsonObject)?["total"]?.DeepClone(),
            ["healthFlags"] = scorecard?["flags"]?.DeepClone(),
        };
    }

    private static JsonObject EmptySheet(JsonObject sheet) => new()
    {
        ["id"] = sheet["id"]?.DeepClone(),
        ["sheetNumber"] = sheet["sheetNumber"]?.DeepClone(),
        ["name"] = sheet["name"]?.DeepClone(),
        ["viewportCount"] = sheet["viewportCount"]?.DeepClone(),
        ["titleBlockId"] = sheet["titleBlockId"]?.DeepClone(),
    };

    private static string Grade(JsonNode? grade, JsonNode? score)
    {
        try
        {
            return $"{grade?.GetValue<string>() ?? "-"} ({score?.GetValue<int>() ?? 0}/100)";
        }
        catch
        {
            return "-";
        }
    }

    private static int Int(JsonNode? node)
    {
        try
        {
            return node?.GetValue<int>() ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    private static CommandContext Child(CommandContext parent, JsonObject parameters) => new()
    {
        App = parent.App,
        Doc = parent.Doc,
        Parameters = parameters,
        DryRun = parent.DryRun,
        Dialogs = parent.Dialogs,
        ConfirmDeletes = parent.ConfirmDeletes,
        Scans = parent.Scans,
    };
}
