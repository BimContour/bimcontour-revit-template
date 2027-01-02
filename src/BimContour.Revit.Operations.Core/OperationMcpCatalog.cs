using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BimContour.Revit.Operations.Core;

/// <summary>One operation tool descriptor for the MCP tool list.</summary>
public sealed class OperationMcpTool
{
    public OperationMcpTool(string name, OperationId operationId, bool readOnly, string description, JsonObject inputSchema)
    {
        Name = name;
        OperationId = operationId;
        ReadOnly = readOnly;
        Description = description;
        InputSchema = inputSchema;
    }

    public string Name { get; }
    public OperationId OperationId { get; }
    public bool ReadOnly { get; }
    public string Description { get; }
    public JsonObject InputSchema { get; }
}

/// <summary>
///     MCP projection of explicitly exposed operations. The input schema is derived from the typed
///     operation DTO, with only the two transport fields added: <c>dryRun</c> and
///     <c>approvalToken</c>. Private registered operations never appear here.
/// </summary>
public static class OperationMcpCatalog
{
    /// <summary>Builds the tool descriptors for every explicitly exposed operation.</summary>
    public static IReadOnlyList<OperationMcpTool> Tools(OperationRegistry registry)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        var tools = new List<OperationMcpTool>();
        foreach (var registration in registry.ExposedToMcp())
            tools.Add(CreateTool(registration));
        return tools;
    }

    /// <summary>Builds one tool descriptor and its input schema.</summary>
    public static OperationMcpTool CreateTool(OperationRegistration registration)
    {
        if (registration is null) throw new ArgumentNullException(nameof(registration));
        return new OperationMcpTool(
            registration.McpToolName,
            registration.Metadata.Id,
            registration.Metadata.Kind == OperationKind.ReadOnly,
            registration.Metadata.Description,
            CreateToolInputSchema(registration));
    }

    /// <summary>Operation input schema plus the MCP-only execution controls.</summary>
    public static JsonObject CreateToolInputSchema(OperationRegistration registration)
    {
        var schema = registration.CreateInputSchema();
        var properties = schema["properties"] as JsonObject ?? new JsonObject();
        properties[OperationMcpProtocol.DryRunArgument] = new JsonObject
        {
            ["type"] = "boolean",
            ["description"] = "Run a model write in a transaction and roll it back to preview the exact effect. A successful preview returns an approvalToken."
        };
        properties[OperationMcpProtocol.ApprovalTokenArgument] = new JsonObject
        {
            ["type"] = "string",
            ["description"] = "Single-use token returned by dryRun for this exact operation input and active document."
        };
        schema["properties"] = properties;
        return schema;
    }

    /// <summary>
    ///     Reads transport fields and binds the remaining JSON object to the typed operation input.
    /// </summary>
    public static OperationValidationResult BindArguments(
        OperationRegistration registration,
        JsonElement arguments,
        out object? input,
        out bool dryRun,
        out string? approvalToken,
        out IReadOnlyList<OperationValidationIssue> issues)
    {
        if (registration is null) throw new ArgumentNullException(nameof(registration));
        input = null;
        dryRun = false;
        approvalToken = null;
        if (arguments.ValueKind != JsonValueKind.Object)
        {
            issues = new[] { new OperationValidationIssue("The tool arguments must be a JSON object.") };
            return OperationValidationResult.Failure(issues);
        }

        var filtered = new JsonObject();
        var controlIssues = new List<OperationValidationIssue>();
        foreach (var property in arguments.EnumerateObject())
        {
            if (property.NameEquals(OperationMcpProtocol.DryRunArgument) || property.Name == OperationMcpProtocol.DryRunArgument)
            {
                if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    dryRun = property.Value.GetBoolean();
                else if (property.Value.ValueKind != JsonValueKind.Null)
                    controlIssues.Add(new OperationValidationIssue("Expected a boolean.", OperationMcpProtocol.DryRunArgument));
                continue;
            }

            if (property.NameEquals(OperationMcpProtocol.ApprovalTokenArgument) || property.Name == OperationMcpProtocol.ApprovalTokenArgument)
            {
                if (property.Value.ValueKind == JsonValueKind.String) approvalToken = property.Value.GetString();
                else if (property.Value.ValueKind != JsonValueKind.Null)
                    controlIssues.Add(new OperationValidationIssue("Expected a string.", OperationMcpProtocol.ApprovalTokenArgument));
                continue;
            }

            filtered[property.Name] = JsonNode.Parse(property.Value.GetRawText());
        }

        if (controlIssues.Count > 0)
        {
            issues = controlIssues.AsReadOnly();
            return OperationValidationResult.Failure(issues);
        }

        using (var document = JsonDocument.Parse(filtered.ToJsonString()))
            return registration.Bind(document.RootElement, out input, out issues);
    }

    /// <summary>
    ///     Entry point used by the MCP executor: bind JSON, then dispatch through the same shared
    ///     policy as the ribbon and tests. Model writes are always strict-preview operations on MCP.
    /// </summary>
    public static OperationExecutionResult Invoke(
        OperationDispatcher dispatcher,
        OperationRegistry registry,
        string toolName,
        JsonElement arguments,
        bool allowWrite,
        string? requestId = null,
        string? client = null,
        string? trace = null,
        string? expectedDocumentKey = null)
    {
        if (dispatcher is null) throw new ArgumentNullException(nameof(dispatcher));
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        if (!registry.TryGetMcpTool(toolName, out var registration) || registration is null)
        {
            var missing = new OperationExecutionResult<object>(new OperationExecutionResult((OperationId)default)
            {
                Status = OperationExecutionStatus.Failed,
                Error = new OperationError(OperationErrorCodes.NotRegistered,
                    "No exposed operation tool matches '" + toolName + "'.")
            });
            return missing;
        }

        var validation = BindArguments(registration, arguments, out var input, out var dryRun, out var approvalToken, out var issues);
        if (!validation.IsValid)
        {
            return new OperationExecutionResult<object>(new OperationExecutionResult(registration.Metadata.Id)
            {
                Status = OperationExecutionStatus.Failed,
                Error = new OperationError(OperationErrorCodes.InvalidArguments,
                    "Invalid arguments for '" + registration.Metadata.Id + "': " + validation.Describe() + ".",
                    null, issues)
            });
        }

        return dispatcher.Execute(new OperationRequest(registration.Metadata.Id, input)
        {
            Source = OperationInvocationSource.Mcp,
            Preview = dryRun,
            AllowWrite = allowWrite,
            ApprovalToken = approvalToken,
            RequestId = requestId,
            Client = client,
            Trace = trace,
            ExpectedDocumentKey = expectedDocumentKey
        });
    }
}
