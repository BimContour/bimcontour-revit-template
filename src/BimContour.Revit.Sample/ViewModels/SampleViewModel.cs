using System.Collections.ObjectModel;
using BimContour.Revit.Sample.Core;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Sample.ViewModels;

/// <summary>
///     Represents the data and commands of the sample window.
/// </summary>
public sealed partial class SampleViewModel : PluginMainViewModelBase
{
    private readonly ILogger<SampleViewModel> _logger;

    /// <summary>
    ///     The message displayed in the window.
    /// </summary>
    [ObservableProperty]
    private string _message = string.Empty;

    public ObservableCollection<SampleItem> Items { get; } = new ObservableCollection<SampleItem>();

    public SampleViewModel(InstructionManager instruction, ILogger<SampleViewModel> logger) : base(instruction)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Binds the view model to the active document and reloads the sample data.
    /// </summary>
    public void Initialize()
    {
        Message = new SampleText("World").Greeting();

        Items.Clear();
        Items.Add(new SampleItem("Элемент A", "Категория 1"));
        Items.Add(new SampleItem("Элемент B", "Категория 2"));
        Items.Add(new SampleItem("Элемент C", "Категория 1"));

        _logger.LogInformation("Sample data loaded: {Count} items.", Items.Count);
    }

    /// <summary>
    ///     Selects or clears the selection on every row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var item in Items)
            item.IsSelected = select;

        _logger.LogInformation("Sample rows selection changed: {IsSelected}.", select);
    }
}
