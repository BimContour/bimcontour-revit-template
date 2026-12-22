namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Thrown when the previous request of the same command is still queued (or running) in Revit.
///     The bridge turns it into a busy error, so the agent retries instead of silently overwriting the
///     pending request's parameters.
/// </summary>
public sealed class McpCommandBusyException : Exception
{
    /// <summary>Creates the error for the given bridge command.</summary>
    /// <param name="commandName">The bridge tool name, such as <c>delete_element</c>.</param>
    /// <param name="message">An explicit text, used when the cause is not a pending request; the default explains the pending one.</param>
    public McpCommandBusyException(string commandName, string? message = null)
        : base(message ?? MessageFor(commandName))
    {
        CommandName = commandName ?? string.Empty;
    }

    /// <summary>The user-facing text, shared with the bridge's pre-check.</summary>
    /// <param name="commandName">The bridge tool name whose request is still pending.</param>
    public static string MessageFor(string commandName)
        => McpText.Format(
            "Предыдущий вызов команды «{0}» ещё не выполнен в Revit: повторите запрос позже.",
            "The previous call of '{0}' is still pending in Revit: retry the request later.",
            commandName);

    /// <summary>The bridge tool name whose request is still pending.</summary>
    public string CommandName { get; }
}
