using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Win32;

namespace BimContour.Revit.Ui.Operations;

/// <summary>One review row bound to the WPF table.</summary>
public sealed class OperationReviewRow
{
    public OperationReviewRow(OperationChange change, bool canExclude)
    {
        Change = change;
        CanExclude = canExclude;
        Include = true;
    }

    public OperationChange Change { get; }
    public bool CanExclude { get; }
    public bool Include { get; set; }
    public string KindText => Change.Kind.ToString();
    public string StableId => Change.StableId;
    public string DisplayId => Change.DisplayId;
    public string Target => string.IsNullOrEmpty(Change.TargetName) ? Change.TargetType : Change.TargetType + ": " + Change.TargetName;
    public string Before => Change.Before ?? string.Empty;
    public string Proposed => Change.Proposed ?? string.Empty;
    public string Reason => Change.Reason ?? string.Empty;
}

/// <summary>
///     Modeless review screen for a rollback preview. Closing or rejecting it never commits:
///     only the explicit Approve callback can continue to the dispatcher commit with the ticket.
/// </summary>
public partial class OperationReviewWindow : PluginWindow
{
    private readonly ObservableCollection<OperationReviewRow> _rows = new();
    private readonly bool _russian;
    private OperationChangeSet? _changeSet;
    private bool _supportsExclusions;

    public OperationReviewWindow(bool russian)
    {
        _russian = russian;
        InitializeComponent();
        ChangesGrid.ItemsSource = _rows;
        ConfigureTexts();
    }

    public Action<OperationReviewRow>? LocateRequested { get; set; }
    public Action<IReadOnlyList<string>>? RecomputeRequested { get; set; }
    public Action? ApproveRequested { get; set; }

    /// <summary>Binds a fresh preview result; exclusions are allowed only for changed rows when supported.</summary>
    public void Bind(string title, OperationChangeSet? changeSet, bool supportsExclusions)
    {
        _changeSet = changeSet;
        _supportsExclusions = supportsExclusions;
        Title = title;
        ReviewTitleBar.Title = title;
        _rows.Clear();
        if (changeSet is not null)
        {
            foreach (var change in changeSet.Changes)
                _rows.Add(new OperationReviewRow(change, supportsExclusions && change.Kind == OperationChangeKind.Changed));
        }

        SummaryText.Text = changeSet is null
            ? T("Предпросмотр не содержит описания изменений.", "The preview did not describe its changes.")
            : string.Format(CultureInfo.CurrentCulture, T(
                    "Изменено: {0}   Добавлено: {1}   Удалено: {2}   Пропущено: {3}",
                    "Changed: {0}   Added: {1}   Deleted: {2}   Skipped: {3}"),
                changeSet.ChangedCount, changeSet.AddedCount, changeSet.DeletedCount, changeSet.SkippedCount);
        if (changeSet is null)
        {
            CoverageText.Text = T("Покрытие изменений: не поддерживается для этой операции.",
                "Change coverage: not supported for this operation.");
            CoverageText.Visibility = System.Windows.Visibility.Visible;
        }
        else if (changeSet.HasIncompleteCoverage)
        {
            CoverageText.Text = T("Покрытие неполное. ", "Coverage is incomplete. ")
                                + string.Join(" ", changeSet.Limitations);
            CoverageText.Visibility = System.Windows.Visibility.Visible;
        }
        else
        {
            CoverageText.Text = string.Empty;
            CoverageText.Visibility = System.Windows.Visibility.Collapsed;
        }

        IntroText.Text = supportsExclusions
            ? T("Проверьте предлагаемые изменения. Снимите флажок у изменённых элементов, чтобы исключить их, затем нажмите «Пересчитать». Закрытие окна или отказ не изменяют модель.",
                "Review the proposed changes. Clear a changed row to exclude it, then choose Recompute. Closing or rejecting the window leaves the model unchanged.")
            : T("Проверьте предлагаемые изменения. Для этой операции исключения не поддерживаются. Закрытие окна или отказ не изменяют модель.",
                "Review the proposed changes. Exclusions are not supported for this operation. Closing or rejecting the window leaves the model unchanged.");
        RecomputeButton.IsEnabled = supportsExclusions && _rows.Any(row => row.CanExclude);
        LocateButton.IsEnabled = _rows.Any(row => row.Change.Kind != OperationChangeKind.Deleted && !string.IsNullOrEmpty(row.DisplayId));
        ExportButton.IsEnabled = _rows.Count > 0;
        ApproveButton.IsEnabled = true;
        RejectButton.IsEnabled = true;
        ReviewStatusText.Text = string.Empty;
        ReviewStatusText.ToolTip = null;
    }

    /// <summary>Shows a transient status; the coordinator also uses it for stale refreshes/errors.</summary>
    public void ShowStatus(string message, bool isError = false)
    {
        ReviewStatusText.Text = message ?? string.Empty;
        ReviewStatusText.ToolTip = message;
        ReviewStatusText.Foreground = (System.Windows.Media.Brush)FindResource(
            isError ? "SystemFillColorCriticalBrush" : "TextFillColorSecondaryBrush");
    }

    /// <summary>Disables actions while a recompute or commit runs on the Revit thread.</summary>
    public void SetBusy(bool busy, string? message = null)
    {
        ApproveButton.IsEnabled = !busy;
        RejectButton.IsEnabled = !busy;
        RecomputeButton.IsEnabled = !busy && _supportsExclusions && _rows.Any(row => row.CanExclude);
        LocateButton.IsEnabled = !busy;
        ExportButton.IsEnabled = !busy && _rows.Count > 0;
        ChangesGrid.IsEnabled = !busy;
        if (message is not null) ShowStatus(message);
    }

    protected override UiSettings LoadSettings() => new();
    protected override void SaveSettings(UiSettings settings) { }

    private void ConfigureTexts()
    {
        IncludeColumn.Header = T("Вкл.", "Use");
        KindColumn.Header = T("Вид", "Kind");
        ElementIdColumn.Header = T("ID", "ID");
        TargetColumn.Header = T("Цель", "Target");
        BeforeColumn.Header = T("Было", "Before");
        ProposedColumn.Header = T("Станет", "Proposed");
        ReasonColumn.Header = T("Причина", "Reason");
        LocateButton.Content = T("Показать в Revit", "Locate in Revit");
        ExportButton.Content = T("Экспорт…", "Export…");
        RecomputeButton.Content = T("Пересчитать", "Recompute");
        RejectButton.Content = T("Отклонить", "Reject");
        ApproveButton.Content = T("Применить", "Approve");
    }

    private void OnLocateClicked(object sender, RoutedEventArgs e)
    {
        var row = ChangesGrid.SelectedItem as OperationReviewRow ?? _rows.FirstOrDefault();
        if (row is null) return;
        if (row.Change.Kind == OperationChangeKind.Deleted || string.IsNullOrEmpty(row.DisplayId))
        {
            ShowStatus(T("Элемент уже отсутствует и не может быть показан.", "The element no longer exists and cannot be located."));
            return;
        }
        LocateRequested?.Invoke(row);
    }

    private void OnExportClicked(object sender, RoutedEventArgs e)
    {
        if (_changeSet is null) return;
        try
        {
            var dialog = new SaveFileDialog
            {
                Title = T("Экспорт изменений", "Export changes"),
                Filter = "CSV (*.csv)|*.csv|JSON (*.json)|*.json",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "operation-changes"
            };
            if (dialog.ShowDialog(this) != true) return;
            var text = dialog.FilterIndex == 2
                ? OperationChangeSetExporter.ToJson(_changeSet)
                : OperationChangeSetExporter.ToCsv(_changeSet);
            File.WriteAllText(dialog.FileName, text, new UTF8Encoding(true));
            ShowStatus(T("Изменения экспортированы: ", "Changes exported: ") + dialog.FileName);
        }
        catch (Exception exception)
        {
            ShowStatus(T("Не удалось экспортировать изменения: ", "Could not export changes: ") + exception.Message, true);
        }
    }

    private void OnRecomputeClicked(object sender, RoutedEventArgs e)
    {
        var excluded = _rows.Where(row => row.CanExclude && !row.Include).Select(row => row.StableId).Distinct().ToList();
        if (excluded.Count == 0)
        {
            ShowStatus(T("Снимите флажок хотя бы у одного изменённого элемента.", "Clear at least one changed row before recomputing."), true);
            return;
        }
        if (!_supportsExclusions) return;
        SetBusy(true, T("Пересчёт предпросмотра…", "Recomputing the preview…"));
        RecomputeRequested?.Invoke(excluded);
    }

    private void OnApproveClicked(object sender, RoutedEventArgs e)
    {
        SetBusy(true, T("Применение…", "Applying…"));
        ApproveRequested?.Invoke();
    }

    private void OnRejectClicked(object sender, RoutedEventArgs e)
    {
        ReviewStatusText.Text = T("Предпросмотр отклонён; модель не изменена.", "The preview was rejected; the model was not changed.");
        Hide();
    }

    private string T(string russian, string english) => _russian ? russian : english;
}
