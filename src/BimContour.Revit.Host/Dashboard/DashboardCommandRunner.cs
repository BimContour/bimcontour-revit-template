using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>Result of resolving the command entry point of one loaded module assembly.</summary>
internal readonly struct DashboardCommandInspection
{
    private DashboardCommandInspection(Type? commandType, string? error)
    {
        CommandType = commandType;
        Error = error;
    }

    internal Type? CommandType { get; }

    /// <summary>Null when eligible; otherwise "no-command", "no-constructor" or "reflection".</summary>
    internal string? Error { get; }

    internal static DashboardCommandInspection Eligible(Type commandType) => new(commandType, null);

    internal static DashboardCommandInspection Ineligible(string error) => new(null, error);
}

/// <summary>
///     Resolves and runs one module entry point for the dashboard. Eligibility mirrors the loader:
///     the module assembly must contain a concrete <see cref="HotCommand"/> with a public parameterless
///     constructor. A module can expose several commands on its ribbon; the dashboard's single Run
///     action uses the first eligible one. Execution runs in the Revit API context supplied by the
///     dashboard external event, uses the loader's normal newest-build routing and honours
///     <see cref="IExternalCommandAvailability"/> when the command implements it.
/// </summary>
internal static class DashboardCommandRunner
{
    internal static DashboardCommandInspection Inspect(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var firstError = exception.LoaderExceptions.FirstOrDefault(candidate => candidate is not null)?.Message
                             ?? exception.Message;
            return DashboardCommandInspection.Ineligible("reflection:" + firstError);
        }
        catch (Exception exception)
        {
            return DashboardCommandInspection.Ineligible("reflection:" + exception.Message);
        }

        var commandTypes = types
            .Where(type => !type.IsAbstract && !type.IsInterface && typeof(HotCommand).IsAssignableFrom(type))
            .ToList();
        if (commandTypes.Count == 0) return DashboardCommandInspection.Ineligible("no-command");

        var commandType = commandTypes.FirstOrDefault(type => type.GetConstructor(Type.EmptyTypes) is not null);
        if (commandType is null) return DashboardCommandInspection.Ineligible("no-constructor");

        return DashboardCommandInspection.Eligible(commandType);
    }

    /// <summary>
    ///     Runs the module command. Must be called on the Revit thread inside an API context.
    /// </summary>
    /// <returns>"started", "unavailable" or "failed: message".</returns>
    internal static string Run(DashboardModuleRow row, UIApplication application)
    {
        var commandType = row.CommandType;
        if (commandType is null) return "failed: The module has no eligible command.";

        try
        {
            var instance = Activator.CreateInstance(commandType);
            if (instance is not HotCommand command)
                return "failed: The command does not derive from HotCommand.";

            if (command is IExternalCommandAvailability availability)
            {
                using var selectedCategories = new CategorySet();
                if (!availability.IsCommandAvailable(application, selectedCategories)) return "unavailable";
            }

            // Normal routing: load and run the newest dev build when one exists; otherwise run the
            // instance from the build this row describes. Commands in byte-loaded builds have no
            // location and are run directly after their module startup has already completed.
            if (!HotReloadRuntime.TryRunNewest(command, application))
                command.RunFromHotBuild(application);

            return "started";
        }
        catch (Exception exception)
        {
            return "failed: " + exception.Message;
        }
    }
}
