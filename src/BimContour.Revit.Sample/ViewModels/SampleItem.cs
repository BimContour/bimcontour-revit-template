namespace BimContour.Revit.Sample.ViewModels;

/// <summary>
///     A row of the sample table.
/// </summary>
public sealed partial class SampleItem : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public string Name { get; }

    public string Category { get; }

    public SampleItem(string name, string category)
    {
        Name = name;
        Category = category;
    }
}
