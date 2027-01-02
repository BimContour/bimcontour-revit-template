using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BimContour.Revit.Operations.Core;

/// <summary>Input value of an operation that takes no arguments.</summary>
public sealed class NoOperationInput
{
    /// <summary>The reusable empty input instance.</summary>
    public static NoOperationInput Instance { get; } = new();
}

/// <summary>
///     A pure, typed operation. The dispatcher validates its input, checks the document and
///     permissions, wraps model writes in one transaction and reports errors consistently.
/// </summary>
/// <typeparam name="TInput">Typed input DTO.</typeparam>
/// <typeparam name="TResult">Typed result returned to direct callers.</typeparam>
public interface IOperation<TInput, TResult>
{
    /// <summary>Stable identity and description of the operation.</summary>
    OperationMetadata Metadata { get; }

    /// <summary>Validates business rules that go beyond the JSON shape.</summary>
    OperationValidationResult Validate(TInput input, OperationValidationContext context);

    /// <summary>Executes the operation. A model write runs inside a dispatcher-owned transaction.</summary>
    TResult Execute(TInput input, OperationCallContext context);
}

/// <summary>Optional read-back implemented by an operation to verify the committed model state.</summary>
public interface IVerifiableOperation<TInput, TResult>
{
    OperationVerification Verify(TInput input, TResult result, OperationCallContext context);
}

/// <summary>Registration switches that are not part of an operation's own metadata.</summary>
public sealed class OperationRegistrationOptions
{
    /// <summary>
    ///     Explicitly exposes the operation as an MCP tool. The default is private: registering an
    ///     operation for the ribbon or tests never adds it to <c>tools/list</c>.
    /// </summary>
    public bool ExposeToMcp { get; set; }
}

/// <summary>MCP naming and transport-only arguments shared by the schema and the executor.</summary>
public static class OperationMcpProtocol
{
    public const string ToolPrefix = "bim_op_";
    public const string DryRunArgument = "dryRun";
    public const string ApprovalTokenArgument = "approvalToken";

    /// <summary>Maps a stable operation id to a valid MCP tool name.</summary>
    public static string ToolName(OperationId id)
    {
        var builder = new StringBuilder(ToolPrefix, ToolPrefix.Length + id.Value.Length);
        foreach (var character in id.Value)
        {
            if (character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_') builder.Append(character);
            else builder.Append('_');
        }
        return builder.ToString();
    }
}

/// <summary>Type-erased registration kept by <see cref="OperationRegistry"/>.</summary>
public abstract class OperationRegistration
{
    /// <summary>Typed construction of a registration from an operation and exposure options.</summary>
    public static OperationRegistration Create<TInput, TResult>(
        IOperation<TInput, TResult> operation,
        OperationRegistrationOptions? options = null)
    {
        if (operation is null) throw new ArgumentNullException(nameof(operation));
        return new TypedRegistration<TInput, TResult>(operation, options?.ExposeToMcp == true);
    }

    public abstract OperationMetadata Metadata { get; }
    public abstract Type InputType { get; }
    public abstract Type ResultType { get; }
    public abstract bool ExposedToMcp { get; }

    /// <summary>The MCP tool name of this registration, whether or not it is exposed.</summary>
    public string McpToolName => OperationMcpProtocol.ToolName(Metadata.Id);

    public abstract OperationValidationResult Validate(object? input, OperationValidationContext context);
    public abstract object? Execute(object? input, OperationCallContext context);
    public abstract OperationVerification Verify(object? input, object? result, OperationCallContext context);
    public abstract OperationValidationResult Bind(
        JsonElement arguments,
        out object? input,
        out IReadOnlyList<OperationValidationIssue> issues);
    public abstract JsonNode? SerializeInput(object? input);
    public abstract JsonNode? SerializeResult(object? result);

    /// <summary>The JSON Schema of the operation input, without transport fields.</summary>
    public JsonObject CreateInputSchema() => OperationSchemaBinder.CreateSchema(InputType);

    public virtual bool SupportsPreview => false;
    public virtual object? CaptureBaseline(object? input, OperationCallContext context) => null;
    public virtual OperationChangeSet? DescribeChanges(object? input, object? baseline, object? result, OperationCallContext context) => null;
    public virtual OperationFreshness CheckFreshness(object? input, object? baseline, OperationCallContext context) => OperationFreshness.Fresh;
    public virtual bool SupportsPreflight => false;
    public virtual OperationPreflightReport? RunPreflight(object? input, OperationCallContext context) => null;
    public virtual bool SupportsExclusions => false;
    public virtual object? ExcludeTargets(object? input, IReadOnlyCollection<string> stableTargetIds) => input;
}

internal sealed class TypedRegistration<TInput, TResult> : OperationRegistration
{
    private readonly IOperation<TInput, TResult> _operation;
    private readonly bool _exposed;

    public TypedRegistration(IOperation<TInput, TResult> operation, bool exposed)
    {
        _operation = operation;
        _exposed = exposed;
    }

    public override OperationMetadata Metadata => _operation.Metadata;
    public override Type InputType => typeof(TInput);
    public override Type ResultType => typeof(TResult);
    public override bool ExposedToMcp => _exposed;

    public override OperationValidationResult Validate(object? input, OperationValidationContext context)
    {
        if (input is not TInput typed)
            return OperationValidationResult.Invalid("input", "Input must be of type " + typeof(TInput).Name + ".");

        try
        {
            return _operation.Validate(typed, context) ?? OperationValidationResult.Invalid("input", "Validation returned no result.");
        }
        catch (OperationException exception)
        {
            return OperationValidationResult.Failure(new OperationValidationIssue(exception.Message, null, exception.Code));
        }
        catch (Exception exception)
        {
            return OperationValidationResult.Failure(
                new OperationValidationIssue("Input validation failed: " + exception.Message, null, "validation_failed"));
        }
    }

    public override object? Execute(object? input, OperationCallContext context)
    {
        if (input is not TInput typed) throw new OperationException(OperationErrorCodes.InvalidArguments, "Input has the wrong type.");
        return _operation.Execute(typed, context);
    }

    public override OperationVerification Verify(object? input, object? result, OperationCallContext context)
    {
        if (_operation is not IVerifiableOperation<TInput, TResult> verifiable) return OperationVerification.NotSupported();
        if (input is not TInput typedInput) return OperationVerification.Skip("Input was not available for read-back.");
        var typedResult = result is TResult value ? value : default!;
        return verifiable.Verify(typedInput, typedResult, context);
    }

    public override OperationValidationResult Bind(
        JsonElement arguments,
        out object? input,
        out IReadOnlyList<OperationValidationIssue> issues)
    {
        var validation = OperationSchemaBinder.TryBind(arguments, typeof(TInput), out var raw, out issues);
        input = raw;
        return validation;
    }

    public override JsonNode? SerializeInput(object? input)
        => input is TInput typed ? OperationSchemaBinder.Serialize(typed, typeof(TInput)) : null;

    public override JsonNode? SerializeResult(object? result)
        => result is null ? null : OperationSchemaBinder.Serialize(result, typeof(TResult));

    private bool PreviewSupported
        => _operation is IOperationPreview<TInput, TResult>
           && (_operation is not IOperationCapabilities previewCapabilities || previewCapabilities.SupportsPreview);

    private bool PreflightSupported
        => _operation is IPreflightOperation<TInput>
           && (_operation is not IOperationCapabilities preflightCapabilities || preflightCapabilities.SupportsPreflight);

    private bool ExclusionsSupported
        => _operation is IExcludableOperation<TInput>
           && (_operation is not IOperationCapabilities exclusionCapabilities || exclusionCapabilities.SupportsExclusions);

    public override bool SupportsPreview => PreviewSupported;
    public override bool SupportsPreflight => PreflightSupported;
    public override bool SupportsExclusions => ExclusionsSupported;

    public override object? CaptureBaseline(object? input, OperationCallContext context)
    {
        if (!PreviewSupported || input is not TInput typed) throw new InvalidOperationException("Preview baseline is not supported.");
        return ((IOperationPreview<TInput, TResult>)_operation).CaptureBaseline(typed, context);
    }

    public override OperationChangeSet? DescribeChanges(object? input, object? baseline, object? result, OperationCallContext context)
    {
        if (!PreviewSupported || input is not TInput typed) return null;
        var typedResult = result is TResult value ? value : default!;
        return ((IOperationPreview<TInput, TResult>)_operation).DescribeChanges(typed, baseline, typedResult, context);
    }

    public override OperationFreshness CheckFreshness(object? input, object? baseline, OperationCallContext context)
    {
        if (!PreviewSupported || input is not TInput typed) return OperationFreshness.Fresh;
        return ((IOperationPreview<TInput, TResult>)_operation).CheckFreshness(typed, baseline, context);
    }

    public override OperationPreflightReport? RunPreflight(object? input, OperationCallContext context)
    {
        if (!PreflightSupported || input is not TInput typed) return null;
        return ((IPreflightOperation<TInput>)_operation).Inspect(typed, context);
    }

    public override object? ExcludeTargets(object? input, IReadOnlyCollection<string> stableTargetIds)
    {
        if (!ExclusionsSupported || input is not TInput typed) return input;
        return ((IExcludableOperation<TInput>)_operation).WithExcludedTargets(typed, stableTargetIds);
    }
}
