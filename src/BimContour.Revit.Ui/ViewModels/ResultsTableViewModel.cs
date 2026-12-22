using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Tables;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.Ui.ViewModels;

/// <summary>
///     Base view model for a plugin's «Результаты» tab: one row per processed item and the selection
///     of the chosen rows in Revit. The table is filtered by the header filters (see
///     <see cref="TableFilterController" />); the empty state and the counter follow them. Plugins
///     supply the row type, the ids to select and the wording of the run-specific messages.
/// </summary>
public abstract partial class ResultsTableViewModel<TRow> : ObservableObject
{
    private const string NoElementsMessage = "Запуск не обработал ни одного элемента.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";
    private const string NoDocumentMessage = "Откройте документ, чтобы выделить элементы.";
    private const string NoElementsFoundMessage = "Ни один из выбранных элементов не найден в открытом документе.";

    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = string.Empty;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _selectionMessage = string.Empty;

    private readonly RevitTaskExecutor _revit;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly string _noRunMessage;
    private readonly string _otherDocumentMessage;

    private IReadOnlyList<TRow> _selectedRows = Array.Empty<TRow>();
    private UIApplication? _uiApplication;
    private string? _documentKey;
    private bool _hasRun;
    private TableFilterController? _tableFilter;

    /// <param name="revit">Runs the selection on the Revit main thread.</param>
    /// <param name="noRunMessage">The empty-state text shown before the first run.</param>
    /// <param name="otherDocumentMessage">The message shown when the results belong to another document.</param>
    protected ResultsTableViewModel(RevitTaskExecutor revit, string noRunMessage, string otherDocumentMessage)
    {
        _revit = revit;
        _noRunMessage = noRunMessage;
        _otherDocumentMessage = otherDocumentMessage;
        EmptyMessage = noRunMessage;
        Rows = CollectionViewSource.GetDefaultView(AllRows);
    }

    /// <summary>Every row of the last run, before filtering.</summary>
    public BulkObservableCollection<TRow> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table.</summary>
    public ICollectionView Rows { get; }

    /// <summary>Whether the action row is visible: a selection or an action message is present.</summary>
    public bool ShowActionRow => HasSelection || SelectionMessage.Length > 0;

    /// <summary>
    ///     The document that produced the current rows, as «PathName|Title»; null when unknown. The
    ///     main view model syncs its own key from it, so a run made after a document switch is not
    ///     reset by the next window open.
    /// </summary>
    public string? SourceDocumentKey => _documentKey;

    /// <summary>
    ///     Keeps the UI application the selection command runs against; called on every window open.
    /// </summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Wires the table's header filters: every filter change refreshes the empty state, and
    ///     <see cref="Reset" /> clears the filters.
    /// </summary>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        controller.Changed += (_, _) => _dispatcher.InvokeIfNeeded(UpdateEmptyState);
    }

    /// <summary>
    ///     Replaces the table contents with a new run's results. The filters are kept, so a repeated
    ///     run updates the table under the same filters. The source document is remembered, so the
    ///     selection command cannot hit same-numbered ids in another open document.
    /// </summary>
    protected void ShowRows(IEnumerable<TRow> rows, string? documentKey)
    {
        _hasRun = true;
        _documentKey = documentKey;

        // One Reset notification instead of one per row: a grouped view would otherwise re-layout
        // on every Add, which turns a 100k-row replacement into minutes of UI freeze and gigabytes
        // of transient allocations. A deferred refresh cannot do the same job — mutating the
        // source collection while the refresh is deferred throws on the first Add, because the
        // view must check its current position (a selected row leaves it pointing at a row).
        AllRows.ReplaceAll(rows);

        // The previous run's selection no longer refers to the rows on screen.
        ClearSelection();
        UpdateEmptyState();
    }

    /// <summary>
    ///     Remembers the rows selected in the table; the «Выделить в Revit» action is available only
    ///     while at least one row is selected. Virtual, so a plugin can capture the rows for its own
    ///     row-scoped actions (e.g. opening the code schedule of the selection).
    /// </summary>
    public virtual void SetSelectedRows(IReadOnlyList<TRow> rows)
    {
        _selectedRows = rows;
        HasSelection = rows.Count > 0;
        // The previous action's outcome referred to a different set of rows.
        SelectionMessage = string.Empty;
    }

    /// <summary>
    ///     Selects the chosen rows' elements in the active document and shows them in the active
    ///     view.
    /// </summary>
    [RelayCommand]
    private void SelectInRevit()
    {
        if (_selectedRows.Count == 0 || _uiApplication is null) return;

        // The rows are captured now: the table selection may change before Revit runs the action.
        var uiApplication = _uiApplication;
        var rows = _selectedRows;
        _revit.Post(() => SelectElements(uiApplication, rows));
    }

    private void SelectElements(UIApplication uiApplication, IReadOnlyList<TRow> rows)
    {
        try
        {
            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() => SelectionMessage = NoDocumentMessage);
                return;
            }

            var document = uiDocument.Document;
            // Ids are document-local: selecting results of another document would pick same-numbered
            // elements that have nothing to do with the run.
            if (!IsSourceDocument(document))
            {
                _dispatcher.InvokeIfNeeded(() => SelectionMessage = _otherDocumentMessage);
                return;
            }

            SelectInDocument(uiDocument, document, rows);
        }
        catch (Exception exception)
        {
            LogSelectionError(exception);
            _dispatcher.InvokeIfNeeded(() => SelectionMessage = $"Не удалось выделить элементы: {exception.Message}");
        }
    }

    /// <summary>
    ///     The largest selection that is applied to Revit in one call. A group click can mark tens
    ///     of thousands of rows; SetElementIds/ShowElements on such a set blocks the UI for
    ///     minutes and the zoom-to-fit can take Revit down natively.
    /// </summary>
    protected virtual int MaxSelectInRevitCount => 10_000;

    private void SelectInDocument(UIDocument uiDocument, Document document, IReadOnlyList<TRow> rows)
    {
        if (rows.Count > MaxSelectInRevitCount)
        {
            _dispatcher.InvokeIfNeeded(() => SelectionMessage =
                $"Выделение в Revit ограничено {MaxSelectInRevitCount} элементами, отмечено {rows.Count}. " +
                "Сузьте выбор фильтрами или группировкой.");
            return;
        }

        var ids = GetExistingElementIds(document, rows);
        if (ids.Count == 0)
        {
            _dispatcher.InvokeIfNeeded(() => SelectionMessage = NoElementsFoundMessage);
            return;
        }

        // A row may stand for many elements (a type and its instances): the id limit is checked on the
        // resolved ids as well as on the rows, or the selection would block Revit natively.
        if (ids.Count > MaxSelectInRevitCount)
        {
            _dispatcher.InvokeIfNeeded(() => SelectionMessage =
                $"Выделение в Revit ограничено {MaxSelectInRevitCount} элементами, а выбранные строки " +
                $"содержат {ids.Count}. Сузьте выбор фильтрами или группировкой.");
            return;
        }

        // The UI selection API has no Nice3point wrapper; the element lookup and id conversion
        // live in the plugin modules, which reference the fluent extensions.
        uiDocument.Selection.SetElementIds(ids);
        // Selection alone does not bring the elements into view when they are off-screen.
        uiDocument.ShowElements(ids);

        _dispatcher.InvokeIfNeeded(() => SelectionMessage = $"Выделено {ids.Count} элементов в Revit.");
    }

    /// <summary>
    ///     Clears the rows, the header filters and the selection; called when the active document
    ///     changes.
    /// </summary>
    public void Reset()
    {
        _hasRun = false;
        _documentKey = null;

        AllRows.ReplaceAll(Array.Empty<TRow>());

        OnReset();
        _tableFilter?.ClearAllFilters();

        ClearSelection();
        UpdateEmptyState();
    }

    /// <summary>
    ///     Clears the plugin's own run state (for example, a summary line); called by
    ///     <see cref="Reset" /> when the active document changes.
    /// </summary>
    protected virtual void OnReset()
    {
    }

    private void ClearSelection()
    {
        _selectedRows = Array.Empty<TRow>();
        HasSelection = false;
        SelectionMessage = string.Empty;
    }

    /// <summary>The key that identifies <paramref name="document" /> among open documents.</summary>
    protected static string? DocumentKey(Document? document) => DocumentIdentity.Key(document);

    /// <summary>
    ///     The key of the document that is active when the property is read; null when no document
    ///     is open or the UI application has not been attached yet.
    /// </summary>
    protected string? ActiveDocumentKey => DocumentKey(_uiApplication?.ActiveUIDocument?.Document);

    private bool IsSourceDocument(Document document) =>
        _documentKey is not null && string.Equals(_documentKey, DocumentKey(document), StringComparison.Ordinal);

    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;
        EmptyMessage = !_hasRun
            ? _noRunMessage
            : AllRows.Count == 0
                ? NoElementsMessage
                : NoMatchesMessage;
    }

    /// <summary>
    ///     The chosen rows' element ids that still exist in <paramref name="document" />; deleted
    ///     elements are dropped. Rows of one run may repeat the same element; plugins decide whether
    ///     the repeats are collapsed. Implemented by the plugin, which references
    ///     Nice3point.Revit.Extensions for the fluent id conversion and element lookup: the shared
    ///     toolkit cannot take that dependency because the sealing step merges it into every module
    ///     and removes it from the payload.
    /// </summary>
    protected abstract ICollection<ElementId> GetExistingElementIds(Document document, IReadOnlyList<TRow> rows);

    /// <summary>Logs a failed selection; kept in the plugin, which owns its typed logger.</summary>
    protected abstract void LogSelectionError(Exception exception);

    partial void OnHasSelectionChanged(bool value) => OnPropertyChanged(nameof(ShowActionRow));

    partial void OnSelectionMessageChanged(string value) => OnPropertyChanged(nameof(ShowActionRow));
}
