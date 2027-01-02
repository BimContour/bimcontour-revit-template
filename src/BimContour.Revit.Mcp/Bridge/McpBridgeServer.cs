using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using BimContour.Revit.Mcp.Core.Bridge;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     The local MCP bridge: a TCP listener on the loopback interface that speaks JSON-RPC 2.0 and
///     dispatches every request to a Revit command. AI clients connect through the small
///     <c>BimContour.Revit.Mcp.Server</c> stdio process, which translates MCP tool calls into these
///     requests.
/// </summary>
/// <remarks>
///     The listener binds <see cref="IPAddress.Loopback" /> only: the bridge executes arbitrary model
///     operations and must never be reachable from the network. Commands run one at a time (their
///     Revit external events must not interleave); modifying commands run immediately when the plugin
///     settings allow them, without a confirmation dialog.
/// </remarks>
public sealed class McpBridgeServer : IDisposable
{
    private const int MaximumScriptAssemblyBytes = 8_000_000;
    private readonly McpCommandRegistry _registry;
    private readonly ILogger<McpBridgeServer> _logger;
    private readonly Func<bool> _allowModifyingCommands;
    private readonly Func<bool> _allowCodeExecution;
    private readonly Func<string, bool> _isToolEnabled;
    private readonly Func<string, bool> _isKernelToolEnabled;
    private readonly McpAssemblyExecutor _assemblyExecutor;
    private readonly IPortedCommandInvoker? _portedCommands;
    private readonly string _sessionToken;
    private readonly object _lifecycleGate = new();
    private readonly object _executionGate = new();
    private readonly List<TcpClient> _clients = new();
    private readonly BridgeRequestLog _requestLog = new();
    private readonly JsonRpcDispatcher _dispatcher;

    private TcpListener? _listener;
    private Thread? _listenerThread;
    private volatile bool _running;
    private int _port = 8080;
    private int _clientCount;
    private bool _disposed;

    /// <summary>Creates the bridge over the given command registry.</summary>
    /// <param name="registry">Commands the bridge can execute.</param>
    /// <param name="allowModifyingCommands">Whether the user allowed modifying commands at all.</param>
    /// <param name="allowCodeExecution">Whether the user allowed arbitrary C# execution (the <c>send_code</c> tool).</param>
    /// <param name="sessionToken">The token every request must carry; published in the discovery file.</param>
    /// <param name="logger">Diagnostics sink.</param>
    /// <param name="portedCommands">
    ///     Invoker for commands of the ported kernel that have no MCP tool of their own (command packs,
    ///     the hidden spot elevation); <see langword="null" /> disables that path.
    /// </param>
    /// <param name="isToolEnabled">
    ///     The user's per-tool permission for exact MCP tool names: a disabled command is absent from
    ///     <c>list_commands</c> and cannot be executed by name. <see langword="null" /> means every
    ///     command is available.
    /// </param>
    /// <param name="isKernelToolEnabled">
    ///     The permission for a ported-kernel command addressed by its bare kernel name (accepted by
    ///     <c>invoke_command</c>, <c>preview_command</c> and <c>revit_batch</c>). Some bare names collide
    ///     with bridge commands, so this resolution must use the ported catalogue.
    /// </param>
    public McpBridgeServer(
        McpCommandRegistry registry,
        Func<bool> allowModifyingCommands,
        Func<bool> allowCodeExecution,
        string sessionToken,
        ILogger<McpBridgeServer> logger,
        IPortedCommandInvoker? portedCommands = null,
        Func<string, bool>? isToolEnabled = null,
        Func<string, bool>? isKernelToolEnabled = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _allowModifyingCommands = allowModifyingCommands ?? throw new ArgumentNullException(nameof(allowModifyingCommands));
        _allowCodeExecution = allowCodeExecution ?? throw new ArgumentNullException(nameof(allowCodeExecution));
        _isToolEnabled = isToolEnabled ?? (_ => true);
        _isKernelToolEnabled = isKernelToolEnabled ?? _isToolEnabled;
        _assemblyExecutor = new McpAssemblyExecutor();
        _portedCommands = portedCommands;
        _sessionToken = string.IsNullOrWhiteSpace(sessionToken)
            ? throw new ArgumentException("Session token must not be empty.", nameof(sessionToken))
            : sessionToken;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _dispatcher = new JsonRpcDispatcher(ExecuteRequest);
    }

    /// <summary>The token every request of the session must carry.</summary>
    public string SessionToken => _sessionToken;

    /// <summary>Raised on the thread that changed the bridge state (UI subscribers must marshal).</summary>
    public event EventHandler? StateChanged;

    /// <summary>Whether the listener is accepting connections.</summary>
    public bool IsRunning => _running;

    /// <summary>The port the listener uses; the requested one even while the bridge is stopped.</summary>
    public int Port => _port;

    /// <summary>Why the last <see cref="Start" /> failed; <see langword="null" /> after a successful start.</summary>
    public string? LastError { get; private set; }

    /// <summary>Number of connected clients.</summary>
    public int ConnectedClients => Volatile.Read(ref _clientCount);

    /// <summary>Read-only snapshot for <c>bridge_status</c> and the plugin window.</summary>
    public McpBridgeStatus GetStatus()
    {
        var commands = _registry.Commands
            .Where(command => _isToolEnabled(command.CommandName))
            .Select(command => command.CommandName)
            .ToList();

        return new McpBridgeStatus
        {
            Running = _running,
            Port = _port,
            ConnectedClients = ConnectedClients,
            CommandCount = commands.Count,
            Commands = commands,
            LastError = LastError
        };
    }

    /// <summary>The last finished requests, newest first; the plugin window shows them in its journal.</summary>
    public IReadOnlyList<BridgeRequestEntry> Requests => _requestLog.Snapshot();

    /// <summary>
    ///     Starts listening on <paramref name="port" />. Returns false when the port is busy or
    ///     invalid, with the reason in <see cref="LastError" />.
    /// </summary>
    public bool Start(int port)
    {
        lock (_lifecycleGate)
        {
            if (_running) return true;

            if (port < 1 || port > 65535)
            {
                LastError = McpText.Format(
                    "Порт {0} недопустим: укажите число от 1 до 65535.",
                    "Port {0} is invalid: enter a number from 1 to 65535.",
                    port);
                return false;
            }

            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();

                _listener = listener;
                _port = port;
                LastError = null;
                _running = true;

                _listenerThread = new Thread(ListenForClients)
                {
                    IsBackground = true,
                    Name = "BimContour MCP bridge"
                };
                _listenerThread.Start();

                _logger.LogInformation("MCP bridge started on 127.0.0.1:{Port} with {Count} commands.", port, _registry.Commands.Count);
            }
            catch (SocketException exception)
            {
                _running = false;
                _listener = null;
                LastError = McpText.Format(
                    "Порт {0} занят ({1}). Закройте другой экземпляр Revit или измените порт в настройках плагина.",
                    "Port {0} is busy ({1}). Close the other Revit instance or change the port in the plugin settings.",
                    port,
                    exception.SocketErrorCode);
                _logger.LogError(exception, "MCP bridge failed to start on port {Port}.", port);
            }
            catch (Exception exception)
            {
                _running = false;
                _listener = null;
                LastError = McpText.Format(
                    "Не удалось запустить мост на порту {0}: {1}",
                    "The bridge failed to start on port {0}: {1}",
                    port,
                    exception.Message);
                _logger.LogError(exception, "MCP bridge failed to start on port {Port}.", port);
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
            return _running;
        }
    }

    /// <summary>Stops the listener and disconnects every client.</summary>
    public void Stop()
    {
        lock (_lifecycleGate)
        {
            if (!_running) return;

            _running = false;

            try
            {
                _listener?.Stop();
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "MCP bridge listener stop failed.");
            }

            _listener = null;

            lock (_clients)
            {
                foreach (var client in _clients)
                {
                    try
                    {
                        client.Close();
                    }
                    catch (Exception)
                    {
                        // Closing an already broken connection is fine.
                    }
                }

                _clients.Clear();
            }

            try
            {
                _listenerThread?.Join(2000);
            }
            catch (Exception)
            {
                // A blocked accept is stopped by listener.Stop(); a failed join must not fail Stop.
            }

            _listenerThread = null;
            _logger.LogInformation("MCP bridge stopped.");
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _assemblyExecutor.Dispose();
    }

    private void ListenForClients()
    {
        while (_running)
        {
            TcpClient client;
            try
            {
                var listener = _listener;
                if (listener is null) return;
                client = listener.AcceptTcpClient();
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                if (!_running) return;
                continue;
            }
            catch (Exception exception)
            {
                if (!_running) return;
                _logger.LogWarning(exception, "MCP bridge accept failed.");
                continue;
            }

            try
            {
                client.NoDelay = true;
                lock (_clients)
                {
                    _clients.Add(client);
                }

                Interlocked.Increment(ref _clientCount);
                StateChanged?.Invoke(this, EventArgs.Empty);

                var thread = new Thread(state => HandleClient((TcpClient)state!))
                {
                    IsBackground = true,
                    Name = "BimContour MCP client"
                };
                thread.Start(client);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "MCP bridge failed to start a client thread.");
                try
                {
                    client.Close();
                }
                catch (Exception)
                {
                    // Ignored: the connection is already unusable.
                }
            }
        }
    }

    private void HandleClient(TcpClient client)
    {
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                var buffer = new byte[8192];
                var framer = new BridgeMessageFramer();

                while (_running)
                {
                    int read;
                    try
                    {
                        read = stream.Read(buffer, 0, buffer.Length);
                    }
                    catch (IOException)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (Exception exception)
                    {
                        _logger.LogDebug(exception, "MCP bridge read failed.");
                        break;
                    }

                    if (read <= 0) break;

                    framer.Append(buffer, read);

                    if (framer.IsOverflowed)
                    {
                        _logger.LogWarning("MCP bridge message exceeds {Max} bytes; the client is disconnected.",
                            BridgeProtocol.MaxMessageBytes);
                        WriteResponse(stream, JsonRpcCodec.Error(null, JsonRpcErrorCodes.InvalidRequest,
                            McpText.Format(
                                "Запрос больше {0} байт.",
                                "The request exceeds {0} bytes.",
                                BridgeProtocol.MaxMessageBytes)).ToString(Formatting.None));
                        break;
                    }

                    while (framer.TryDequeue(out var message))
                    {
                        if (message is null) continue;

                        var response = ProcessPayload(message);
                        if (response is not null) WriteResponse(stream, response);
                    }
                }
            }
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "MCP bridge client handling failed.");
        }
        finally
        {
            lock (_clients)
            {
                _clients.Remove(client);
            }

            Interlocked.Decrement(ref _clientCount);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void WriteResponse(NetworkStream stream, string response)
    {
        var bytes = Encoding.UTF8.GetBytes(response);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }

    private string? ProcessPayload(string payload) => _dispatcher.ProcessPayload(payload);

    private object? ExecuteRequest(JsonRpcRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Method))
            throw new JsonRpcException(JsonRpcErrorCodes.InvalidRequest, "Missing method.");

        // Any local process can reach a loopback port; the token of this session is published only in
        // the discovery file of the user's plugin data folder, so a stray process cannot drive Revit.
        if (!string.Equals(request.AuthToken, _sessionToken, StringComparison.Ordinal))
        {
            _logger.LogWarning("MCP bridge request rejected: the session token is missing or wrong.");
            Record(request.Method, request.RequestId, Stopwatch.StartNew(), BridgeRequestStatus.Error);
            throw new JsonRpcException(JsonRpcErrorCodes.Unauthorized,
                McpText.Say(
                    "Запрос отклонён: неверный токен сессии моста. Перезапустите MCP-сервер или прочитайте файл обнаружения моста.",
                    "Request rejected: the bridge session token is missing or wrong. Restart the MCP server or read the bridge discovery file."));
        }

        var started = Stopwatch.StartNew();

        try
        {
            object? result;
            try
            {
                DocumentTarget.BeginRequest(request.DocumentId);
                result = Execute(request.Method, request.Parameters, request.Id);
            }
            finally { DocumentTarget.EndRequest(); }
            Record(request.Method, request.RequestId, started, BridgeRequestStatus.Ok);
            return result;
        }
        catch (BridgeException exception)
        {
            _logger.LogWarning("MCP command {Command} failed: {Message}", request.Method, exception.Message);
            Record(
                request.Method,
                request.RequestId,
                started,
                BridgeRequestStatusMap.FromErrorCode(exception.Code),
                exception.Message);
            throw new JsonRpcException(exception.Code, exception.Message);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "MCP command {Command} threw.", request.Method);
            Record(request.Method, request.RequestId, started, BridgeRequestStatus.Error, exception.Message);
            throw new JsonRpcException(JsonRpcErrorCodes.InternalError, exception.Message);
        }
    }

    private void Record(string method, string requestId, Stopwatch started, BridgeRequestStatus status, string? message = null)
        => _requestLog.Add(new BridgeRequestEntry(
            DateTimeOffset.Now,
            requestId,
            method,
            (int)started.ElapsedMilliseconds,
            status,
            message: message));

    private object? Execute(string method, JObject parameters, JToken? id)
    {
        switch (method.ToLowerInvariant())
        {
            case "bridge_capabilities":
                return new { codeExecution = _allowCodeExecution() };
            case "bridge_status":
                var status = GetStatus();
                return new
                {
                    documentId = DocumentTarget.Id,
                    documentTitle = DocumentTarget.Title,
                    running = status.Running,
                    port = status.Port,
                    connectedClients = status.ConnectedClients,
                    commandCount = status.CommandCount,
                    commands = status.Commands,
                    lastError = status.LastError,

                    // The stdio server builds the MCP tool texts from this value: a Russian Revit
                    // session answers the agent in Russian.
                    language = _registry.IsRussian ? "ru" : "en",

                    // The client needs the API version of this session to compile scripts against the
                    // matching Revit assemblies (send_code) and to label the session in list_bridges.
                    revitVersion = typeof(Autodesk.Revit.DB.Document).Assembly.GetName().Version?.ToString(),

                    // The stdio server compiles send_code scripts against exactly these assemblies;
                    // taking the paths from the running session guarantees the API version matches.
                    apiAssemblies = new[]
                    {
                        typeof(Autodesk.Revit.DB.Document).Assembly.Location,
                        typeof(Autodesk.Revit.UI.UIApplication).Assembly.Location
                    },

                    // Commands registered by opt-in command packs are HTTP-only in the upstream
                    // server; here they are callable by name through invoke_command, so the agent
                    // learns their names from the status instead of from tools/list.
                    packCommands = _portedCommands?.PackCommandNames,

                    // The journal answers «what did the agent call and what failed» without digging
                    // into the log file; newest first, capped for the payload size.
                    requests = _requestLog.Snapshot().Take(20).Select(entry => new
                    {
                        time = entry.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                        requestId = entry.RequestId,
                        method = entry.Method,
                        durationMs = entry.DurationMilliseconds,
                        status = entry.Status.ToString().ToLowerInvariant(),
                        message = entry.Message
                    }).ToList()
                };

            case "list_commands":
                // Lower-case wire names: the MCP server and other clients read this payload as JSON
                // and expect the same camelCase convention the rest of the protocol uses. Disabled
                // tools are omitted, which also makes the stdio server refresh tools/list.
                return _registry.Descriptors()
                    .Where(descriptor => _isToolEnabled(descriptor.Name))
                    .Select(descriptor =>
                    {
                        var hasDefinition = _registry.TryGetDefinition(descriptor.Name, out var definition)
                                            && definition is not null;
                        return new
                        {
                            name = descriptor.Name,
                            description = descriptor.Description,
                            readOnly = descriptor.ReadOnly,
                            riskLevel = descriptor.RiskLevel,
                            annotations = definition?.Annotations?.ToJson(),

                            // The stdio server forwards the schema to tools/list, so the AI client sees the
                            // exact argument names, types and required flags instead of a generic object.
                            // A skill declares its arguments itself; an unknown name stays permissive.
                            inputSchema = hasDefinition
                                ? definition!.CreateInputSchema(_registry.IsRussian)
                                : McpToolCatalog.InputSchema(descriptor.Name, _registry.IsRussian)
                        };
                    })
                    .ToList();

            case "preview_command":
            case "invoke_command":
                {
                    var commandName = parameters["commandName"]?.Value<string>()
                                      ?? parameters["name"]?.Value<string>();
                    var arguments = parameters["arguments"] as JObject ?? new JObject();
                    var dryRun = method.Equals("preview_command", StringComparison.OrdinalIgnoreCase) || parameters["dryRun"]?.Value<bool>() == true;
                    var approvalToken = parameters["approvalToken"]?.Value<string>();

                    // Typed operations have their own schema and strict rollback preview policy.
                    // Route generic invocation through the same dynamic tool command instead of
                    // falling into the legacy argument-only estimate.
                    if (_registry.TryResolveOperationToolName(commandName, out var operationToolName))
                        return ExecuteRegistered(operationToolName, WithExecutionOptions(arguments, dryRun, approvalToken), id);

                    // Commands of the ported kernel (including command packs and the hidden command)
                    // keep the kernel's own dry-run, approval, read-back and audit policy.
                    if (_portedCommands is not null && _portedCommands.TryGetReadOnly(commandName, out var portedReadOnly))
                    {
                        EnsureKernelToolEnabled(commandName);
                        var definition = PortedToolCatalog.All.FirstOrDefault(tool =>
                            string.Equals(tool.Name, commandName, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(tool.KernelCommand, commandName, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(tool.Name, "revit_" + commandName, StringComparison.OrdinalIgnoreCase));
                        if (definition is not null && _registry.TryGet(definition.Name, out _))
                            return ExecuteRegistered(definition.Name, WithExecutionOptions(arguments, dryRun, approvalToken), id);

                        if (!portedReadOnly && !_allowModifyingCommands())
                            throw new BridgeException(JsonRpcErrorCodes.InternalError, "Modifying commands are disabled.");

                        if (!Monitor.TryEnter(_executionGate))
                            throw new BridgeException(JsonRpcErrorCodes.ServerBusy, "The Revit bridge is busy.");
                        try { return _portedCommands.Invoke(commandName!, arguments, dryRun, approvalToken); }
                        finally { Monitor.Exit(_executionGate); }
                    }

                    if (string.Equals(commandName, "revit_batch", StringComparison.OrdinalIgnoreCase))
                        return ExecuteRegistered(commandName, WithExecutionOptions(arguments, dryRun, approvalToken), id);

                    EnsureToolEnabled(commandName);

                    // legacy dryRun: the agent can ask what a call would change before executing it.
                    if (dryRun)
                        return BuildPreview(commandName, arguments);

                    return ExecuteRegistered(commandName, arguments, id);
                }

            case "execute_assembly":
                return ExecuteAssembly(parameters);

            default:
                return ExecuteRegistered(method, parameters, id);
        }
    }

    private static JObject WithExecutionOptions(JObject arguments, bool dryRun, string? approvalToken)
    {
        var result = (JObject)arguments.DeepClone();
        result["dryRun"] = dryRun;
        if (approvalToken is not null) result["approvalToken"] = approvalToken;
        return result;
    }

    private void EnsureToolEnabled(string? toolName)
    {
        if (string.IsNullOrWhiteSpace(toolName) || _isToolEnabled(toolName!)) return;

        throw new BridgeException(JsonRpcErrorCodes.InternalError,
            McpText.Format(
                "Инструмент «{0}» отключён в настройках плагина BimContour MCP.",
                "The tool '{0}' is disabled in the BimContour MCP plugin settings.",
                toolName));
    }

    private void EnsureKernelToolEnabled(string? kernelCommand)
    {
        if (string.IsNullOrWhiteSpace(kernelCommand) || _isKernelToolEnabled(kernelCommand!)) return;

        throw new BridgeException(JsonRpcErrorCodes.InternalError,
            McpText.Format(
                "Команда «{0}» отключена в настройках плагина BimContour MCP.",
                "The command '{0}' is disabled in the BimContour MCP plugin settings.",
                kernelCommand));
    }

    private object? ExecuteRegistered(string? commandName, JObject arguments, JToken? id)
    {
        if (!_registry.TryGet(commandName, out var command) || command is null)
            throw new BridgeException(JsonRpcErrorCodes.MethodNotFound, $"Method '{commandName}' not found.");

        EnsureToolEnabled(command.CommandName);

        // A second client must not hang on a lock while the first operation is still running: it gets
        // an immediate busy error and retries.
        if (!Monitor.TryEnter(_executionGate))
            throw new BridgeException(JsonRpcErrorCodes.ServerBusy,
                McpText.Say(
                    "Мост занят: выполняется другая команда. Повторите запрос.",
                    "The bridge is busy: another command is in progress. Retry the request."));

        try
        {
            // Validate before anything touches Revit: a typo or a missing wrapper property becomes a
            // precise «invalid arguments» error instead of a ported command failing deep inside.
            if (_registry.TryGetDefinition(command.CommandName, out var definition) && definition is not null)
            {
                var errors = ToolArgumentValidator.Validate(arguments, definition);
                if (errors.Count > 0)
                    throw new BridgeException(
                        JsonRpcErrorCodes.InvalidParams,
                        DescribeArgumentErrors(command.CommandName, errors, definition));
            }

            // A timed-out call may still have its event queued in Revit. Executing a new request then
            // would overwrite the queued request's parameters, so the agent is told to retry instead.
            if (command.IsBusy)
                throw new BridgeException(JsonRpcErrorCodes.ServerBusy,
                    McpCommandBusyException.MessageFor(command.CommandName));

            if (!command.IsReadOnly && !_allowModifyingCommands())
                throw new BridgeException(JsonRpcErrorCodes.InternalError,
                    McpText.Say(
                        "Изменяющие команды отключены в настройках плагина BimContour MCP.",
                        "Modifying commands are disabled in the BimContour MCP plugin settings."));

            // The preview_required policy is enforced by the ported kernel. A legacy command or a
            // plugin skill cannot mint or consume its rollback approval token, so it must not run
            // unapproved while that stricter policy is active.
            if (!command.IsReadOnly
                && _portedCommands?.MutationMode == Ported.MutationMode.PreviewRequired
                && command is not PortedMcpCommand
                && command is not PortedBatchCommand
                && command is not IOperationMcpCommand)
            {
                throw new BridgeException(JsonRpcErrorCodes.InternalError,
                    McpText.Say(
                        "Для этой команды нет подтверждаемого предпросмотра. В режиме preview_required используйте команду ядра revit_* с dryRun и approvalToken.",
                        "This command cannot provide rollback approval. With preview_required, use its revit_* kernel command with dryRun and approvalToken."));
            }

            var requestId = id?.Type == JTokenType.Null ? string.Empty : id?.ToString() ?? string.Empty;

            try
            {
                return command.Execute(arguments, requestId);
            }
            catch (McpCommandBusyException exception)
            {
                // Revit refused the external event (busy or shutting down): a retryable condition.
                throw new BridgeException(JsonRpcErrorCodes.ServerBusy, exception.Message);
            }
        }
        finally
        {
            Monitor.Exit(_executionGate);
        }
    }

    private object ExecuteAssembly(JObject parameters)
    {
        if (!_allowCodeExecution())
            throw new BridgeException(JsonRpcErrorCodes.InternalError,
                McpText.Say(
                    "Выполнение C#-кода отключено в настройках плагина BimContour MCP.",
                    "C# code execution is disabled in the BimContour MCP plugin settings."));

        var encoded = parameters["assembly"]?.Value<string>();
        if (string.IsNullOrWhiteSpace(encoded))
            throw new BridgeException(JsonRpcErrorCodes.InvalidParams,
                "execute_assembly requires 'assembly' (base64).");

        byte[] assembly;
        try
        {
            assembly = Convert.FromBase64String(encoded!);
        }
        catch (FormatException)
        {
            throw new BridgeException(JsonRpcErrorCodes.InvalidParams, "The 'assembly' value is not valid base64.");
        }

        if (assembly.Length == 0 || assembly.Length > MaximumScriptAssemblyBytes)
            throw new BridgeException(JsonRpcErrorCodes.InvalidParams, "The script assembly is empty or too large.");

        var typeName = parameters["type"]?.Value<string>();
        var methodName = parameters["method"]?.Value<string>();
        if (string.IsNullOrWhiteSpace(typeName) || string.IsNullOrWhiteSpace(methodName))
            throw new BridgeException(JsonRpcErrorCodes.InvalidParams,
                "execute_assembly requires 'type' and 'method'.");

        var arguments = parameters["parameters"] as JArray ?? new JArray();

        if (!Monitor.TryEnter(_executionGate))
            throw new BridgeException(JsonRpcErrorCodes.ServerBusy,
                McpText.Say(
                    "Мост занят: выполняется другая команда. Повторите запрос.",
                    "The bridge is busy: another command is in progress. Retry the request."));

        try
        {
            if (_assemblyExecutor.IsBusy)
                throw new BridgeException(JsonRpcErrorCodes.ServerBusy,
                    McpText.Say(
                        "Предыдущий скрипт ещё выполняется в Revit: повторите запрос позже.",
                        "The previous script is still pending in Revit: retry the request later."));

            try
            {
                return _assemblyExecutor.Invoke(assembly, typeName!, methodName!, arguments);
            }
            catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
            {
                throw new BridgeException(JsonRpcErrorCodes.InternalError, exception.Message);
            }
        }
        finally
        {
            Monitor.Exit(_executionGate);
        }
    }

    private object BuildPreview(string? commandName, JObject arguments)
    {
        if (!_registry.TryGet(commandName, out var command) || command is null)
            throw new BridgeException(JsonRpcErrorCodes.MethodNotFound, $"Method '{commandName}' not found.");

        if (_registry.TryGetDefinition(command.CommandName, out var definition) && definition is not null)
        {
            var errors = ToolArgumentValidator.Validate(arguments, definition);
            if (errors.Count > 0)
                throw new BridgeException(
                    JsonRpcErrorCodes.InvalidParams,
                    DescribeArgumentErrors(command.CommandName, errors, definition));
        }

        return new
        {
            command = command.CommandName,
            readOnly = command.IsReadOnly,
            willExecute = false,
            previewKind = "description",
            executed = false,
            committed = false,
            supportsRollbackPreview = command is PortedMcpCommand or PortedBatchCommand,
            preview = CommandPreview.Describe(command.CommandName, arguments, _registry.IsRussian)
        };
    }

    private static string DescribeArgumentErrors(
        string commandName,
        IReadOnlyList<ToolArgumentError> errors,
        McpToolDefinition definition)
    {
        var parts = errors.Select(error => error.Kind switch
        {
            ToolArgumentErrorKind.UnknownArgument => McpText.Format(
                "неизвестный аргумент «{0}»; допустимые: {1}",
                "unknown argument '{0}'; expected: {1}",
                error.ArgumentName,
                string.Join(", ", definition.Arguments.Select(argument => argument.Name))),
            ToolArgumentErrorKind.MissingArgument => McpText.Format(
                "обязательный аргумент «{0}» не задан",
                "required argument '{0}' is missing",
                error.ArgumentName),
            _ => McpText.Format(
                "аргумент «{0}» должен быть {1}, а пришёл {2}",
                "argument '{0}' must be {1}, got {2}",
                error.ArgumentName,
                error.Expected.ToString().ToLowerInvariant(),
                error.Actual ?? "null")
        });

        return McpText.Format(
            "Аргументы команды «{0}» неверны: {1}.",
            "Invalid arguments for '{0}': {1}.",
            commandName,
            string.Join("; ", parts));
    }

    private sealed class BridgeException : Exception
    {
        public BridgeException(int code, string message) : base(message)
        {
            Code = code;
        }

        public int Code { get; }
    }
}
