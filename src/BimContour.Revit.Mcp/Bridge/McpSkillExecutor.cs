using System;
using System.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Runs a plugin skill on the Revit thread through one shared external event and hands its result
///     back to the bridge thread. Skills are resolved per call, so one event serves every module.
/// </summary>
/// <remarks>
///     One skill runs at a time (the bridge serializes calls anyway), and a skill whose wait expired
///     before Revit started it is skipped by the event guard: the module code never runs after the
///     agent has already received a timeout.
/// </remarks>
public sealed class McpSkillExecutor : IDisposable
{
    private readonly McpSkillEventHandler _handler;
    private readonly ExternalEvent _externalEvent;
    private readonly CommandExecutionState _execution = new();
    private readonly object _gate = new();

    /// <summary>Creates the executor; must be called on the Revit thread.</summary>
    public McpSkillExecutor()
    {
        _handler = new McpSkillEventHandler();
        _externalEvent = ExternalEvent.Create(new SkillGuard(this));
    }

    /// <summary>Whether a skill is still queued in Revit or running there.</summary>
    public bool IsBusy => _execution.IsBusy;

    /// <summary>Executes the skill and blocks the caller until Revit produces the result.</summary>
    /// <param name="skill">The skill to run.</param>
    /// <param name="arguments">The normalized tool arguments.</param>
    public object? Invoke(IBimContourSkill skill, BimContourSkillArguments arguments)
    {
        if (skill is null) throw new ArgumentNullException(nameof(skill));

        lock (_gate)
        {
            if (!_execution.TryBegin(out var request))
                throw new InvalidOperationException(
                    McpText.Format(
                        "Предыдущий навык ещё выполняется в Revit: повторите запрос позже.",
                        "The previous skill is still pending in Revit: retry the request later."));

            _handler.Prepare(skill, arguments);

            try
            {
                var raised = _externalEvent.Raise();
                if (raised is ExternalEventRequest.Denied or ExternalEventRequest.TimedOut)
                    throw new InvalidOperationException(
                        McpText.Format(
                            "Revit занят: навык «{0}» не поставлен в очередь выполнения.",
                            "Revit is busy: the skill '{0}' was not queued.",
                            skill.Id));
            }
            catch
            {
                _execution.Complete(request);
                throw;
            }

            if (_handler.WaitForCompletion(BridgeTiming.SkillWaitMilliseconds))
            {
                _execution.Complete(request);
                return _handler.TakeResult();
            }

            switch (_execution.OnTimeout(request))
            {
                case CommandTimeoutOutcome.Completed:
                    return _handler.TakeResult();

                case CommandTimeoutOutcome.Started:
                    // The skill is running on the Revit thread; give it a short grace and report the
                    // real result instead of a false timeout.
                    if (_handler.WaitForCompletion(BridgeTiming.CompletionGraceMilliseconds))
                    {
                        _execution.Complete(request);
                        return _handler.TakeResult();
                    }

                    throw TimeoutException(skill);

                default:
                    throw TimeoutException(skill);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _externalEvent.Dispose();

    private static TimeoutException TimeoutException(IBimContourSkill skill)
        => new(McpText.Format(
            "Навык «{0}» не ответил за {1} мин.",
            "The skill '{0}' did not answer within {1} min.",
            skill.Id,
            BridgeTiming.SkillWaitMilliseconds / 60000));

    private sealed class SkillGuard : IExternalEventHandler
    {
        private readonly McpSkillExecutor _owner;

        public SkillGuard(McpSkillExecutor owner)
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

        public string GetName() => nameof(McpSkillEventHandler);
    }
}

/// <summary>
///     The Revit-side part of <see cref="McpSkillExecutor" />: runs the prepared skill inside the API
///     context and signals the waiting bridge thread.
/// </summary>
public sealed class McpSkillEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
{
    private Autodesk.Revit.DB.Document? _target;
    private readonly ManualResetEventSlim _completed = new(false);

    private IBimContourSkill? _skill;
    private BimContourSkillArguments _arguments = BimContourSkillArguments.Empty;
    private object? _result;
    private Exception? _error;

    /// <summary>Stores the work item for the next <see cref="Execute" /> call.</summary>
    public void Prepare(IBimContourSkill skill, BimContourSkillArguments arguments)
    {
        _target = DocumentTarget.Current;
        _completed.Reset();
        _skill = skill;
        _arguments = arguments;
        _result = null;
        _error = null;
    }

    /// <inheritdoc />
    public void Execute(UIApplication application)
    {
        try
        {
            if (_skill?.IsReadOnly == false) DocumentTarget.Verify(_target, application);
            _result = _skill?.Execute(application, _arguments);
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

    /// <summary>The skill result; an exception thrown by the skill surfaces as an invocation error.</summary>
    public object? TakeResult()
    {
        if (_error is not null)
            throw new InvalidOperationException(
                McpText.Format(
                    "Навык завершился ошибкой: {0}",
                    "The skill failed: {0}",
                    _error.Message),
                _error);

        return _result ?? new { };
    }

    /// <inheritdoc />
    public bool WaitForCompletion(int timeoutMilliseconds = 10000) => _completed.Wait(timeoutMilliseconds);

    /// <inheritdoc />
    public string GetName() => nameof(McpSkillEventHandler);
}
