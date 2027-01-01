# Architecture and development notes

## Components

| Component | Responsibility |
|---|---|
| `BimContour.Revit.Host` | The single `.addin` manifest, assembly-loading boundary, ribbon tab and module discovery. |
| `BimContour.Revit.Abstractions` | The `IBimContourPlugin` contract shared by the host and every module. |
| `BimContour.Revit.Platform`, `BimContour.Revit.HotReload.Core` | Stable hot-reload infrastructure, paths, commands and modeless-window lifetime. Their assembly versions are pinned independently of `DevStamp`. |
| `BimContour.Revit.Ui`, `Ui.Core` | Shared WPF controls, themes, tables, dialogs and settings stores. |
| `BimContour.Revit.Sample`, `Sample.Core` | Reference module layout and tests. |
| `BimContour.Revit.Mcp.Core` | Revit-free MCP protocol, catalogs, profiles, argument validation and bridge state types. |
| `BimContour.Revit.Mcp` | In-process Revit bridge, external-event dispatchers, the ported command kernel and its transaction/approval policy. |
| `BimContour.Revit.Mcp.Server` | `.NET Framework 4.8` stdio MCP server: session discovery, tool listing, protocol negotiation, script compilation and forwarding to the local bridge. |

`*.Core` projects never reference the Revit API. `Directory.Packages.props` is the single place for NuGet versions; Revit-version-sensitive Nice3point packages use `VersionOverride="$(RevitVersion).*"`.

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

ParameterChecker is the complete read-only reference module. Its pure rule engine lives in `BimContour.Revit.ParameterChecker.Core`; the module adapts selected instance parameters, renders a localized filterable results table with selection and settings, and exposes the same rules through a scanned, opt-in MCP skill. Its Core tests run in `make test`. The standalone installer packages Sample, Ribbon Settings, MCP and ParameterChecker only.

## Adding a module or command

Install the template repository once with `dotnet new install .`, then from the generated project root run `pwsh ./tooling/new-module.ps1 -Name MyFeature` and `pwsh ./tooling/new-command.ps1 -Module MyFeature -Name MyCommand`. The scripts wrap `dotnet new`, update the solution and (for a module) add the host project reference needed for output copying and runtime discovery. Commit the generated project files and the host reference. Add help pages to the host manifest and register buttons in the module plugin as needed.
