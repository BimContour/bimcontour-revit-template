using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;

namespace BimContour.Revit.Operations.Core;

/// <summary>
///     Shared execution policy for typed operations. It validates input, checks exposure and write
///     permission, resolves the active document, enforces single-use MCP approvals, owns one
///     transaction per model write, rolls back previews, cancellations and failures, performs
///     read-back after a commit and emits an audit record. Every entry point goes through this
///     class, so ribbon, tests and MCP observe the same rules.
/// </summary>
public sealed class OperationDispatcher
{
    private readonly OperationRegistry _registry;
    private readonly IOperationRuntime _runtime;
    private readonly OperationApprovalStore _approvals;
    private readonly Func<DateTime> _clock;

    /// <summary>Creates a dispatcher over the shared registry and a Revit-thread runtime port.</summary>
    public OperationDispatcher(
        OperationRegistry registry,
        IOperationRuntime runtime,
        OperationApprovalStore? approvals = null,
        Func<DateTime>? clock = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _approvals = approvals ?? new OperationApprovalStore(clock: clock);
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>Executes one request according to the shared policy.</summary>
    public OperationExecutionResult Execute(OperationRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        var stopwatch = Stopwatch.StartNew();
        var approvalNote = new JsonObject();
        OperationRegistration? registration = null;
        OperationExecutionResult result;
        try
        {
            result = ExecuteCore(request, approvalNote, out registration);
        }
        catch (Exception exception)
        {
            result = Failure(
                request.OperationId,
                OperationErrorCodes.ExecutionFailed,
                exception.Message,
                exception.GetType().FullName);
        }

        stopwatch.Stop();
        result.DurationMs = stopwatch.ElapsedMilliseconds;
        result.Metadata = registration?.Metadata;
        WriteAudit(request, registration, result, approvalNote);
        WriteHistory(request, registration, result, approvalNote);
        return result;
    }

    private OperationExecutionResult ExecuteCore(
        OperationRequest request,
        JsonObject approvalNote,
        out OperationRegistration? registration)
    {
        registration = null;
        if (!_registry.TryGet(request.OperationId, out registration) || registration is null)
            return Failure(request.OperationId, OperationErrorCodes.NotRegistered,
                "No operation is registered for '" + request.OperationId + "'.");

        var metadata = registration.Metadata;
        var readOnly = metadata.Kind == OperationKind.ReadOnly;
        var preview = request.Preview && !readOnly;
        if (request.Source == OperationInvocationSource.Mcp && !registration.ExposedToMcp)
            return Failure(request.OperationId, OperationErrorCodes.NotAvailable,
                "The operation '" + metadata.Id + "' is private and is not available through MCP.");

        var reporter = new Reporter(request.Progress);
        reporter.Emit(OperationProgressStage.Starting);

        reporter.Emit(OperationProgressStage.Validating);
        OperationValidationResult validation;
        try
        {
            validation = registration.Validate(request.Input, new OperationValidationContext(request.Source, request.Preview))
                         ?? OperationValidationResult.Invalid("input", "Validation returned no result.");
        }
        catch (Exception exception)
        {
            validation = OperationValidationResult.Invalid("input", exception.Message, "validation_failed");
        }

        if (!validation.IsValid)
        {
            return Failure(request.OperationId, OperationErrorCodes.InvalidArguments,
                "Invalid arguments for '" + metadata.Id + "': " + validation.Describe() + ".", null, validation.Issues);
        }

        if (!readOnly && !request.AllowWrite)
            return Failure(request.OperationId, OperationErrorCodes.PermissionDenied,
                "Model-writing operations are disabled for this entry point.");

        OperationDocumentInfo document;
        try
        {
            document = _runtime.GetActiveDocument() ?? new OperationDocumentInfo(null, false);
        }
        catch (Exception exception)
        {
            return Failure(request.OperationId, OperationErrorCodes.ExecutionFailed,
                "The active document could not be inspected: " + exception.Message);
        }

        if (metadata.RequiresDocument && !document.IsPresent)
            return Failure(request.OperationId, OperationErrorCodes.NoDocument,
                "The operation requires an active document. Open a model and retry.");

        if (request.ExpectedDocumentKey is not null
            && !string.Equals(request.ExpectedDocumentKey, document.Key, StringComparison.Ordinal))
            return Failure(request.OperationId, OperationErrorCodes.WrongDocument,
                "The active document changed since the request was prepared. Inspect the current document and retry.",
                null, null, document.Key);

        if (!readOnly && document.IsReadOnly)
            return Failure(request.OperationId, OperationErrorCodes.ReadOnlyDocument,
                "The active document is read-only and cannot be modified.", null, null, document.Key);

        var strictMcpWrite = request.Source == OperationInvocationSource.Mcp && !readOnly;
        if (request.ApprovalToken is not null && (!strictMcpWrite || preview))
        {
            approvalNote["state"] = "unsupported";
            approvalNote["token"] = OperationApprovalStore.Fingerprint(request.ApprovalToken);
            return Failure(request.OperationId, OperationErrorCodes.ApprovalUnsupported,
                readOnly
                    ? "Read-only operations do not accept an approvalToken."
                    : "An approvalToken approves a commit; omit it from a preview request.",
                null, null, document.Key);
        }

        string? binding = null;
        OperationPreviewTicket? previewTicket = null;
        if (strictMcpWrite)
        {
            var canonicalInput = CanonicalInput(registration, request.Input);
            binding = OperationApprovalBinding.For(metadata.Id, canonicalInput, document.Key);
            if (!preview)
            {
                var approval = _approvals.Consume(request.ApprovalToken, binding);
                if (!approval.Ok)
                {
                    approvalNote["state"] = approval.Code == OperationErrorCodes.ApprovalRequired ? "required" : "mismatch";
                    approvalNote["token"] = request.ApprovalToken is null
                        ? null
                        : OperationApprovalStore.Fingerprint(request.ApprovalToken);
                    return Failure(request.OperationId, approval.Code ?? OperationErrorCodes.ApprovalMismatch,
                        approval.Message ?? "The approval token was rejected.", null, null, document.Key);
                }

                if (approval.State is not OperationPreviewTicket approvedTicket)
                {
                    approvalNote["state"] = "mismatch";
                    approvalNote["token"] = OperationApprovalStore.Fingerprint(request.ApprovalToken!);
                    return Failure(request.OperationId, OperationErrorCodes.ApprovalMismatch,
                        "The approval token does not contain a usable preview ticket. Run a fresh preview.", null, null, document.Key);
                }

                approvalNote["state"] = "consumed";
                approvalNote["token"] = OperationApprovalStore.Fingerprint(request.ApprovalToken!);
                previewTicket = approvedTicket;
            }
        }
        else if (!preview && request.PreviewTicket is not null)
        {
            previewTicket = request.PreviewTicket;
        }

        if (request.Cancellation.IsCancellationRequested)
        {
            reporter.Emit(OperationProgressStage.Cancelled);
            return Cancelled(request.OperationId, document.Key, false, false);
        }

        var call = new OperationCallContext(
            metadata,
            request.Source,
            preview,
            document.Key,
            request.Cancellation,
            progress => reporter.Emit(progress));
        try
        {
            call.NativeContext = _runtime.CreateNativeContext(call);
        }
        catch (Exception exception)
        {
            return Failure(request.OperationId, OperationErrorCodes.ExecutionFailed, exception.Message,
                exception.GetType().FullName, null, document.Key);
        }

        if (readOnly) return ExecuteReadOnly(request, registration, call, reporter, document.Key);
        return ExecuteWrite(request, registration, binding, previewTicket, call, reporter, document.Key, approvalNote);
    }

    private static OperationExecutionResult ExecuteReadOnly(
        OperationRequest request,
        OperationRegistration registration,
        OperationCallContext call,
        Reporter reporter,
        string? documentKey)
    {
        reporter.Emit(OperationProgressStage.Executing);
        object? data;
        try
        {
            data = registration.Execute(request.Input, call);
        }
        catch (OperationCanceledException)
        {
            reporter.Emit(OperationProgressStage.Cancelled);
            return Cancelled(request.OperationId, documentKey, false, false);
        }
        catch (OperationException exception)
        {
            return Failure(request.OperationId, exception.Code, exception.Message, null, exception.Details, documentKey);
        }
        catch (Exception exception)
        {
            return Failure(request.OperationId, OperationErrorCodes.ExecutionFailed, exception.Message,
                exception.GetType().FullName, null, documentKey);
        }

        if (request.Cancellation.IsCancellationRequested)
        {
            reporter.Emit(OperationProgressStage.Cancelled);
            return Cancelled(request.OperationId, documentKey, true, false);
        }

        var result = Success(request.OperationId, OperationExecutionStatus.Succeeded, data, documentKey);
        result.Executed = true;
        reporter.Emit(OperationProgressStage.Completed);
        return result;
    }

    private OperationExecutionResult ExecuteWrite(
        OperationRequest request,
        OperationRegistration registration,
        string? binding,
        OperationPreviewTicket? previewTicket,
        OperationCallContext call,
        Reporter reporter,
        string? documentKey,
        JsonObject approvalNote)
    {
        var metadata = registration.Metadata;
        var preview = call.IsPreview;
        IOperationTransaction? transaction = null;
        var executed = false;
        var rolledBack = false;
        OperationChangeSet? changeSet = null;
        OperationPreflightReport? preflight = null;
        var canonicalInput = CanonicalInput(registration, request.Input);
        try
        {
            if (registration.SupportsPreflight)
            {
                try
                {
                    preflight = registration.RunPreflight(request.Input, call);
                }
                catch (Exception exception)
                {
                    return Failure(request.OperationId, OperationErrorCodes.PreflightFailed,
                        "Edit constraints could not be checked: " + exception.Message,
                        exception.GetType().FullName, null, documentKey);
                }

                if (preflight is not null)
                {
                    preflight.Policy = OperationPreflightPolicies.Normalize(preflight.Policy);
                    preflight.InvalidateFingerprint();
                    call.PreflightReport = preflight;
                    if (preflight.HasBlocking)
                    {
                        // A request carrying a preview ticket is checked for staleness first:
                        // a target that became blocked after the preview must report stale_preview,
                        // not masquerade as a fresh preflight abort.
                        if (preflight.Policy == OperationPreflightPolicies.Abort && (preview || previewTicket is null))
                        {
                            var blocked = Failure(request.OperationId, OperationErrorCodes.PreflightBlocked,
                                "Preflight found " + preflight.BlockedCount
                                + " blocked target(s). Nothing was changed; choose the skip or review policy explicitly to continue with allowed targets.",
                                null, preflight, documentKey);
                            blocked.PreflightReport = preflight;
                            reporter.Emit(OperationProgressStage.Failed);
                            return blocked;
                        }

                        if (preflight.Policy == OperationPreflightPolicies.Review && !preview && previewTicket is null)
                        {
                            var review = Failure(request.OperationId, OperationErrorCodes.PreflightReviewRequired,
                                "Preflight found blocked targets and this request uses the review policy. Run a preview, review the reasons and commit with the preview ticket.",
                                null, preflight, documentKey);
                            review.PreflightReport = preflight;
                            reporter.Emit(OperationProgressStage.Failed);
                            return review;
                        }
                    }
                }
            }

            if (!preview && previewTicket is not null)
            {
                var stale = ValidateTicket(request, registration, previewTicket, canonicalInput, documentKey, call, preflight, out var details);
                if (stale is not null)
                {
                    var rejected = Failure(request.OperationId, OperationErrorCodes.StalePreview, stale,
                        null, details, documentKey);
                    rejected.PreflightReport = preflight;
                    reporter.Emit(OperationProgressStage.Failed);
                    return rejected;
                }
            }

            transaction = _runtime.BeginTransaction(metadata, preview)
                          ?? throw new InvalidOperationException("The runtime returned no transaction.");
            if (!transaction.IsActive)
                throw new InvalidOperationException("The transaction could not be started.");

            if (request.Cancellation.IsCancellationRequested)
            {
                rolledBack = TryRollback(transaction);
                reporter.Emit(OperationProgressStage.Cancelled);
                return Cancelled(request.OperationId, documentKey, false, rolledBack);
            }

            object? baseline = null;
            if (registration.SupportsPreview)
            {
                try
                {
                    baseline = !preview && previewTicket is not null
                        ? previewTicket.State
                        : registration.CaptureBaseline(request.Input, call);
                }
                catch (Exception exception)
                {
                    rolledBack = TryRollback(transaction);
                    var failed = FailedWithRollback(request.OperationId, OperationErrorCodes.PreviewFailed,
                        "The preview baseline could not be captured: " + exception.Message, null, exception.GetType().FullName,
                        documentKey, false, rolledBack);
                    failed.PreflightReport = preflight;
                    return failed;
                }
            }

            reporter.Emit(OperationProgressStage.Executing);
            executed = true;
            object? data;
            try
            {
                data = registration.Execute(request.Input, call);
            }
            catch (OperationCanceledException)
            {
                rolledBack = TryRollback(transaction);
                reporter.Emit(OperationProgressStage.Cancelled);
                var cancelledDuringRun = Cancelled(request.OperationId, documentKey, true, rolledBack);
                cancelledDuringRun.PreflightReport = preflight;
                return cancelledDuringRun;
            }
            catch (OperationException exception)
            {
                rolledBack = TryRollback(transaction);
                var failed = FailedWithRollback(request.OperationId, exception.Code, exception.Message,
                    exception.Details, exception.GetType().FullName, documentKey, executed, rolledBack);
                failed.PreflightReport = preflight;
                return failed;
            }
            catch (Exception exception)
            {
                rolledBack = TryRollback(transaction);
                var failed = FailedWithRollback(request.OperationId, OperationErrorCodes.ExecutionFailed,
                    exception.Message, null, exception.GetType().FullName, documentKey, executed, rolledBack);
                failed.PreflightReport = preflight;
                return failed;
            }

            if (registration.SupportsPreview)
            {
                try
                {
                    changeSet = registration.DescribeChanges(request.Input, baseline, data, call);
                }
                catch (Exception exception)
                {
                    rolledBack = TryRollback(transaction);
                    var failed = FailedWithRollback(request.OperationId, OperationErrorCodes.PreviewFailed,
                        "The proposed changes could not be described: " + exception.Message, null, exception.GetType().FullName,
                        documentKey, true, rolledBack);
                    failed.PreflightReport = preflight;
                    return failed;
                }
            }

            if (request.Cancellation.IsCancellationRequested)
            {
                rolledBack = TryRollback(transaction);
                reporter.Emit(OperationProgressStage.Cancelled);
                var cancelled = Cancelled(request.OperationId, documentKey, true, rolledBack);
                cancelled.Data = data;
                cancelled.ChangeSet = changeSet;
                cancelled.PreflightReport = preflight;
                return cancelled;
            }

            if (preview)
            {
                reporter.Emit(OperationProgressStage.RollingBack);
                rolledBack = TryRollback(transaction);
                if (!rolledBack)
                {
                    return FailedWithRollback(request.OperationId, OperationErrorCodes.ExecutionFailed,
                        "The preview transaction could not be rolled back; the model state is uncertain.",
                        null, null, documentKey, true, false);
                }

                var previewResult = Success(request.OperationId, OperationExecutionStatus.Previewed, data, documentKey);
                previewResult.Executed = true;
                previewResult.IsPreview = true;
                previewResult.RolledBack = true;
                previewResult.ChangeSet = changeSet;
                previewResult.PreflightReport = preflight;
                var ticket = new OperationPreviewTicket(
                    metadata.Id,
                    canonicalInput,
                    documentKey,
                    "prv_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                    preflight?.Fingerprint,
                    baseline,
                    _clock() + _approvals.Ttl);
                previewResult.PreviewTicket = ticket;
                if (request.Source == OperationInvocationSource.Mcp)
                {
                    var issue = _approvals.Issue(binding!, ticket);
                    previewResult.ApprovalToken = issue.Token;
                    previewResult.ApprovalExpiresAt = issue.ExpiresUtc;
                    approvalNote["state"] = "issued";
                    approvalNote["token"] = OperationApprovalStore.Fingerprint(issue.Token);
                }
                reporter.Emit(OperationProgressStage.Completed);
                return previewResult;
            }

            reporter.Emit(OperationProgressStage.Committing);
            bool committed;
            try
            {
                committed = transaction.Commit();
            }
            catch (Exception exception)
            {
                rolledBack = TryRollback(transaction);
                var failed = FailedWithRollback(request.OperationId, OperationErrorCodes.CommitFailed,
                    "The transaction commit failed: " + exception.Message, null, exception.GetType().FullName,
                    documentKey, true, rolledBack);
                failed.ChangeSet = changeSet;
                failed.PreflightReport = preflight;
                return failed;
            }

            if (!committed)
            {
                rolledBack = TryRollback(transaction);
                var detail = transaction.FailureDetail;
                var rejected = FailedWithRollback(request.OperationId, OperationErrorCodes.CommitFailed,
                    "Revit did not commit the transaction" + (string.IsNullOrWhiteSpace(detail) ? "." : ": " + detail + "."),
                    null, null, documentKey, true, true);
                rejected.ChangeSet = changeSet;
                rejected.PreflightReport = preflight;
                return rejected;
            }

            var result = Success(request.OperationId, OperationExecutionStatus.Succeeded, data, documentKey);
            result.Executed = true;
            result.Committed = true;
            result.ChangeSet = changeSet;
            result.PreflightReport = preflight;

            reporter.Emit(OperationProgressStage.Verifying);
            try
            {
                result.Verification = registration.Verify(request.Input, data, call) ?? OperationVerification.NotSupported();
            }
            catch (Exception exception)
            {
                result.Verification = OperationVerification.Skip(
                    "read-back could not run: " + exception.GetType().Name + ": " + exception.Message);
            }

            if (result.Verification.IsFailed)
            {
                result.Status = OperationExecutionStatus.Failed;
                result.Error = new OperationError(OperationErrorCodes.VerifyFailed,
                    "Read-back after commit failed: " + result.Verification.Detail
                    + ". The operation WAS committed; inspect the model or undo it.",
                    null, result.Verification);
                reporter.Emit(OperationProgressStage.Failed);
                return result;
            }

            reporter.Emit(OperationProgressStage.Completed);
            return result;
        }
        catch (OperationCanceledException)
        {
            rolledBack = TryRollback(transaction);
            reporter.Emit(OperationProgressStage.Cancelled);
            var cancelled = Cancelled(request.OperationId, documentKey, executed, rolledBack);
            cancelled.ChangeSet = changeSet;
            cancelled.PreflightReport = preflight;
            return cancelled;
        }
        catch (OperationException exception)
        {
            rolledBack = TryRollback(transaction);
            var failed = FailedWithRollback(request.OperationId, exception.Code, exception.Message, exception.Details,
                exception.GetType().FullName, documentKey, executed, rolledBack);
            failed.ChangeSet = changeSet;
            failed.PreflightReport = preflight;
            return failed;
        }
        catch (Exception exception)
        {
            rolledBack = TryRollback(transaction);
            var failed = FailedWithRollback(request.OperationId, OperationErrorCodes.ExecutionFailed, exception.Message,
                null, exception.GetType().FullName, documentKey, executed, rolledBack);
            failed.ChangeSet = changeSet;
            failed.PreflightReport = preflight;
            return failed;
        }
        finally
        {
            try
            {
                transaction?.Dispose();
            }
            catch
            {
                // Disposing a finished transaction cannot change the reported outcome.
            }
        }
    }

    private static string CanonicalInput(OperationRegistration registration, object? input)
    {
        var serialized = registration.SerializeInput(input);
        return serialized is null ? "null" : OperationJson.Canonicalize(serialized);
    }

    private string? ValidateTicket(
        OperationRequest request,
        OperationRegistration registration,
        OperationPreviewTicket ticket,
        string canonicalInput,
        string? documentKey,
        OperationCallContext call,
        OperationPreflightReport? preflight,
        out object? details)
    {
        details = null;
        if (ticket.OperationId != registration.Metadata.Id
            || !string.Equals(ticket.InputFingerprint, canonicalInput, StringComparison.Ordinal)
            || !string.Equals(ticket.DocumentKey, documentKey, StringComparison.Ordinal))
        {
            details = new[] { new OperationStaleTarget(ticket.PreviewId, "preview_binding_changed") };
            return "This preview belongs to a different operation input or active document. Run a fresh preview and review it before committing.";
        }

        if (_clock() > ticket.ExpiresUtc)
        {
            details = new[] { new OperationStaleTarget(ticket.PreviewId, "preview_expired") };
            return "The preview expired. Run a fresh preview and review it before committing.";
        }

        if (registration.SupportsPreview)
        {
            OperationFreshness freshness;
            try
            {
                freshness = registration.CheckFreshness(request.Input, ticket.State, call) ?? OperationFreshness.Fresh;
            }
            catch (Exception exception)
            {
                details = new[] { new OperationStaleTarget("freshness", "freshness_check_failed") };
                return "The live model could not be checked against the preview: " + exception.Message
                       + ". Run a fresh preview before committing.";
            }

            if (!freshness.IsFresh)
            {
                details = freshness.Mismatches;
                return "The live model changed after the preview (" + freshness.Mismatches.Count
                       + " stale target(s)). Run a fresh preview and review it before committing.";
            }
        }

        if (preflight is not null
            && !string.Equals(ticket.PreflightFingerprint, preflight.Fingerprint, StringComparison.Ordinal))
        {
            details = new[] { new OperationStaleTarget("preflight", "preflight_changed") };
            return "Edit constraints changed after the preview. Run a fresh preview and review the new per-element reasons before committing.";
        }

        return null;
    }

    private static bool TryRollback(IOperationTransaction? transaction)
    {
        if (transaction is null) return false;
        try
        {
            if (transaction.IsActive) transaction.Rollback();
            return !transaction.IsActive;
        }
        catch
        {
            return false;
        }
    }

    private static OperationExecutionResult Success(
        OperationId id,
        OperationExecutionStatus status,
        object? data,
        string? documentKey)
        => new(id)
        {
            Status = status,
            Data = data,
            DocumentKey = documentKey
        };

    private static OperationExecutionResult Failure(
        OperationId id,
        string code,
        string message,
        string? exceptionType = null,
        object? details = null,
        string? documentKey = null)
        => new(id)
        {
            Status = OperationExecutionStatus.Failed,
            Error = new OperationError(code, message, exceptionType, details),
            DocumentKey = documentKey
        };

    private static OperationExecutionResult FailedWithRollback(
        OperationId id,
        string code,
        string message,
        object? details,
        string? exceptionType,
        string? documentKey,
        bool executed,
        bool rolledBack)
    {
        var result = Failure(id, code, message, exceptionType, details, documentKey);
        result.Executed = executed;
        result.RolledBack = rolledBack;
        return result;
    }

    private static OperationExecutionResult Cancelled(
        OperationId id,
        string? documentKey,
        bool executed,
        bool rolledBack)
        => new(id)
        {
            Status = OperationExecutionStatus.Cancelled,
            Executed = executed,
            RolledBack = rolledBack,
            DocumentKey = documentKey,
            Error = new OperationError(OperationErrorCodes.Cancelled, "The operation was cancelled.")
        };

    private void WriteAudit(
        OperationRequest request,
        OperationRegistration? registration,
        OperationExecutionResult result,
        JsonObject approvalNote)
    {
        try
        {
            var record = new OperationAuditRecord
            {
                TimestampUtc = _clock(),
                RequestId = request.RequestId,
                OperationId = registration?.Metadata.Id.Value ?? request.OperationId.ToString(),
                ToolName = registration?.ExposedToMcp == true ? registration.McpToolName : null,
                Kind = registration?.Metadata.Kind ?? OperationKind.ReadOnly,
                Source = request.Source,
                IsPreview = result.IsPreview || (request.Preview && registration?.Metadata.IsModelWrite == true),
                Ok = result.IsSuccess,
                ErrorCode = result.Error?.Code,
                DurationMs = result.DurationMs,
                DocumentKey = result.DocumentKey,
                Input = registration?.SerializeInput(request.Input)?.DeepClone(),
                Verification = result.Verification?.ToJson(),
                Approval = approvalNote.Count > 0 ? approvalNote.DeepClone() : null,
                Client = request.Client,
                Trace = request.Trace
            };
            _runtime.WriteAudit(record);
        }
        catch
        {
            // Audit must never change the operation outcome.
        }
    }

    private void WriteHistory(
        OperationRequest request,
        OperationRegistration? registration,
        OperationExecutionResult result,
        JsonObject approvalNote)
    {
        if (_runtime is not IOperationHistoryRuntime history) return;
        try
        {
            var changes = result.ChangeSet;
            var operationId = registration?.Metadata.Id.Value ?? request.OperationId.ToString();
            var entry = new OperationHistoryEntry
            {
                Id = string.IsNullOrWhiteSpace(request.RequestId)
                    ? "hist-" + Guid.NewGuid().ToString("N").Substring(0, 12)
                    : request.RequestId!,
                TimestampUtc = _clock(),
                OperationId = operationId,
                Source = request.Source.ToString().ToLowerInvariant(),
                Outcome = OperationHistoryEntry.Classify(result),
                ErrorCode = result.Error?.Code,
                PreviewId = result.PreviewId,
                ApprovalState = approvalNote["state"]?.GetValue<string>(),
                IsReadOnly = registration?.Metadata.Kind == OperationKind.ReadOnly,
                Preview = result.IsPreview || (request.Preview && registration?.Metadata.IsModelWrite == true),
                Executed = result.Executed,
                Committed = result.Committed,
                RolledBack = result.RolledBack,
                PartiallyCommitted = result.PartiallyCommitted,
                ChangedCount = changes?.ChangedCount ?? 0,
                AddedCount = changes?.AddedCount ?? 0,
                DeletedCount = changes?.DeletedCount ?? 0,
                SkippedCount = changes?.SkippedCount ?? 0,
                CountsKnown = changes is not null,
                VerificationStatus = result.Verification?.Status,
                DurationMs = result.DurationMs,
                DocumentHash = result.DocumentKey is null ? null : OperationJson.Sha256(result.DocumentKey),
                InputHash = registration is null ? null : OperationJson.Sha256(CanonicalInput(registration, request.Input))
            };
            history.WriteHistory(entry);
        }
        catch
        {
            // History is fail-open and must never change the operation outcome.
        }
    }

    private sealed class Reporter
    {
        private readonly IProgress<OperationProgress>? _sink;

        public Reporter(IProgress<OperationProgress>? sink) => _sink = sink;

        public void Emit(OperationProgressStage stage, string message = "", int processed = 0, int total = 0)
            => Emit(new OperationProgress(stage, message, processed, total));

        public void Emit(OperationProgress progress)
        {
            if (_sink is null) return;
            try
            {
                _sink.Report(progress);
            }
            catch
            {
                // Presentation is best-effort.
            }
        }
    }
}
