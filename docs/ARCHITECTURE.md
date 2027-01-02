# Architecture and development notes

## Components

| Component | Responsibility |
|---|---|
| `BimContour.Revit.Host` | The single `.addin` manifest, assembly-loading boundary, ribbon tab and module discovery. |
| `BimContour.Revit.Abstractions` | The `IBimContourPlugin` contract shared by the host and every module. |
| `BimContour.Revit.Platform`, `BimContour.Revit.HotReload.Core` | Stable hot-reload infrastructure, paths, commands and modeless-window lifetime. Their assembly versions are pinned independently of `DevStamp`. |
| `BimContour.Revit.Operations.Core` | Stable Revit-free typed operations: `OperationId`, registry, strict JSON Schema/binder, shared dispatcher policy, rollback previews, single-use approvals, read-back and audit records. |
| `BimContour.Revit.Platform` (`Operations/`) | Revit-thread operation adapter: `IRevitOperation`, `RevitOperationContext`, `RevitOperationRuntime`, one real transaction per model write and the process-wide `OperationHub.Registry`. |
| `BimContour.Revit.Ui`, `Ui.Core` | Shared WPF controls, themes, tables, dialogs and settings stores. |
| `BimContour.Revit.Sample`, `Sample.Core` | Reference module layout and tests. |
| `BimContour.Revit.Mcp.Core` | Revit-free MCP protocol, catalogs, profiles, argument validation and bridge state types. |
| `BimContour.Revit.Mcp` | In-process Revit bridge, external-event dispatchers, the ported command kernel and its transaction/approval policy. |
| `BimContour.Revit.Mcp.Server` | `.NET Framework 4.8` stdio MCP server: session discovery, tool listing, protocol negotiation, script compilation and forwarding to the local bridge. |
| `BimContour.Revit.Analyzers` + `BimContour.Revit.Testing` | Roslyn diagnostics/code fix for module authors and a packable temporary-document/model-assertion fixture library. |
| `sdk/BimContour.Revit.Sdk` and `tooling/package/` | MSBuild SDK package, versioned shared-library/template packaging, clean external-consumer verification and `bim package`/`bim upgrade`. |

`*.Core` projects never reference the Revit API. `Directory.Packages.props` is the single place for NuGet versions; Revit-version-sensitive Nice3point packages use `VersionOverride="$(RevitVersion).*"`.

The v0.5 distribution layer is additive: source-template/submodule builds keep using Nice3point SDK directly and the existing Makefile/seal/installer path. `BimContour.Revit.Sdk` wraps Nice3point SDK, selects `RevitVersion` from `RevitYear`, auto-references `-rNN` shared packages, bundles the analyzer and adds the BIMC010 manifest target. `pack-sdk.ps1` builds per-year libraries and metadata packs them; `test-consumer.ps1` verifies a clean project outside the repository plus packed templates. `bim upgrade` edits only explicit SDK/package version declarations and refuses drifted custom pins. See [SDK.md](SDK.md) and [ANALYZERS.md](ANALYZERS.md).

v1.0 adds the startup module pipeline. Assemblies carry `BimContourModule`/`BimContourModuleDependency` attributes (Abstractions); Host discovers them before constructing plugins, reads `module-profiles.json`, asks the Revit-free `ModuleResolver` for a dependency-first load plan, logs the order and rejects missing/incompatible/cyclic modules with stable issue codes. Disabled/rejected modules are never instantiated; failed activation/startup blocks dependents while unrelated modules continue. Public shared surfaces are gated by the source API baseline; see [MODULES.md](MODULES.md), [CONTRACTS.md](CONTRACTS.md), [COMPATIBILITY.md](COMPATIBILITY.md).

## Command paths

There are two command implementations behind one registry:

1. **Ported kernel tools** (`revit_*`, including `revit_batch`) are adapters that convert JSON and invoke the kernel dispatcher. The dispatcher owns the transaction, dry-run rollback, read-back, approval tokens, audit and commit-failure capture. A single write runs in a transaction; a batch runs in one outer transaction with optional per-step `SubTransaction`s.
2. **Legacy and skill commands** (`delete_element`, skills under `skill_*`) run through `McpCommandBase` and an external event. Each request receives its own completion object before `Raise`; the result is published only after the handler and transaction group have finished. The guard rejects a request canceled before Revit started it. If work started and the result is still unknown after the grace period, the caller receives `outcome_unknown`, not a blind timeout.

Both paths use the same command registry validation, per-tool permission checks, editing switch and bridge busy gate. With the stricter `preview_required` policy, only kernel commands that can produce and consume an approval token may write.

`DocumentTarget` snapshots the active document on the Revit thread. `bridge_status` returns its `documentId`, and the stdio `BridgeClient` attaches that id to subsequent non-discovery requests. The server verifies the id against the snapshot before every model write, and the event handler verifies the live `Document` reference on the Revit thread before executing a write. Keeping the id after a document change produces a refusal instead of writing a different model.

## Preview and batch semantics

- A real kernel preview runs the command, rolls the transaction back, and reports `previewKind: "rollback"`, `executed: true`, `committed: false`.
- A legacy estimate never executes and reports `previewKind: "description"`, `executed: false`, `committed: false`.
- An actual committed write reports `previewKind: "none"`, `executed: true`, `committed: true`.
- A batch with `stopOnError: false` reports `partial`, `executedSteps`, `committedSteps` and `failedSteps`. It is an error for MCP (`isError: true`) because at least one requested step failed, while `committed: true` says the outer transaction committed the successful steps.
- A batch whose step fails with `stopOnError: true` rolls back the outer transaction and returns `committed: false`.

## Hot reload and CI

Debug builds receive `-p:DevStamp=N`. Modules and hot-reloadable libraries get a stamped assembly name and version so a new build can load beside the old one. `Abstractions`, `Platform`, `HotReload.Core` and the host keep stable identities. Release builds never stamp. The CI matrix in `.github/workflows/ci.yml` builds every Revit year, while the default job runs Core tests, both linters and `dotnet format --verify-no-changes`.

Each ribbon click is routed by command type: a module with several `HotCommand` classes instantiates the same type from the newest stamped build. The built-in **Developer dashboard** reads host startup diagnostics, loader state (`HotReloadRuntime.GetDiagnostics`) and registered windows (`ModelessWindowRegistry.GetOpenWindows`). It shows loaded versus latest stamps, failures according to their stage, log paths and a Run action for the first eligible command of each module; Run executes through an external event and the normal newest-build route. Diagnostics are in-memory and never change model state.

The host still pre-creates every `BimContourGroups.Ordered` panel to keep ribbon order independent of module load order. Pre-creation does not mark a group as used. After plugin startup `BimContourPanel.HideEmptyPanels` hides predefined groups that no module requested, so a template using only Main and Parameters does not show empty Semantic model or Model captions. `GetOrCreatePanel` marks the group as used and makes it visible again when a late module arrives, and RibbonSettings synchronizes visibility after it moves or hides buttons; existing production groups keep their positions.

ParameterChecker is the complete reference module: its pure rule engine and typed write contract live in `BimContour.Revit.ParameterChecker.Core`; the module adapts selected instance parameters, renders a localized filterable results table with selection and settings, exposes the read-only rules through a scanned, opt-in MCP skill and adds the `set_text_parameter` write operation above. Its Core tests run in `make test`. The standalone installer packages Sample, Ribbon Settings, MCP and ParameterChecker only.

## Typed operations

`BimContour.Revit.Operations.Core` is a stable loose assembly alongside `Platform` and `HotReload.Core`: the process-wide registry has one type identity for the host, every module, the ribbon adapter and MCP. A module installs its operations under a stable owner with an `OperationRegistrationHandle`. Registering the same owner again replaces that generation atomically, so a hot-loaded module can register before the old build shuts down; disposing the old handle cannot remove the new registrations. Another owner using an existing id is rejected.

`OperationDispatcher` is the single policy owner. It validates typed input, applies exposure and write permissions, checks the active document (presence, expected key, read-only for writes), owns the transaction through `IOperationRuntime`, rolls back previews/cancellations/failures, performs post-commit read-back and emits audit. Revit's `UIApplication`/`Document`/`Transaction` are confined to the `Platform` adapter. The ribbon adapter in `Ui` adds the shared progress window and cancellation token; MCP adds dynamic tool discovery, strict single-use approvals and envelope conversion. See [OPERATIONS.md](OPERATIONS.md) for the author contract and policy table.

The v0.4 review policy is optional on top of the same registration: `IRevitPreviewOperation` captures a baseline before the body and describes the normalized change set before rollback; the preview ticket binds operation, canonical input, document, preflight fingerprint and expiry; commit rechecks live values/targets and returns `stale_preview` on any mismatch. `IRevitPreflightOperation` reports linked-document, pinned, grouped, design-option, ownership and parameter-editability constraints per target, and the shared dispatcher applies `abort` / `skip` / `review` without borrowing, unpinning or ungrouping. `OperationReviewWindow` in shared `Ui` presents the changes and drives explicit approval; the reference command performs locate/recompute/commit through `RevitTaskExecutor` external-event contexts. `OperationHistoryFile` appends redacted JSONL records (hashes, codes and counts only) under `Host/operations` for every ribbon/MCP/test dispatch; `IOperationHistoryRuntime` is an optional runtime port and MCP records `unknown` after an in-flight timeout without retrying. See [MODEL-CHANGES.md](MODEL-CHANGES.md).

The reference write operation `parameterchecker.set_text_parameter` lives in the `ParameterChecker` module and is exposed as `bim_op_parameterchecker_set_text_parameter`. It sets writable text parameters on selected elements, reports per-element outcomes, rolls back the whole write when previewed or cancelled and verifies values after commit. It is registered without referencing the MCP module, so the ribbon and tests work when MCP is excluded from the host build. The pre-existing read-only ParameterChecker skill remains available and unchanged.

## Adding a module or command

Install the template repository once with `dotnet new install .`, then from the generated project root run `pwsh ./tooling/new-module.ps1 -Name MyFeature` and `pwsh ./tooling/new-command.ps1 -Module MyFeature -Name MyCommand`. The scripts wrap `dotnet new`, update the solution and (for a module) add the host project reference needed for output copying and runtime discovery. Commit the generated project files and the host reference. Add help pages to the host manifest and register buttons in the module plugin as needed.
