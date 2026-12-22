using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Logging;

namespace BimContour.Revit.PluginInfrastructure.Logging;

/// <summary>
///     Provides extension methods for <see cref="IServiceCollection" /> to add the plugin logging defaults.
///     Compiled into every plugin module as a shared source (src/Shared.PluginInfrastructure), not shared
///     as an assembly: Release sealing merges each module's own copy of Microsoft.Extensions.* /
///     Nice3point.Revit.*, so this code must bind to the module's identity.
/// </summary>
public static class LoggingRegistration
{
    /// <summary>
    ///     Adds the default logging providers to the specified <see cref="IServiceCollection" />: debug output,
    ///     a plain-text file log under the plugin's data root, and the Revit journal. The journal gets only
    ///     errors by default; modules that treat the journal as a user-facing operation log (e.g. LevelParameter
    ///     with its per-level outcome diagnostics) pass <see cref="LogLevel.Information"/> instead.
    /// </summary>
    public static IServiceCollection AddLoggingDefaults(
        this IServiceCollection services,
        ControlledApplication? controlledApplication,
        string pluginName,
        LogLevel journalMinimumLevel = LogLevel.Error)
    {
        services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Debug);
            logging.AddDebug();
            logging.AddFile(pluginName, LogLevel.Information);

            if (controlledApplication is not null)
            {
                logging.AddRevitJournal(controlledApplication);
                logging.AddFilter<RevitJournalLoggerProvider>(null, journalMinimumLevel);
            }
        });

        services.AddSingleton<AppDomainExceptionsHandler>();

        return services;
    }
}
