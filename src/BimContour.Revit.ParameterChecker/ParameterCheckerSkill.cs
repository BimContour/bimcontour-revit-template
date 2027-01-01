using System.Globalization;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.ParameterChecker.Core;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ParameterChecker;

/// <summary>
///     Read-only MCP skill discovered by the optional MCP module. It uses the same persisted rules,
///     evaluator and Core engine as the ribbon window. The MCP client sees it only after the user
///     enables this skill explicitly in the MCP window.
/// </summary>
public sealed class ParameterCheckerSkill : IBimContourSkill, IBimContourSkillWithArguments
{
    /// <inheritdoc />
    public string Id => "parameter_checker.check";

    /// <inheritdoc />
    public string Plugin => BimContourSkillContext.Text("Проверка параметров", "Parameter checker");

    /// <inheritdoc />
    public string Name => BimContourSkillContext.Text("Проверить параметры элементов", "Check element parameters");

    /// <inheritdoc />
    public string Description => BimContourSkillContext.Text(
        "Только чтение: проверить параметры элементов по сохранённым правилам модуля ParameterChecker. Без elementIds проверяет текущее выделение в Revit; можно передать массив положительных ID элементов. Возвращает сводку и список нарушений: отсутствующий обязательный параметр, пустое значение или настроенная заглушка. Модель не изменяется.",
        "Read-only: check element parameters against the saved ParameterChecker rules. Without elementIds it checks the current Revit selection; pass an array of positive element ids to check those elements instead. Returns a summary and issues for missing required parameters, empty values or configured placeholders. The model is never modified.");

    /// <inheritdoc />
    public bool IsReadOnly => true;

    /// <inheritdoc />
    public IReadOnlyList<BimContourSkillArgument> Arguments => new[]
    {
        new BimContourSkillArgument(
            "elementIds",
            BimContourSkillContext.Text(
                "Необязательный массив положительных ID элементов. Если не указан, проверяется текущее выделение Revit.",
                "Optional array of positive element ids. When omitted, the current Revit selection is checked."),
            required: false,
            isArray: true)
    };

    /// <inheritdoc />
    public object Execute(UIApplication application, BimContourSkillArguments arguments)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));
        if (arguments is null) throw new ArgumentNullException(nameof(arguments));

        var uiDocument = application.ActiveUIDocument;
        var document = uiDocument?.Document;
        if (uiDocument is null || document is null) throw new InvalidOperationException(Text(
            "Нет активного документа. Откройте модель и повторите запрос.",
            "There is no active document. Open a model and retry."));

        IReadOnlyList<ElementId> ids;
        if (arguments.TryGet("elementIds", out var values))
        {
            var parsed = new List<ElementId>();
            var seen = new HashSet<long>();
            foreach (var text in values)
            {
                if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value <= 0)
                    throw new InvalidOperationException(Text(
                        "elementIds должен содержать только положительные целые ID элементов.",
                        "elementIds must contain only positive integer element ids."));
                if (!seen.Add(value)) continue;
                try
                {
                    parsed.Add(RevitIdCompat.FromInt64(value));
                }
                catch (ArgumentOutOfRangeException)
                {
                    throw new InvalidOperationException(Text(
                        "ID " + value.ToString(CultureInfo.InvariantCulture) + " не поддерживается этой версией Revit.",
                        "Element id " + value.ToString(CultureInfo.InvariantCulture) + " is not supported by this Revit version."));
                }
            }

            ids = parsed;
        }
        else
        {
            ids = uiDocument.Selection.GetElementIds().ToList();
            if (ids.Count == 0)
                throw new InvalidOperationException(Text(
                    "В Revit ничего не выделено. Выделите элементы или передайте elementIds.",
                    "Nothing is selected in Revit. Select elements or pass elementIds."));
        }

        var settings = Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        var rules = ParameterCheckRules.FromText(settings.RequiredParameters, settings.PlaceholderValues);
        if (rules.RequiredParameters.Count == 0 && rules.PlaceholderValues.Count == 0)
            throw new InvalidOperationException(Text(
                "В настройках ParameterChecker нет ни одного правила. Добавьте обязательный параметр или заглушку в окне модуля.",
                "ParameterChecker has no configured rules. Add a required parameter or placeholder in the module window."));

        var run = ParameterCheckEvaluator.Check(document, ids, rules);
        var report = run.Report;
        return new
        {
            ok = report.IsClean && run.MissingElementIds.Count == 0,
            readOnly = true,
            document = run.DocumentTitle,
            summary = new
            {
                elementsChecked = report.ElementsChecked,
                issuesFound = report.IssuesFound,
                missingParameters = report.MissingCount,
                emptyValues = report.EmptyCount,
                placeholders = report.PlaceholderCount,
                missingElementIds = run.MissingElementIds
            },
            issues = report.Issues.Select(issue => new
            {
                elementId = issue.Element.Id,
                uniqueId = issue.Element.UniqueId,
                element = issue.Element.Label,
                category = issue.Element.Category,
                parameter = issue.ParameterName,
                kind = issue.Kind.ToString().ToLowerInvariant(),
                issue = LocalizeIssue(issue.Kind),
                value = string.IsNullOrWhiteSpace(issue.Value) ? null : issue.Value
            }).ToList()
        };
    }

    private static string Text(string russian, string english) => BimContourSkillContext.Text(russian, english);

    private static string LocalizeIssue(ParameterIssueKind kind) => kind switch
    {
        ParameterIssueKind.Missing => Text("Отсутствует", "Missing"),
        ParameterIssueKind.Empty => Text("Пустое значение", "Empty value"),
        _ => Text("Заглушка", "Placeholder")
    };
}
