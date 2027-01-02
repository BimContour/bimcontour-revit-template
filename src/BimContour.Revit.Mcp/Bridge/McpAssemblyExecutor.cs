using System;
using System.Reflection;
using System.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Runs a script compiled by the stdio server (<c>send_code</c>) on the Revit thread through one
///     shared external event and hands its string result back to the bridge thread.
/// </summary>
/// <remarks>
///     The bridge never compiles code: the stdio server (a separate process) compiles the agent's body
///     against the Revit API assemblies and sends only the bytes, so no Roslyn version ever enters the
///     Revit process. The code itself has the full rights of Revit and no sandbox — the «Allow code
///     execution» setting is the only gate.
/// </remarks>
public sealed class McpAssemblyExecutor : IDisposable
{
    private readonly AssemblyEventHandler _handler;
    private readonly ExternalEvent _externalEvent;
    private readonly CommandExecutionState _execution = new();
    private readonly object _gate = new();

    /// <summary>Creates the executor; must be called on the Revit thread.</summary>
    public McpAssemblyExecutor()
    {
        _handler = new AssemblyEventHandler();
        _externalEvent = ExternalEvent.Create(new AssemblyGuard(this));
    }

    /// <summary>Whether a script is still queued in Revit or running there.</summary>
    public bool IsBusy => _execution.IsBusy;

    /// <summary>Executes the compiled script and blocks the caller until Revit produces the result.</summary>
    /// <param name="assembly">The compiled assembly bytes.</param>
    /// <param name="typeName">The entry type; the stdio server always emits <c>McpScript.Script</c>.</param>
    /// <param name="methodName">The entry method; the stdio server always emits <c>Execute</c>.</param>
    /// <param name="parameters">The values passed as <c>object[] parameters</c>.</param>
    public string Invoke(byte[] assembly, string typeName, string methodName, JArray parameters)
    {
        lock (_gate)
        {
            if (!_execution.TryBegin(out var request))
                throw new InvalidOperationException(
                    McpText.Say(
                        "Предыдущий скрипт ещё выполняется в Revit: повторите запрос позже.",
                        "The previous script is still pending in Revit: retry the request later."));

            _handler.Prepare(assembly, typeName, methodName, parameters);

            try
            {
                var raised = _externalEvent.Raise();
                if (raised is ExternalEventRequest.Denied or ExternalEventRequest.TimedOut)
                    throw new InvalidOperationException(
                        McpText.Say(
                            "Revit занят: скрипт не поставлен в очередь выполнения.",
                            "Revit is busy: the script was not queued."));
            }
            catch
            {
                _execution.Complete(request);
                throw;
            }

            if (_handler.WaitForCompletion(BridgeTiming.CodeWaitMilliseconds))
            {
                _execution.Complete(request);
                return _handler.TakeResult();
            }

            switch (_execution.OnTimeout(request))
            {
                case CommandTimeoutOutcome.Completed:
                    return _handler.TakeResult();

                case CommandTimeoutOutcome.Started:
                    if (_handler.WaitForCompletion(BridgeTiming.CompletionGraceMilliseconds))
                    {
                        _execution.Complete(request);
                        return _handler.TakeResult();
                    }

                    throw Timeout();

                default:
                    throw Timeout();
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _externalEvent.Dispose();

    private static TimeoutException Timeout()
        => new(McpText.Format(
            "Скрипт не ответил за {0} мин.",
            "The script did not answer within {0} min.",
            BridgeTiming.CodeWaitMilliseconds / 60000));

    private sealed class AssemblyGuard : IExternalEventHandler
    {
        private readonly McpAssemblyExecutor _owner;

        public AssemblyGuard(McpAssemblyExecutor owner)
        {
            _owner = owner;
        }

        public void Execute(UIApplication application)
        {
            if (!_owner._execution.TryStartExecution()) return;

            try
            {
                using var busy = Ui.Progress.BusyProgress.Begin(application);
                _owner._handler.Execute(application);
            }
            finally
            {
                _owner._execution.FinishExecution();
            }
        }

        public string GetName() => nameof(AssemblyEventHandler);
    }
}

/// <summary>The Revit-side part of <see cref="McpAssemblyExecutor" />.</summary>
public sealed class AssemblyEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
{
    private Autodesk.Revit.DB.Document? _target;
    private readonly ManualResetEventSlim _completed = new(false);

    private byte[]? _assembly;
    private string _typeName = string.Empty;
    private string _methodName = string.Empty;
    private JArray _parameters = new();
    private string _result = string.Empty;
    private Exception? _error;

    /// <summary>Stores the work item for the next <see cref="Execute" /> call.</summary>
    public void Prepare(byte[] assembly, string typeName, string methodName, JArray parameters)
    {
        _target = DocumentTarget.Current;
        _completed.Reset();
        _assembly = assembly;
        _typeName = typeName;
        _methodName = methodName;
        _parameters = parameters;
        _result = string.Empty;
        _error = null;
    }

    /// <inheritdoc />
    public void Execute(UIApplication application)
    {
        try
        {
            DocumentTarget.Verify(_target, application);
            _result = Run(application);
        }
        catch (Exception exception)
        {
            _error = exception;
        }
        finally
        {
            _completed.Set();
        }
    }

    private string Run(UIApplication application)
    {
        var document = application.ActiveUIDocument?.Document
                       ?? throw new InvalidOperationException(
                           McpText.Say(
                               "Нет активного документа Revit.",
                               "No active Revit document."));

        var assembly = Assembly.Load(_assembly!);
        var type = assembly.GetType(_typeName, throwOnError: true)
                   ?? throw new InvalidOperationException($"Type '{_typeName}' was not found in the script.");
        var method = type.GetMethod(_methodName, BindingFlags.Public | BindingFlags.Static)
                     ?? throw new MissingMethodException(type.FullName, _methodName);

        var parameters = _parameters.ToObject<object[]>() ?? Array.Empty<object>();
        var result = method.Invoke(null, new object[] { document, parameters });
        return result?.ToString() ?? string.Empty;
    }

    /// <summary>The script result; an exception thrown by the script surfaces as an invocation error.</summary>
    public string TakeResult()
    {
        if (_error is not null)
            throw new InvalidOperationException(
                McpText.Format(
                    "Скрипт завершился ошибкой: {0}",
                    "The script failed: {0}",
                    _error.GetBaseException().Message),
                _error);

        return _result;
    }

    /// <inheritdoc />
    public bool WaitForCompletion(int timeoutMilliseconds = 10000) => _completed.Wait(timeoutMilliseconds);

    /// <inheritdoc />
    public string GetName() => nameof(AssemblyEventHandler);
}
