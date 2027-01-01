using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.ParameterChecker.Core;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterChecker.ViewModels;

/// <summary>
///     Model of the ParameterChecker window. It owns the localized results table, settings editor
///     and selection action; Revit reads and selections run through <see cref="RevitTaskExecutor"/>
///     in a valid API context.
/// </summary>
public sealed partial class ParameterCheckerViewModel : PluginMainViewModelBase
{
    private const int MaxSelectInRevitCount = 10_000;

    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<ParameterCheckerViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private UIApplication? _uiApplication;
    private string? _sourceDocumentKey;
    private IReadOnlyList<ParameterCheckRow> _selectedRows = Array.Empty<ParameterCheckRow>();
    private bool _hasRun;
    private TableFilterController? _tableFilter;

    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private bool _summaryIsError;
    [ObservableProperty] private string _selectionMessage = string.Empty;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _emptyMessage = string.Empty;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _requiredParametersText = AppSettings.DefaultRequiredParameters;
    [ObservableProperty] private string _placeholderValuesText = AppSettings.DefaultPlaceholderValues;
    [ObservableProperty] private string _settingsMessage = string.Empty;
    [ObservableProperty] private bool _isSettingsError;

    public ParameterCheckerViewModel(
        JsonSettingsStore<AppSettings> store,
        RevitTaskExecutor revit,
        InstructionManager instruction,
        ILogger<ParameterCheckerViewModel> logger)
        : base(instruction)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Text = new ParameterCheckerText(ParameterCheckerPlugin.IsRussian);
        AllRows = new BulkObservableCollection<ParameterCheckRow>();
        Rows = CollectionViewSource.GetDefaultView(AllRows);
        EmptyMessage = Text.EmptyNoRunYet;
    }

    public ParameterCheckerText Text { get; }

    public BulkObservableCollection<ParameterCheckRow> AllRows { get; }

    public ICollectionView Rows { get; }

    public bool CanCheck => !IsBusy;

    public bool ShowActionRow => HasSelection || SelectionMessage.Length > 0;

    public string SettingsPathText => string.Format(
        CultureInfo.CurrentCulture,
        Text.SettingsPathFormat,
        Path.Combine(BimContourPaths.ForPlugin("ParameterChecker"), "settings.json"));

    /// <summary>Binds the window to the live application and loads the persisted rules.</summary>
    public void Initialize(UIApplication application)
    {
        _uiApplication = application ?? throw new ArgumentNullException(nameof(application));

        var settings = _store.Load();
        RequiredParametersText = settings.RequiredParameters;
        PlaceholderValuesText = settings.PlaceholderValues;
        if (_store.LastLoadFailed)
        {
            _logger.LogWarning("ParameterChecker settings could not be read ({Error}); defaults are shown.", _store.LastLoadError);
            SetSettingsMessage(Text.SettingsLoadFallback, isError: true);
        }
        else
        {
            SetSettingsMessage(string.Empty, isError: false);
        }

        var activeKey = DocumentIdentity.Key(application.ActiveUIDocument?.Document);
        if (_hasRun && !string.Equals(activeKey, _sourceDocumentKey, StringComparison.Ordinal))
            ClearResults();

        UpdateEmptyState();
    }

    /// <summary>Connects the table's header filter controller to the empty-state counter.</summary>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (_tableFilter is not null || controller is null) return;
        _tableFilter = controller;
        controller.Changed += (_, _) => _dispatcher.InvokeIfNeeded(UpdateEmptyState);
    }

    /// <summary>Checks the current selection without writing to the Revit document.</summary>
    [RelayCommand]
    private void CheckSelection()
    {
        if (IsBusy) return;
        if (!TryPersistSettings(out var settingsError))
        {
            SummaryIsError = true;
            SummaryText = settingsError;
            return;
        }

        var requiredText = RequiredParametersText;
        var placeholderText = PlaceholderValuesText;
        var application = _uiApplication;
        IsBusy = true;
        SummaryIsError = false;
        SummaryText = Text.CheckingSelection;

        _revit.Post(() =>
        {
            ParameterCheckRun? run = null;
            string? message = null;
            try
            {
                var uiDocument = application?.ActiveUIDocument;
                var document = uiDocument?.Document;
                if (uiDocument is null || document is null)
                {
                    message = Text.NoActiveDocument;
                }
                else
                {
                    var selection = uiDocument.Selection.GetElementIds();
                    if (selection.Count == 0)
                    {
                        message = Text.NoSelectedElements;
                    }
                    else
                    {
                        var rules = ParameterCheckRules.FromText(requiredText, placeholderText);
                        run = ParameterCheckEvaluator.Check(document, selection, rules);
                    }
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ParameterChecker failed to read the selection.");
                message = string.Format(CultureInfo.CurrentCulture, Text.CheckFailedFormat, exception.Message);
            }

            _dispatcher.InvokeIfNeeded(() => CompleteCheck(run, message));
        });
    }

    /// <summary>Remembers the rows chosen in the table; selection in Revit is enabled only then.</summary>
    public void SetSelectedRows(IReadOnlyList<ParameterCheckRow> rows)
    {
        _selectedRows = rows ?? Array.Empty<ParameterCheckRow>();
        HasSelection = _selectedRows.Count > 0;
        SelectionMessage = string.Empty;
    }

    /// <summary>Selects the elements behind the chosen issue rows in the active document.</summary>
    [RelayCommand]
    private void SelectInRevit()
    {
        if (_selectedRows.Count == 0 || _uiApplication is null) return;

        var application = _uiApplication;
        var rows = _selectedRows;
        var sourceKey = _sourceDocumentKey;
        _revit.Post(() =>
        {
            var message = SelectRows(application, rows, sourceKey);
            _dispatcher.InvokeIfNeeded(() => SelectionMessage = message);
        });
    }

    [RelayCommand]
    private void SaveSettings()
    {
        if (!TryPersistSettings(out var error))
        {
            SetSettingsMessage(error, isError: true);
            return;
        }

        SetSettingsMessage(Text.SettingsSaved, isError: false);
    }

    [RelayCommand]
    private void RestoreDefaultSettings()
    {
        RequiredParametersText = AppSettings.DefaultRequiredParameters;
        PlaceholderValuesText = AppSettings.DefaultPlaceholderValues;
        if (!TryPersistSettings(out var error))
        {
            SetSettingsMessage(error, isError: true);
            return;
        }

        SetSettingsMessage(Text.SettingsDefaultsRestored, isError: false);
    }

    private void CompleteCheck(ParameterCheckRun? run, string? errorMessage)
    {
        IsBusy = false;
        if (errorMessage is not null)
        {
            SummaryIsError = true;
            SummaryText = errorMessage;
            UpdateEmptyState();
            return;
        }

        if (run is null) return;

        var report = run.Report;
        var rows = report.Issues
            .Select(issue => new ParameterCheckRow(
                issue,
                Text.IssueText(issue.Kind),
                string.IsNullOrWhiteSpace(issue.Value) ? Text.NoValue : issue.Value))
            .ToList();
        AllRows.ReplaceAll(rows);
        _hasRun = true;
        _sourceDocumentKey = run.DocumentKey;
        ClearSelectionState();

        SummaryIsError = false;
        SummaryText = report.IssuesFound == 0
            ? string.Format(CultureInfo.CurrentCulture, Text.SummaryCleanFormat, report.ElementsChecked)
            : string.Format(
                CultureInfo.CurrentCulture,
                Text.SummaryIssuesFormat,
                report.ElementsChecked,
                report.IssuesFound,
                report.MissingCount,
                report.EmptyCount,
                report.PlaceholderCount);
        _logger.LogInformation(
            "ParameterChecker: checked {Elements} element(s) in '{Document}', found {Issues} issue(s).",
            report.ElementsChecked,
            run.DocumentTitle,
            report.IssuesFound);
        UpdateEmptyState();
    }

    private string SelectRows(UIApplication application, IReadOnlyList<ParameterCheckRow> rows, string? sourceKey)
    {
        try
        {
            var uiDocument = application.ActiveUIDocument;
            if (uiDocument is null) return Text.NoActiveDocument;
            if (sourceKey is null || !string.Equals(sourceKey, DocumentIdentity.Key(uiDocument.Document), StringComparison.Ordinal))
                return Text.ResultsOtherDocument;

            var distinctIds = rows.Select(row => row.ElementId).Distinct().ToList();
            if (distinctIds.Count > MaxSelectInRevitCount)
                return string.Format(CultureInfo.CurrentCulture, Text.SelectionLimitFormat, MaxSelectInRevitCount, rows.Count);

            var existing = new List<ElementId>();
            foreach (var numericId in distinctIds)
            {
                ElementId id;
                try
                {
                    id = RevitIdCompat.FromInt64(numericId);
                }
                catch (ArgumentOutOfRangeException)
                {
                    continue;
                }

                if (uiDocument.Document.GetElement(id) is not null) existing.Add(id);
            }

            if (existing.Count == 0) return Text.ElementsNotFound;

            uiDocument.Selection.SetElementIds(existing);
            uiDocument.ShowElements(existing);
            return string.Format(CultureInfo.CurrentCulture, Text.SelectedCountFormat, existing.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ParameterChecker failed to select result elements.");
            return string.Format(CultureInfo.CurrentCulture, Text.SelectFailedFormat, exception.Message);
        }
    }

    private bool TryPersistSettings(out string error)
    {
        error = string.Empty;
        var rules = ParameterCheckRules.FromText(RequiredParametersText, PlaceholderValuesText);
        if (rules.RequiredParameters.Count == 0 && rules.PlaceholderValues.Count == 0)
        {
            error = Text.NoRulesConfigured;
            return false;
        }

        try
        {
            var settings = _store.Load();
            settings.RequiredParameters = RequiredParametersText;
            settings.PlaceholderValues = PlaceholderValuesText;
            _store.Save(settings);
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ParameterChecker settings could not be saved.");
            error = string.Format(CultureInfo.CurrentCulture, Text.SettingsSaveFailedFormat, exception.Message);
            return false;
        }
    }

    private void ClearResults()
    {
        _hasRun = false;
        _sourceDocumentKey = null;
        AllRows.ReplaceAll(Array.Empty<ParameterCheckRow>());
        ClearSelectionState();
        SummaryText = string.Empty;
        SummaryIsError = false;
    }

    private void ClearSelectionState()
    {
        _selectedRows = Array.Empty<ParameterCheckRow>();
        HasSelection = false;
        SelectionMessage = string.Empty;
    }

    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;
        EmptyMessage = !_hasRun
            ? Text.EmptyNoRunYet
            : AllRows.Count == 0 ? Text.EmptyClean : Text.EmptyFiltered;
    }

    private void SetSettingsMessage(string message, bool isError)
    {
        IsSettingsError = isError;
        SettingsMessage = message;
    }

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanCheck));

    partial void OnHasSelectionChanged(bool value) => OnPropertyChanged(nameof(ShowActionRow));

    partial void OnSelectionMessageChanged(string value) => OnPropertyChanged(nameof(ShowActionRow));
}
