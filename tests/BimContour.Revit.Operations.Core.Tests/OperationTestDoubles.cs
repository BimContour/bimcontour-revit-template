using System.Text.Json;
using System.Text.Json.Nodes;
using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations.Core.Tests;

internal sealed class FakeSession
{
    public string Value { get; set; } = "initial";
    public int WriteCalls { get; set; }
}

internal sealed class FakeTransaction : IOperationTransaction
{
    private readonly FakeRuntime _runtime;
    private readonly FakeSession _session;
    private readonly string _previousValue;
    private readonly bool _commitSucceeds;

    public FakeTransaction(FakeRuntime runtime, bool commitSucceeds)
    {
        _runtime = runtime;
        _session = runtime.Session;
        _previousValue = _session.Value;
        _commitSucceeds = commitSucceeds;
        IsActive = true;
    }

    public bool IsActive { get; private set; }
    public string? FailureDetail => _commitSucceeds ? null : "ForcedFailure";
    public bool RolledBack { get; private set; }
    public bool CommitCalled { get; private set; }
    public string Name { get; set; } = string.Empty;

    public bool Commit()
    {
        CommitCalled = true;
        if (!_commitSucceeds)
        {
            // Revit leaves a transaction that failed to commit for the owner to roll back.
            return false;
        }
        IsActive = false;
        return true;
    }

    public void Rollback()
    {
        if (!IsActive) return;
        _session.Value = _previousValue;
        RolledBack = true;
        IsActive = false;
    }

    public void Dispose() => Rollback();
}

internal sealed class FakeRuntime : IOperationRuntime
{
    public FakeSession Session { get; } = new();
    public bool HasDocument { get; set; } = true;
    public bool DocumentIsReadOnly { get; set; }
    public string? DocumentKey { get; set; } = "model-a.rvt";
    public bool CommitSucceeds { get; set; } = true;
    public bool FailAudit { get; set; }
    public int BeginCount { get; private set; }
    public List<FakeTransaction> Transactions { get; } = new();
    public List<OperationAuditRecord> Audit { get; } = new();

    public OperationDocumentInfo GetActiveDocument()
        => new(HasDocument ? DocumentKey : null, DocumentIsReadOnly);

    public IOperationTransaction BeginTransaction(OperationMetadata metadata, bool preview)
    {
        BeginCount++;
        var transaction = new FakeTransaction(this, CommitSucceeds) { Name = metadata.Id.Value };
        Transactions.Add(transaction);
        return transaction;
    }

    public object? CreateNativeContext(OperationCallContext context) => Session;

    public void WriteAudit(OperationAuditRecord record)
    {
        if (FailAudit) throw new InvalidOperationException("audit disk is full");
        Audit.Add(record);
    }
}

internal sealed class TestOperation<TInput, TResult> : IOperation<TInput, TResult>, IVerifiableOperation<TInput, TResult>
{
    private readonly Func<TInput, OperationValidationContext, OperationValidationResult> _validate;
    private readonly Func<TInput, OperationCallContext, TResult> _execute;
    private readonly Func<TInput, TResult, OperationCallContext, OperationVerification>? _verify;

    public TestOperation(
        OperationMetadata metadata,
        Func<TInput, OperationCallContext, TResult> execute,
        Func<TInput, OperationValidationContext, OperationValidationResult>? validate = null,
        Func<TInput, TResult, OperationCallContext, OperationVerification>? verify = null)
    {
        Metadata = metadata;
        _execute = execute;
        _validate = validate ?? ((_, _) => OperationValidationResult.Success);
        _verify = verify;
    }

    public OperationMetadata Metadata { get; }
    public OperationValidationResult Validate(TInput input, OperationValidationContext context) => _validate(input, context);
    public TResult Execute(TInput input, OperationCallContext context) => _execute(input, context);

    OperationVerification IVerifiableOperation<TInput, TResult>.Verify(TInput input, TResult result, OperationCallContext context)
        => _verify is null ? OperationVerification.NotSupported() : _verify(input, result, context);
}

internal static class TestOperations
{
    public static readonly OperationId EchoId = OperationId.Parse("tests.echo");
    public static readonly OperationId WriteId = OperationId.Parse("tests.set_value");

    public static OperationMetadata EchoMetadata => new(EchoId, "Echo", "Returns the input value.", OperationKind.ReadOnly);
    public static OperationMetadata WriteMetadata => new(WriteId, "Set value", "Sets the value in the active model.", OperationKind.ModelWrite);

    public static OperationRegistration Echo(bool exposed = false)
        => OperationRegistration.Create(
            new TestOperation<SetTextInput, string>(
                EchoMetadata,
                (input, _) => input.Value ?? string.Empty,
                (input, _) => string.IsNullOrWhiteSpace(input.Value)
                    ? OperationValidationResult.Invalid("value", "Value is required.")
                    : OperationValidationResult.Success),
            new OperationRegistrationOptions { ExposeToMcp = exposed });

    public static OperationRegistration Write(
        FakeRuntime runtime,
        bool exposed = false,
        bool failAfterWrite = false,
        Action<OperationCallContext>? onExecute = null,
        Func<OperationCallContext, OperationVerification>? verify = null)
        => OperationRegistration.Create(
            new TestOperation<SetTextInput, string>(
                WriteMetadata,
                (input, context) =>
                {
                    onExecute?.Invoke(context);
                    var session = (FakeSession)context.NativeContext!;
                    session.WriteCalls++;
                    var old = session.Value;
                    session.Value = input.Value ?? string.Empty;
                    if (failAfterWrite)
                    {
                        session.Value = old;
                        throw new OperationException("sample_failure", "The sample operation failed on purpose.");
                    }
                    return session.Value;
                },
                (input, _) =>
                {
                    var issues = new List<OperationValidationIssue>();
                    if (string.IsNullOrWhiteSpace(input.Value)) issues.Add(new("Value is required.", "value"));
                    if (input.ElementIds is null || input.ElementIds.Length == 0)
                        issues.Add(new("At least one element is required.", "elementIds"));
                    return issues.Count == 0
                        ? OperationValidationResult.Success
                        : OperationValidationResult.Failure(issues);
                },
                (_, result, context) => verify is not null
                    ? verify(context)
                    : ((FakeSession)context.NativeContext!).Value == result
                        ? OperationVerification.Pass("The stored value matches.")
                        : OperationVerification.Fail("The stored value does not match.")),
            new OperationRegistrationOptions { ExposeToMcp = exposed });

    public static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}

internal sealed class SetTextInput
{
    [OperationInput(Required = true, Description = "Element ids to update.")]
    public long[] ElementIds { get; set; } = Array.Empty<long>();

    [OperationInput(Required = true, Description = "New text value.")]
    public string? Value { get; set; }
}
