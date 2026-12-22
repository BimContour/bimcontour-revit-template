using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     The impact estimate of a request: what the command is about to change, derived from the
///     arguments the agent sent. It is returned by a dry run instead of executing.
/// </summary>
/// <remarks>
///     The estimate is deliberately derived from the request only — it does not run the command or
///     resolve elements in Revit, so it is cheap enough to show before every modification. A command
///     that cannot estimate its impact falls back to its localized name.
/// </remarks>
public static class CommandPreview
{
    /// <summary>Describes the effect of a request in the session language.</summary>
    /// <param name="commandName">The tool name.</param>
    /// <param name="arguments">The request arguments.</param>
    /// <param name="isRussian">Whether Revit runs with the Russian interface.</param>
    public static string Describe(string commandName, JObject? arguments, bool isRussian)
    {
        if (commandName is null) throw new ArgumentNullException(nameof(commandName));

        if (McpToolCatalog.TryGet(commandName, out var definition)
            && definition is { ReadOnly: true })
            return Say("Только чтение: модель и вид не меняются.", "Read-only: the model and the view stay unchanged.", isRussian);

        switch (commandName)
        {
            case "delete_element":
                return Counted("Удалить элементов: {0}.", "Elements to delete: {0}.", CountArray(arguments, "elementIds"), isRussian);

            case "create_point_based_element":
                return Counted("Создать точечных элементов: {0}.", "Point-based elements to create: {0}.", CountArray(arguments, "data"), isRussian);

            case "create_line_based_element":
                return Counted("Создать линейных элементов: {0}.", "Line-based elements to create: {0}.", CountArray(arguments, "data"), isRussian);

            case "create_surface_based_element":
                return Counted("Создать элементов по поверхности: {0}.", "Surface-based elements to create: {0}.", CountArray(arguments, "data"), isRussian);

            case "create_level":
                return Counted("Создать уровней: {0}.", "Levels to create: {0}.", CountArray(arguments, "data"), isRussian);

            case "create_room":
                return Counted("Создать помещений: {0}.", "Rooms to create: {0}.", CountArray(arguments, "data"), isRussian);

            case "create_dimensions":
                return Counted("Создать размеров: {0}.", "Dimensions to create: {0}.", CountArray(arguments, "dimensions"), isRussian);

            case "create_grid":
                return Say(
                    "Создать оси по параметрам запроса; модель изменится.",
                    "Create a grid from the request parameters; the model will change.",
                    isRussian);

            case "create_structural_framing_system":
                return Say(
                    "Создать систему несущих балок по параметрам запроса; модель изменится.",
                    "Create a structural framing system from the request parameters; the model will change.",
                    isRussian);

            case "operate_element":
                {
                    // This command wraps its payload into the data object, like the other ported tools.
                    var data = arguments?["data"] as JObject;
                    var action = Text(data, "action");
                    var count = CountArray(data, "elementIds");
                    return string.IsNullOrWhiteSpace(action)
                        ? Say("Операция с элементами; вид или модель изменятся.", "Operate on elements; the model or the view will change.", isRussian)
                        : string.Format(
                            CultureInfo.InvariantCulture,
                            Say("Операция «{0}» над элементами: {1}.", "Operation '{0}' on elements: {1}.", isRussian),
                            action,
                            count);
                }

            case "color_splash":
                {
                    var category = Text(arguments, "categoryName");
                    var parameter = Text(arguments, "parameterName");
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        Say(
                            "Раскрасить категорию «{0}» по параметру «{1}». Изменятся переопределения вида.",
                            "Color category '{0}' by parameter '{1}'. View overrides will change.",
                            isRussian),
                        category,
                        parameter);
                }

            case "tag_walls":
                return Say(
                    "Промаркировать стены активного вида.",
                    "Tag the walls of the active view.",
                    isRussian);

            case "tag_rooms":
                {
                    var count = CountArray(arguments, "roomIds");
                    return count > 0
                        ? Counted("Промаркировать помещений: {0}.", "Rooms to tag: {0}.", count, isRussian)
                        : Say("Промаркировать все помещения активного вида.", "Tag every room of the active view.", isRussian);
                }

            case "say_hello":
                return Say("Показать диалог; модель не меняется.", "Show a dialog; the model stays unchanged.", isRussian);

            default:
                return McpToolCatalog.Describe(commandName, isRussian);
        }
    }

    private static string Counted(string russian, string english, int count, bool isRussian)
        => string.Format(CultureInfo.InvariantCulture, Say(russian, english, isRussian), count);

    private static string Say(string russian, string english, bool isRussian)
        => isRussian ? russian : english;

    private static int CountArray(JObject? arguments, string property)
    {
        var token = arguments?[property];
        if (token is null || token.Type == JTokenType.Null) return 0;

        return token is JArray array ? array.Count : 1;
    }

    private static string Text(JObject? arguments, string property)
        => arguments?[property]?.Value<string>()?.Trim()
           ?? arguments?[property]?.ToString().Trim()
           ?? string.Empty;
}
