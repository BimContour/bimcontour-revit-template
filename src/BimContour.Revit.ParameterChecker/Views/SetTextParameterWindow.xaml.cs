using System.Windows;
using System.Windows.Controls;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.ParameterChecker.Views;

/// <summary>Small modal input dialog of the reference text-parameter operation.</summary>
public partial class SetTextParameterWindow : Window
{
    private readonly bool _russian;

    public SetTextParameterWindow(bool russian, int selectionCount)
    {
        _russian = russian;
        InitializeComponent();
        Theme.Apply(this);
        Title = T("Задать текстовый параметр", "Set text parameter");
        HeadingText.Text = Title;
        SelectionText.Text = T(
            "Выбрано элементов: " + selectionCount + ". Операция изменит только доступные для записи строковые параметры.",
            "Selected elements: " + selectionCount + ". Only writable text parameters will be changed.");
        ParameterLabel.Text = T("Имя параметра", "Parameter name");
        ValueLabel.Text = T("Новое значение", "New value");
        HintText.Text = T(
            "Для параметра Mark используется встроенный параметр марки. Пустая строка очищает значение. Неподходящие элементы будут пропущены.",
            "Mark resolves to the built-in mark parameter. An empty value clears the parameter. Unsupported elements are skipped.");
        CancelButton.Content = T("Отмена", "Cancel");
        ApplyButton.Content = T("Применить", "Apply");
        PolicyLabel.Text = T("Если элемент нельзя изменить", "When an element cannot be edited");
        PolicyBox.Items.Add(new ComboBoxItem { Content = T("Отменить всю операцию", "Abort the whole operation"), Tag = "abort" });
        PolicyBox.Items.Add(new ComboBoxItem { Content = T("Пропустить заблокированные элементы", "Skip blocked elements"), Tag = "skip" });
        PolicyBox.Items.Add(new ComboBoxItem { Content = T("Показать для проверки", "Review before applying"), Tag = "review" });
        PolicyBox.SelectedIndex = 0;
        Loaded += (_, _) =>
        {
            ParameterBox.Focus();
            ParameterBox.SelectAll();
        };
    }

    public string ParameterName { get; private set; } = string.Empty;

    public string ParameterValue { get; private set; } = string.Empty;

    public string ConflictPolicy { get; private set; } = "abort";

    private void OnApplyClicked(object sender, RoutedEventArgs e)
    {
        var name = ParameterBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ValidationText.Text = T("Укажите имя параметра.", "Enter a parameter name.");
            ValidationText.Visibility = System.Windows.Visibility.Visible;
            ParameterBox.Focus();
            return;
        }

        ParameterName = name;
        ParameterValue = ValueBox.Text ?? string.Empty;
        ConflictPolicy = (PolicyBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "abort";
        DialogResult = true;
    }

    private void OnParameterChanged(object sender, TextChangedEventArgs e)
    {
        if (ValidationText is not null) ValidationText.Visibility = System.Windows.Visibility.Collapsed;
    }

    private string T(string russian, string english) => _russian ? russian : english;
}
