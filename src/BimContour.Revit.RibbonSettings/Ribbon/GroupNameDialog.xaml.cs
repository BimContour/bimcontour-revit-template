using System.Windows;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.RibbonSettings.Ribbon;

/// <summary>Asks for a custom group name.</summary>
public sealed partial class GroupNameDialog : Window
{
    /// <summary>Initializes the dialog with an optional initial name.</summary>
    public GroupNameDialog(string initialName)
    {
        InitializeComponent();
        Theme.Apply(this);

        NameBox.Text = initialName;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>The trimmed group name after the dialog was accepted.</summary>
    public string GroupName { get; private set; } = string.Empty;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "Введите название группы.", "Новая группа",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        GroupName = name;
        DialogResult = true;
    }
}
