using BimContour.Revit.ParameterChecker.Core;

namespace BimContour.Revit.ParameterChecker;

/// <summary>All user-visible strings of the module in the two supported Revit UI languages.</summary>
public sealed class ParameterCheckerText
{
    private readonly bool _russian;

    public ParameterCheckerText(bool russian)
    {
        _russian = russian;
    }

    private string T(string russian, string english) => _russian ? russian : english;

    public string WindowTitle => T("Проверка параметров", "Parameter checker");
    public string Help => T("Инструкция", "Help");
    public string TabResults => T("Результаты", "Results");
    public string TabSettings => T("Настройки", "Settings");
    public string ReadOnlyNotice => T("Проверка только читает открытый документ и не изменяет модель.",
        "The check only reads the active document and never modifies the model.");
    public string CheckSelectionButton => T("Проверить выделение", "Check selection");
    public string CheckingSelection => T("Проверка выделенных элементов…", "Checking the selected elements…");
    public string SelectInRevitButton => T("Выделить в Revit", "Select in Revit");
    public string HelpToolTip => T("Открыть справку по модулю", "Open the module help");

    public string ColumnCategory => T("Категория", "Category");
    public string ColumnElement => T("Элемент", "Element");
    public string ColumnElementId => T("ID элемента", "Element ID");
    public string ColumnParameter => T("Параметр", "Parameter");
    public string ColumnIssue => T("Нарушение", "Issue");
    public string ColumnValue => T("Значение", "Value");

    public string IssueMissing => T("Отсутствует", "Missing");
    public string IssueEmpty => T("Пустое значение", "Empty value");
    public string IssuePlaceholder => T("Заглушка", "Placeholder");
    public string NoValue => "—";

    public string EmptyNoRunYet => T("Выделите элементы в Revit и нажмите «Проверить выделение».",
        "Select elements in Revit and choose Check selection.");
    public string EmptyClean => T("Нарушений не найдено — все проверенные элементы соответствуют правилам.",
        "No issues found — every checked element satisfies the configured rules.");
    public string EmptyFiltered => T("Ни одна строка не соответствует фильтрам таблицы.", "No rows match the table filters.");

    public string SummaryCleanFormat => T("Проверено элементов: {0}. Нарушений не найдено.", "Checked {0} element(s): no issues found.");
    public string SummaryIssuesFormat => T("Проверено элементов: {0}. Нарушений: {1} (отсутствует: {2}, пустых: {3}, заглушек: {4}).",
        "Checked {0} element(s): {1} issue(s) — {2} missing, {3} empty, {4} placeholder(s).");

    public string NoActiveDocument => T("Откройте документ и повторите проверку.", "Open a document and run the check again.");
    public string NoSelectedElements => T("Выделите один или несколько элементов в Revit.", "Select one or more elements in Revit.");
    public string NoRulesConfigured => T("Добавьте хотя бы одно требуемое имя параметра или значение-заглушку на вкладке «Настройки».",
        "Add at least one required parameter name or placeholder value on the Settings tab.");
    public string CheckFailedFormat => T("Не удалось выполнить проверку: {0}", "The check failed: {0}");
    public string ResultsOtherDocument => T("Результаты относятся к другому документу. Запустите проверку в активном документе.",
        "These results belong to another document. Run the check in the active document.");
    public string ElementsNotFound => T("Ни один из отмеченных элементов не найден в документе.", "None of the selected rows still exists in the document.");
    public string SelectionLimitFormat => T("Выделение ограничено {0} элементами, отмечено {1}. Сузьте выбор фильтрами.",
        "Selection is limited to {0} elements, {1} were chosen. Narrow the choice with the table filters.");
    public string SelectedCountFormat => T("Выделено элементов в Revit: {0}.", "Selected {0} element(s) in Revit.");
    public string SelectFailedFormat => T("Не удалось выделить элементы: {0}", "Could not select the elements: {0}");

    public string SettingsIntro => T("Правила хранятся в файле настроек модуля и применяются одинаково к окну и к навыку MCP. Нажмите «Проверить выделение» — текущий текст настроек сохраняется автоматически.",
        "The rules are stored in the module settings file and apply equally to the window and the MCP skill. Choosing Check selection saves the current settings text automatically.");
    public string RequiredHeading => T("Обязательные параметры", "Required parameters");
    public string RequiredDescription => T("По одному имени в строке или через точку с запятой. Каждый проверенный элемент должен содержать каждый параметр с непустым значением. Имя «Mark» по умолчанию сопоставляется со встроенным параметром ALL_MODEL_MARK в любой языковой версии Revit; остальные имена сравниваются с видимым именем параметра без учёта регистра.",
        "One name per line, or separated by semicolons. Every checked element must contain each parameter with a non-empty value. The default name Mark resolves to the built-in ALL_MODEL_MARK parameter in any Revit UI language; other names match the visible parameter name case-insensitively.");
    public string PlaceholderHeading => T("Значения-заглушки", "Placeholder values");
    public string PlaceholderDescription => T("По одному значению в строке или через точку с запятой. Любой непустой параметр, значение которого совпадает с заглушкой без учёта регистра и пробелов по краям, попадает в отчёт. Пустой список отключает эту проверку.",
        "One value per line, or separated by semicolons. Any non-empty parameter whose value equals a token after trimming and ignoring case is reported. An empty list disables this check.");
    public string SaveSettingsButton => T("Сохранить настройки", "Save settings");
    public string RestoreDefaultsButton => T("Вернуть значения по умолчанию", "Restore defaults");
    public string SettingsPathFormat => T("Файл настроек: {0}", "Settings file: {0}");
    public string SettingsSaved => T("Настройки сохранены.", "Settings saved.");
    public string SettingsDefaultsRestored => T("Восстановлены значения по умолчанию и сохранены.", "Defaults restored and saved.");
    public string SettingsSaveFailedFormat => T("Не удалось сохранить настройки: {0}", "Could not save the settings: {0}");
    public string SettingsLoadFallback => T("Файл настроек не удалось прочитать; используются значения по умолчанию.",
        "The settings file could not be read; defaults are in use.");

    public string IssueText(ParameterIssueKind kind) => kind switch
    {
        ParameterIssueKind.Missing => IssueMissing,
        ParameterIssueKind.Empty => IssueEmpty,
        _ => IssuePlaceholder
    };
}
