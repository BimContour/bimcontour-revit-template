using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>One parsed JSON-RPC request of the bridge protocol.</summary>
public sealed class JsonRpcRequest
{
    /// <summary>Creates the request.</summary>
    /// <param name="id">The request id; <see langword="null" /> for a notification.</param>
    /// <param name="hasId">Whether the request carried an id at all.</param>
    /// <param name="method">The method (tool) name.</param>
    /// <param name="parameters">The <c>params</c> object; never null.</param>
    /// <param name="authToken">The session token of the request, when the client sent one.</param>
    public JsonRpcRequest(JToken? id, bool hasId, string method, JObject parameters, string? authToken = null, string? documentId = null)
    {
        Id = id;
        HasId = hasId;
        Method = method ?? string.Empty;
        Parameters = parameters ?? new JObject();
        AuthToken = authToken;
        DocumentId = documentId;
    }

    /// <summary>The request id.</summary>
    public JToken? Id { get; }

    /// <summary>Whether the request carried an id (a notification has none and gets no response).</summary>
    public bool HasId { get; }

    /// <summary>The method (tool) name.</summary>
    public string Method { get; }

    /// <summary>The <c>params</c> object.</summary>
    public JObject Parameters { get; }

    /// <summary>The session token the request carried, when the client sent one.</summary>
    public string? AuthToken { get; }

    public string? DocumentId { get; }

    /// <summary>The id as the request-log text.</summary>
    public string RequestId => Id is null || Id.Type == JTokenType.Null ? string.Empty : Id.ToString();
}

/// <summary>A JSON-RPC error the dispatcher must return to the client.</summary>
public sealed class JsonRpcException : Exception
{
    /// <summary>Creates the error.</summary>
    /// <param name="code">The JSON-RPC error code.</param>
    /// <param name="message">The client-facing message.</param>
    public JsonRpcException(int code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>The JSON-RPC error code.</summary>
    public int Code { get; }
}

/// <summary>Builds the JSON-RPC response objects of the bridge protocol.</summary>
public static class JsonRpcCodec
{
    /// <summary>Builds a successful response.</summary>
    /// <param name="id">The request id; null is serialized as JSON null.</param>
    /// <param name="result">The result payload; <see langword="null" /> becomes JSON null.</param>
    public static JObject Result(JToken? id, object? result)
    {
        var response = new JObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id ?? JValue.CreateNull()
        };

        response["result"] = result switch
        {
            null => JValue.CreateNull(),
            JToken token => token,
            _ => JToken.FromObject(result)
        };

        return response;
    }

    /// <summary>Builds an error response.</summary>
    /// <param name="id">The request id; null is serialized as JSON null.</param>
    /// <param name="code">The JSON-RPC error code.</param>
    /// <param name="message">The client-facing message.</param>
    public static JObject Error(JToken? id, int code, string message)
        => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id ?? JValue.CreateNull(),
            ["error"] = new JObject
            {
                ["code"] = code,
                ["message"] = message
            }
        };
}

/// <summary>
///     JSON-RPC 2.0 dispatch of one transport payload: a single request or a batch, notifications
///     without a response, and the error envelope of the protocol. The bridge supplies execution; this
///     type owns the wire rules, so they are covered by unit tests instead of a live Revit session.
/// </summary>
public sealed class JsonRpcDispatcher
{
    private readonly Func<JsonRpcRequest, object?> _execute;

    /// <summary>Creates the dispatcher over the given execution callback.</summary>
    /// <param name="execute">Runs one request; throw <see cref="JsonRpcException" /> for a protocol error.</param>
    public JsonRpcDispatcher(Func<JsonRpcRequest, object?> execute)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
    }

    /// <summary>Processes a payload and returns the serialized response, or null when nothing must be sent.</summary>
    /// <param name="payload">One JSON value as read from the transport.</param>
    public string? ProcessPayload(string payload)
    {
        JToken token;
        try
        {
            token = JToken.Parse(payload);
        }
        catch (JsonException)
        {
            return JsonRpcCodec.Error(null, JsonRpcErrorCodes.ParseError, "Invalid JSON.")
                .ToString(Formatting.None);
        }

        if (token is JArray batch)
        {
            var responses = new JArray();
            foreach (var item in batch)
            {
                if (item is not JObject request) continue;

                var response = ProcessRequest(request);
                if (response is not null) responses.Add(response);
            }

            return responses.Count == 0 ? null : responses.ToString(Formatting.None);
        }

        if (token is not JObject single)
            return JsonRpcCodec.Error(null, JsonRpcErrorCodes.InvalidRequest, "Invalid JSON-RPC request.")
                .ToString(Formatting.None);

        return ProcessRequest(single)?.ToString(Formatting.None);
    }

    private JObject? ProcessRequest(JObject request)
    {
        var hasId = request.ContainsKey("id");
        var id = request["id"];
        var method = request["method"]?.Value<string>() ?? string.Empty;
        var parameters = request["params"] as JObject ?? new JObject();
        var authToken = request["auth"]?.Value<string>();

        // MCP notifications carry no id; the bridge has no subscriptions, so they are ignored.
        if (!hasId) return null;

        try
        {
            var result = _execute(new JsonRpcRequest(id, hasId, method, parameters, authToken, request["documentId"]?.Value<string>()));
            return JsonRpcCodec.Result(id, result);
        }
        catch (JsonRpcException exception)
        {
            return JsonRpcCodec.Error(id, exception.Code, exception.Message);
        }
        catch (Exception exception)
        {
            return JsonRpcCodec.Error(id, JsonRpcErrorCodes.InternalError, exception.Message);
        }
    }
}
