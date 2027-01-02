# Typed operations

`v0.3` introduced one business-operation path for the ribbon, automated tests and explicitly exposed MCP tools. `v0.4` builds on it with preview change sets, stale-preview rejection, edit-constraint preflight, a WPF review flow, redacted local history and Revit-hosted test fixtures. See [MODEL-CHANGES.md](MODEL-CHANGES.md) for those additions. A module describes typed input and result, validates the input, performs the work and optionally verifies the committed state. The platform validates, checks permissions and the active document, owns the transaction, cancels at safe boundaries, reports errors and writes audit/history records.

## Layers

| Component | Responsibility |
|---|---|
| `BimContour.Revit.Operations.Core` | Stable Revit-free contracts: `OperationId`, metadata, typed validation, JSON Schema and strict binder, `OperationRegistry`, shared `OperationDispatcher`, rollback previews, single-use approvals, read-back and audit records. |
| `BimContour.Revit.Platform` (`Operations/`) | Revit-thread adapter: `IRevitOperation<TInput,TResult>`, `RevitOperationContext`, `RevitOperationRuntime`, `RevitOperationRegistration`, one `Transaction` per model write and `OperationHub.Registry`. |
| `BimContour.Revit.Ui` (`Operations/`, `Progress/`) | Hot-reload-compatible ribbon adapter `OperationRibbonCommand<TInput,TResult>` and progress window with Cancel and close-to-cancel behavior. |
| `BimContour.Revit.Mcp` (`Bridge/OperationMcp*.cs`) | Dynamic MCP tool list, JSON Schema derived from registered DTOs, permission filtering, Revit-thread executor, shared policy and conversion to the existing MCP envelope. |

`Operations.Core` is a **stable loose assembly** like `Abstractions`, `Platform` and `HotReload.Core`. Do not stamp, seal or copy it per module: the registry must have one type identity for the host, every module, ribbon clicks and MCP. Release sealing keeps it loose; Debug deployment copies it to the host folder.

## Define an operation

1. Put the input DTO, result DTO and pure validation in the module's `*.Core` project. Annotate input properties so the MCP schema and documentation come from the type:

```csharp
public sealed class SetTextInput
{
    [OperationInput(Required = true, Description = "Positive element ids.")]
    public long[] ElementIds { get; set; } = Array.Empty<long>();

    [OperationInput(Required = true, Description = "New value.")]
    public string Value { get; set; } = string.Empty;
}
```

`OperationInputAttribute` also has `Name` and `Description`. `OperationAllowedValuesAttribute` publishes a string enum, `OperationRangeAttribute` publishes and checks numeric bounds. JSON names are camelCase by default; `[JsonPropertyName]` overrides that. Unknown properties, missing required properties and wrong JSON kinds are rejected by the binder before an approval is consumed or a transaction starts.

2. Implement `IRevitOperation<TInput,TResult>` in the module adapter:

   - `Metadata` returns a stable `OperationId` (lower-case ASCII letters, digits, `.`, `-`, `_`; 1–128 characters), title, description, `OperationKind.ReadOnly` or `ModelWrite`.
   - `Validate(input, context)` checks business rules without Revit; invalid input returns `OperationValidationResult` issues.
   - `Execute(input, context)` runs on the Revit thread. It receives the live document through `context.Document` / `context.RequireDocument()` and **must not** open, commit or roll back a transaction. Report progress with `context.Report(message, processed, total)` and check `context.ThrowIfCancellationRequested()` between items.

3. Optionally implement `IVerifiableRevitOperation<TInput,TResult>`. `Verify` runs after a successful commit and reads the model back; return `OperationVerification.Pass/Fail/Skip`. A failed read-back returns `verify_failed` while `committed: true` remains set so the caller knows the write happened.

   For reviewable parameter/model edits also implement `IRevitPreviewOperation<TInput,TResult>` (baseline, change set, freshness check), optionally `IRevitPreflightOperation<TInput>` and `IRevitExcludableOperation<TInput>`. The dispatcher then rejects stale previews and applies the `abort` / `skip` / `review` conflict policy. Details and reason codes are in [MODEL-CHANGES.md](MODEL-CHANGES.md).

4. Register the operation under a stable module owner in `OnStartup`:

```csharp
_operationRegistration = OperationHub.Registry.Register(Name, new[]
{
    RevitOperationRegistration.Create(
        new SetTextOperation(isRussian),
        new OperationRegistrationOptions { ExposeToMcp = true })
});
```

Dispose the returned lease in `OnShutdown`. Registering the same owner again atomically replaces its previous set, which lets a hot-loaded build register before the old build shuts down; disposing the old lease does not remove the new generation. A different owner claiming the same id, a duplicate id inside one set, or two exposed ids mapping to the same MCP tool name throw `DuplicateOperationException`. Operations are private unless `ExposeToMcp` is explicitly set.

5. For a ribbon button derive from `OperationRibbonCommand<TInput,TResult>` in `BimContour.Revit.Ui.Operations`. It still derives from `HotCommand`, so a click routes to the newest stamped module build. Implement `GetOperation` and `TryCreateInput`; return `false` when the user cancels input collection. `OperationRibbonRunner` opens a fresh progress-window session on its own STA thread, passes a fresh cancellation token and finally closes the window. Cancel requests cancellation without closing the window; closing the window also requests cancellation. The dispatcher checks cancellation before execution and again before commit, and the operation checks it between elements; a started write is rolled back.

## Shared dispatch policy

Every entry point calls `OperationDispatcher.Execute` with an `OperationRequest`. The same code therefore applies these rules:

| Step | Behaviour |
|---|---|
| Lookup | Unknown id returns `operation_not_registered`. Private operations cannot be invoked through MCP (`operation_not_available`). |
| Validation | Typed validation errors return `invalid_arguments` with structured issues; no document or transaction is touched. |
| Permission | MCP calls need the tool to be enabled and model writes also need the global modifying switch (`permission_denied`). |
| Document | Required document must exist (`no_document`), must match an expected key (`wrong_document`) and must not be read-only for writes (`read_only_document`). All checks run on the Revit thread. |
| Transaction | Only `ModelWrite` opens one dispatcher-owned Revit transaction. Read-only operations never start one. Exceptions roll the transaction back. A failed commit returns `commit_failed`, `committed: false`, `rolledBack: true`. |
| Cancellation | Checked before execution and before commit. A cancelled write that had started is rolled back and returns status `Cancelled` with `rolledBack: true`. A read-only operation stops reporting success if cancellation arrived before it returns. |
| Errors | `OperationException(code, message, details)` is reported with its stable code. Unexpected exceptions become `execution_failed` with the CLR type; details stay structured. |
| Preflight | When supported, checks linked documents, pinned/grouped/design-option targets, worksharing ownership and parameter editability before a transaction. Blocked targets are never silently borrowed, unpinned or ungrouped. |
| Preview ticket | A rollback preview returns a baseline/change-set ticket. Before commit the dispatcher checks its operation/input/document binding, expiry, fresh baseline values and preflight fingerprint. A mismatch is `stale_preview` and requires a fresh preview. |
| Read-back | After a committed write the optional operation verifier runs. A failure becomes `verify_failed` with `committed: true`; it never hides a real write. |
| Audit | Every dispatch emits one `OperationAuditRecord` even for refusals and previews. Audit sink failures never change the result. |
| History | Every dispatch appends one redacted local history record with ids, timestamps, counts, outcome and verification status; raw values, tokens and paths are excluded. Default retention is 30 days. |

`OperationExecutionResult` exposes `Status` (`Succeeded`, `Previewed`, `Cancelled`, `Failed`), `Executed`, `Committed`, `RolledBack`, `IsPreview`, `PreviewKind`, typed data, error, verification, approval token/expiry and duration.

### Preview and strict MCP approval

A model write with `Preview = true` executes its body and progress inside a real transaction, then rolls it back. A successful result has status `Previewed`, `previewKind: "rollback"`, `executed: true`, `committed: false`, `rolledBack: true`; the typed result describes what would have been written.

MCP write operations are **always strict**, independently of the legacy `mutationMode` setting used by ported `revit_*` commands:

1. A direct call without preview is refused with `approval_required`.
2. A call with `dryRun: true` runs the rollback preview and, when its envelope is successful, returns `approvalToken` and `approvalExpiresAt`. The token is random, lives only in memory for five minutes (300 s, bounded to 1000 outstanding entries), and is bound to the stable operation id, canonical typed input and active document key. A rollback preview never commits.
3. Repeat the same tool with the same input and active document plus `approvalToken`. The token is consumed atomically on Revit's thread and the single transaction commits.
4. Reuse, expiry, a changed argument, another operation or a different active document returns `approval_mismatch` without writing. A token presented for the wrong request is not consumed, so the original preview can still be approved. A missing token returns `approval_required`.
5. `approvalToken` on a read-only operation or on a preview request returns `approval_unsupported`.

Approval tokens are audit-safe: only a short non-reversible fingerprint is recorded (`issued`, `consumed`, `required`, `mismatch` or `unsupported`); the token itself is never written to audit.

### MCP surface, schemas and permissions

An exposed operation gets the deterministic tool name `bim_op_<sanitized operation id>`; `parameterchecker.set_text_parameter` becomes `bim_op_parameterchecker_set_text_parameter`. The input schema is built from the input DTO's public writable properties plus only `dryRun` and `approvalToken`; `additionalProperties` is false at every object level the binder understands. Only explicitly exposed operations are listed, so other registered operations stay private. The tool list is read from the live shared registry, so a module or hot build loaded later appears without restarting the MCP bridge; the stdio server's existing catalog fingerprint sends `notifications/tools/list_changed`.

The MCP tool adapter uses the same `OperationDispatcher` as the ribbon and tests; it does not reuse the legacy kernel dispatcher. It converts the shared result to the existing envelope (`ok`, `data`/`error`, `previewKind`, `executed`, `committed`, `rolledBack`, `verify`, approval fields) and writes audit through the existing `AuditLog` (honoring `enabled`, `includeReads`, `logParams`, `dir`).

Permission policy for dynamic tools:

- **Audit**, **Coordination**, **Documentation**: only exposed read-only operations; the default Audit profile stays read-only.
- **Editing**, **Power**: exposed read-only and write operations; writes still require the global modifying switch and strict preview/approval.
- **Custom**: follows the global read/write switch for operations without an explicit checkbox value; an explicit `ToolPermissions[toolName] = false` hides the tool. The MCP Commands tab lists exposed operations with a checkbox like other tools.

Existing read-only MCP skills, the `McpToolCatalog`, ported kernel tools and the Audit default are unchanged. A module that registers an operation does not reference the MCP module: it references `Operations.Core`, `Platform` and optionally `Ui`. Without MCP the ribbon operation and its tests still work.

## Reference operation

`ParameterChecker` demonstrates the whole path with `parameterchecker.set_text_parameter` (`bim_op_parameterchecker_set_text_parameter`):

- Input: `elementIds`, `parameterName`, `value`; empty `value` clears the parameter.
- Validation: at least one unique positive id, at most 10,000 elements, non-empty parameter name and a present string value (empty allowed), with bounded lengths.
- Behaviour: iterates elements in order, reports progress, checks cancellation each iteration and in the read-back. Only writable `String` parameters are changed. Missing elements, missing parameters, non-text parameters, read-only parameters and rejected/failed sets are recorded as `skipped` with a stable reason; equal values are `unchanged`. `Mark` resolves to `ALL_MODEL_MARK`.
- Input also has `conflictPolicy` (`abort` default, `skip`, `review`) and optional `excludedUniqueIds` for reviewed exclusions.
- Preflight: checks linked document, pinned/grouped/design-option targets, worksharing checkout status and parameter editability with per-element reason codes. It never borrows, unpins or ungroups.
- Transaction/preview: one dispatcher transaction; preview captures stable UniqueIds, before/proposed values, normalized change counts and coverage limitations, then rolls it back. Commit with a preview ticket rechecks values/targets/preflight first and rejects stale previews; after commit every changed value is read back.
- Ribbon: **Set parameter** collects parameter/value/policy, runs a rollback preview with the shared progress window, then opens a modeless review with counts, before/proposed rows, incomplete-coverage warning, Locate, CSV/JSON export, supported exclusions/recompute, Reject and Approve. Closing/rejecting leaves the model unchanged. A stale commit automatically refreshes the preview and requires explicit approval again.
- MCP: the same operation is exposed explicitly. Under Editing/Power (or after enabling it in Commands with modifying commands allowed) call it with `dryRun: true`, review `changeSet` and `preflight`, then repeat with `approvalToken`. Stale tokens return `stale_preview` and must be previewed again.
- History: **Operation history** on the Parameters panel shows recent redacted ribbon/MCP runs; raw parameter values and document paths remain out of the default log.

## Deliberately out of scope

Operations must not capture Revit objects across calls or assume the active document will stay unchanged; the dispatcher compares the active document key and MCP additionally binds the bridge document instance. A module still owns its business semantics, including whether a per-element skip is acceptable. Versioned NuGet/MSBuild distribution, analyzers and package-upgrade commands belong to `v0.5`; stable SDK/profile work belongs to `v1.0`. Interactive WPF/progress flows and live Revit scenarios require a licensed desktop session; see [V0.3-VERIFICATION.md](V0.3-VERIFICATION.md) and the upcoming v0.4 verification record.
