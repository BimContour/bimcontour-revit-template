using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.Ui.ViewModels;

/// <summary>
///     Base for a plugin window's main view model: owns the shared «Инструкция» command.
/// </summary>
public abstract partial class PluginMainViewModelBase : ObservableObject
{
    private readonly InstructionManager _instruction;

    /// <summary>
    ///     Creates the view model with the shared instruction viewer.
    /// </summary>
    protected PluginMainViewModelBase(InstructionManager instruction)
    {
        _instruction = instruction;
    }

    /// <summary>
    ///     Opens the instruction window with the user-facing help.
    /// </summary>
    [RelayCommand]
    private void OpenInstruction() => _instruction.Open();
}
