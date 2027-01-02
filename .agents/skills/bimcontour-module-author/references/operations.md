# Typed operations

Read [docs/OPERATIONS.md](../../../../docs/OPERATIONS.md) for the full contract. The short version:

1. Put input/result DTOs and pure validation in the module `*.Core`; annotate input properties with
   `OperationInputAttribute` (Required, Description, optional Name). Reference `Operations.Core`
   from that Core project; never reference the MCP module.
2. Implement `IRevitOperation<TInput,TResult>` in the module: stable `OperationMetadata.Id`, typed
   `Validate`, and `Execute(input, context)` on the Revit thread. Use `context.RequireDocument()`,
   `context.Report(...)` and `context.ThrowIfCancellationRequested()`. Do not start a transaction.
   Implement `IVerifiableRevitOperation` to read the committed state back.
3. Register in `OnStartup` with
   `OperationHub.Registry.Register(Name, new[] { RevitOperationRegistration.Create(operation, options) })`,
   keep the returned lease and dispose it in `OnShutdown`. Use `ExposeToMcp = true` only when the
   operation is intentionally available as an MCP tool. The same owner replaces its set on hot
   reload; another owner cannot steal an id.
4. For ribbon commands derive from `OperationRibbonCommand<TInput,TResult>`; return `false` from
   `TryCreateInput` when the user cancelled the dialog. The runner supplies the shared progress
   window and token; Cancel and window closure both roll a started write back.
5. MCP exposure creates `bim_op_<sanitized id>`, a schema derived from the DTO plus `dryRun` and
   `approvalToken`, and strict preview policy for writes even when legacy `mutationMode` is
   `direct`. Call with `dryRun: true`, then repeat the same input and active document with the
   returned token. Tokens are single-use, expire after 300 s and reject another document/input.
6. Verify with Core tests through `OperationDispatcher` and fake `IOperationRuntime`. Live Revit
   behavior (ribbon click, progress repaint, cancel/close, real transaction rollback and MCP call)
   must be recorded separately; builds alone do not prove it.

Concrete production operations, their ribbon/window adapters and Core validation live with their
plugins in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). This
template keeps the shared contracts, dispatcher, Revit runtime, UI review/progress/history and test
doubles; it does not bundle a feature plugin as an example.

For reviewable writes (v0.4) additionally implement `IRevitPreviewOperation<TInput,TResult>`
(capture baseline, describe change set, check freshness), `IRevitPreflightOperation<TInput>` and
`IRevitExcludableOperation<TInput>`. The dispatcher owns `stale_preview`, conflict policies
`abort`/`skip`/`review`, change-set counts and redacted history; never borrow, unpin or ungroup in
an operation. Ribbon commands can set `PreviewBeforeCommit = true` and show `OperationReviewWindow`
(locate/export/recompute/approve/reject) via `RevitTaskExecutor.Post`; see
[MODEL-CHANGES.md](../../../../docs/MODEL-CHANGES.md). Shared fixtures live in
`tests/BimContour.Revit.Sample.Tests/Fixtures`; the concrete operation suite lives with its plugin.
Run `tooling/test-revit-live.ps1` only on a licensed interactive runner and report skipped live
checks separately.
