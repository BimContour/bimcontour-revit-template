using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ParameterChecker.Views;

/// <summary>One redacted history line shown in the history window.</summary>
public sealed class OperationHistoryRow
{
    public OperationHistoryRow(OperationHistoryEntry entry)
    {
        Time = entry.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        OperationId = entry.OperationId;
        Source = entry.Source;
        Outcome = entry.Outcome;
        Counts = entry.CountsKnown
            ? string.Format(CultureInfo.InvariantCulture, "C {0} / A {1} / D {2} / S {3}", entry.ChangedCount, entry.AddedCount, entry.DeletedCount, entry.SkippedCount)
            : "-";
        Verification = entry.VerificationStatus ?? "-";
        Error = entry.ErrorCode ?? "-";
        PreviewId = entry.PreviewId ?? "-";
    }

    public string Time { get; }
    public string OperationId { get; }
    public string Source { get; }
    public string Outcome { get; }
    public string Counts { get; }
    public string Verification { get; }
    public string Error { get; }
    public string PreviewId { get; }
}

/// <summary>Modeless local operation history: redacted JSONL records written by ribbon and MCP runs.</summary>
public partial class OperationHistoryWindow : PluginWindow
{
    private readonly bool _russian;
    private readonly ObservableCollection<OperationHistoryRow> _rows = new();

    public OperationHistoryWindow(bool russian)
    {
        _russian = russian;
        InitializeComponent();
        HistoryGrid.ItemsSource = _rows;
        Title = T("История операций", "Operation history");
        HistoryTitleBar.Title = Title;
        IntroText.Text = T(
            "Локальные записи запусков ribbon и MCP: идентификатор операции, время, источник, итог, счётчики, проверка и код ошибки. Исходные значения параметров и пути к моделям не сохраняются; хранятся только хэши. Записи старше 30 дней удаляются.",
            "Local ribbon and MCP run records: operation id, time, source, outcome, counts, verification and error code. Raw parameter values and model paths are not stored; only hashes are kept. Records older than 30 days are removed.");
        RefreshButton.Content = T("Обновить", "Refresh");
        TimeColumn.Header = T("Время", "Time");
        OperationColumn.Header = T("Операция", "Operation");
        SourceColumn.Header = T("Источник", "Source");
        OutcomeColumn.Header = T("Итог", "Outcome");
        CountsColumn.Header = T("Изменено / добавлено / удалено / пропущено", "Changed / added / deleted / skipped");
        VerificationColumn.Header = T("Проверка", "Verification");
        ErrorColumn.Header = T("Ошибка", "Error");
        PreviewColumn.Header = T("ID предпросмотра", "Preview id");
    }

    public void Refresh()
    {
        var entries = OperationHub.History.ReadRecent(200);
        _rows.Clear();
        foreach (var entry in entries) _rows.Add(new OperationHistoryRow(entry));
        StatusText.Text = entries.Count == 0
            ? T("Записей пока нет. Выполните операцию с ленты или через MCP.", "No records yet. Run an operation from the ribbon or MCP.")
            : string.Format(CultureInfo.CurrentCulture, T("Показано записей: {0}. Папка: {1}", "Records shown: {0}. Folder: {1}"),
                entries.Count, OperationHub.History.Directory);
    }

    protected override UiSettings LoadSettings() => new();
    protected override void SaveSettings(UiSettings settings) { }

    private void OnRefreshClicked(object sender, RoutedEventArgs e) => Refresh();

    private string T(string russian, string english) => _russian ? russian : english;
}
