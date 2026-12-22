using Microsoft.Extensions.Logging;

namespace BimContour.Revit.PluginInfrastructure.Diagnostics;

/// <summary>
///     Represents a service that writes unhandled <see cref="AppDomain" /> exceptions to the log.
///     Compiled into every plugin module as a shared source (src/Shared.PluginInfrastructure) — see
///     Logging.LoggingRegistration for why this cannot be a shared assembly.
/// </summary>
/// <param name="logger">The logger for unhandled exceptions.</param>
public sealed partial class AppDomainExceptionsHandler(ILogger<AppDomainExceptionsHandler> logger)
{
    /// <summary>
    ///     Subscribes to unhandled <see cref="AppDomain" /> exceptions and writes them to the log.
    /// </summary>
    public void LogExceptions()
    {
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
    {
        if (args.ExceptionObject is Exception exception)
        {
            LogDomainUnhandledException(logger, exception);
            return;
        }

        LogNonExceptionDomainUnhandledException(logger, args.IsTerminating);
    }

    [LoggerMessage(LogLevel.Critical, "An unhandled exception occurred in the application domain.")]
    private static partial void LogDomainUnhandledException(ILogger<AppDomainExceptionsHandler> logger, Exception exception);

    [LoggerMessage(LogLevel.Critical, "An unhandled object that is not an exception was thrown in the application domain. Terminating: {IsTerminating}.")]
    private static partial void LogNonExceptionDomainUnhandledException(ILogger<AppDomainExceptionsHandler> logger, bool isTerminating);
}
