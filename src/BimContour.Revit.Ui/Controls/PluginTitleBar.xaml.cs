using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BimContour.Revit.Ui.Controls;

/// <summary>
///     The shared plugin window title bar: the plugin icon and name, and the «Инструкция» button.
/// </summary>
public partial class PluginTitleBar : UserControl
{
    /// <summary>
    ///     Identifies the <see cref="Title" /> dependency property.
    /// </summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(PluginTitleBar), new PropertyMetadata(string.Empty));

    /// <summary>
    ///     Identifies the <see cref="IconSource" /> dependency property.
    /// </summary>
    public static readonly DependencyProperty IconSourceProperty = DependencyProperty.Register(
        nameof(IconSource), typeof(ImageSource), typeof(PluginTitleBar), new PropertyMetadata(null));

    /// <summary>
    ///     Identifies the <see cref="InstructionIconSource" /> dependency property.
    /// </summary>
    public static readonly DependencyProperty InstructionIconSourceProperty = DependencyProperty.Register(
        nameof(InstructionIconSource), typeof(ImageSource), typeof(PluginTitleBar), new PropertyMetadata(null));

    /// <summary>
    ///     Identifies the <see cref="InstructionCommand" /> dependency property.
    /// </summary>
    public static readonly DependencyProperty InstructionCommandProperty = DependencyProperty.Register(
        nameof(InstructionCommand), typeof(ICommand), typeof(PluginTitleBar), new PropertyMetadata(null));

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginTitleBar" /> class.
    /// </summary>
    public PluginTitleBar()
    {
        InitializeComponent();
    }

    /// <summary>
    ///     The window title shown next to the icon.
    /// </summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>
    ///     The plugin icon shown at the left of the title.
    /// </summary>
    public ImageSource? IconSource
    {
        get => (ImageSource?)GetValue(IconSourceProperty);
        set => SetValue(IconSourceProperty, value);
    }

    /// <summary>
    ///     The icon of the «Инструкция» button (the plugin's own <c>TabInstruction16.png</c>).
    /// </summary>
    public ImageSource? InstructionIconSource
    {
        get => (ImageSource?)GetValue(InstructionIconSourceProperty);
        set => SetValue(InstructionIconSourceProperty, value);
    }

    /// <summary>
    ///     The command that opens the plugin instruction.
    /// </summary>
    public ICommand? InstructionCommand
    {
        get => (ICommand?)GetValue(InstructionCommandProperty);
        set => SetValue(InstructionCommandProperty, value);
    }
}
