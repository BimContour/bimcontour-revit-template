# BimContour Revit Template

A starter repository for Autodesk Revit 2022–2027 add-ins. One host add-in loads modules that implement `IBimContourPlugin`. The template includes the shared WPF shell and ribbon infrastructure, Debug hot reload, ribbon settings, the minimal Sample module, the ParameterChecker reference module, the built-in developer dashboard and the optional Revit MCP bridge with its stdio server.

## Requirements

- Windows with .NET SDK 10, PowerShell 7.3+ (`pwsh`) for the CLI/tooling and a matching installed Revit version (2022–2027) for live runs.
- GNU Make, or run the equivalent `dotnet` commands directly.
- Node.js for the XAML pack-URI and CJK lint scripts.

## Install the prebuilt add-in and MCP server

Each [release](https://github.com/BimContour/bimcontour-revit-template/releases) ships `BimContour.Revit.Template.Setup-<version>.exe` for users who want the working add-in without building the source. The installer is per-user (no administrator rights), supports 64-bit Revit 2022–2027, and includes the Sample, Ribbon Settings and ParameterChecker modules, the MCP bridge and its stdio server. It does not include production BimContour modules.

Close Revit, run the installer, then start Revit and open **MCP bridge** on the BimContour ribbon tab. For each year the installer registers `BimContour.Revit.Template.addin` and places its isolated payload under `%APPDATA%\Autodesk\Revit\Addins\<year>\BimContour.Revit.Template`. The MCP window copies a ready client configuration whose command points at that year's `BimContour.Revit.Mcp.Server\BimContour.Revit.Mcp.Server.exe`.

A fresh MCP configuration starts in the read-only **Audit** profile with autostart disabled. Start the bridge explicitly in the MCP window, then connect an MCP client using the configuration copied from that window. Uninstall **BimContour Revit Template** from Windows Settings → Apps.

The template installer uses its own manifest identity and payload folder, so it does not overwrite a production BimContour.Revit installation. Both packages are built from the same host, however: do not enable both add-ins in one Revit session. Existing BimContour Revit Plugins users already have MCP in that package.

## Start a new add-in

From a clone of this template repository install the project and item templates once:

```powershell
dotnet new install .
```

The installation registers three templates:

| Template | Short name | Purpose |
|---|---|---|
| Platform | `bim-revit-platform` | Host, modules, tests, tooling; renames the brand, namespaces, assemblies, settings and bridge discovery folders and generates a new AddInId. |
| Module | `bim-revit-module` | A button on the shared tab, WPF window with its own default geometry, settings, help page and payload smoke test. |
| Command | `bim-revit-command` | A `HotCommand`-based Revit command for an existing module. |

Create a project from the template and build it:

```powershell
dotnet new bim-revit-platform -n Northwind
cd Northwind
pwsh ./tooling/new-module.ps1 -Name WallChecker
pwsh ./tooling/new-command.ps1 -Module WallChecker -Name CheckWalls
make build REVIT=24
```

`new-module.ps1` creates `src\<Name>.Revit.<Module>`, adds it to the `.slnx` solution and adds its `ProjectReference` to the host. `new-command.ps1` adds a command under that module's `Commands` folder. Review the generated starter files, register the new command in the ribbon if it should have a button, and add permanent project references to source control.

The item templates can also be called directly:

```powershell
dotnet new bim-revit-module -n WallChecker --PlatformName Northwind -o src\Northwind.Revit.WallChecker
dotnet new bim-revit-command -n CheckWalls --PlatformName Northwind --Module WallChecker -o src\Northwind.Revit.WallChecker\Commands
```

The platform template sets `PlatformName` to the project name passed with `-n`. The MCP bridge is included by default; set the MSBuild property `BimContourIncludeMcp=false` (or the renamed `NorthwindIncludeMcp=false`) to build a smaller host without MCP or its help files. `BimContourIncludeRibbonSettings=false` removes the settings module in the same way. Sample and the consumer module manifest remain available in every configuration.

## Local CLI

The repository includes a PowerShell 7.3+ entry point. Install the templates once as described above. Start in the template repository and create a sibling project.

```powershell
$bim = (Resolve-Path ./bim.ps1).Path
Set-Location ..
& $bim new platform Northwind
Set-Location Northwind
./bim.ps1 add module WallChecker
./bim.ps1 add command CheckWalls -Module WallChecker
./bim.ps1 doctor -Revit 2024
./bim.ps1 build -Revit 2024
./bim.ps1 test
./bim.ps1 package [-Project path] [-Version 1.0.0] [-Revit 2024] [-Output dir] [-Json]
./bim.ps1 upgrade -Version 1.1.0 [-Project path] [-Preview|-Apply] [-Json]
./bim.ps1 profile [-List] [-Name default|minimal] [-Enable id,id] [-Disable id] [-Json]
```

The generated module adds a button to the shared platform tab's Main panel, a modeless WPF window, localized-name help folder and a PowerShell smoke test for the staged Release payload. Additional commands (`bim.ps1 add command`) need their own ribbon registration. The CLI calls the existing scripts and Make targets.

Run `./bim.ps1 doctor -Json` to inspect all supported years. It checks SDK selection, default Revit installation folders, per-user and machine registrations, missing or duplicate host assemblies and local MCP discovery records. It never connects to the bridge. A running process does not guarantee a responsive session. Errors return exit code 1. A stopped optional bridge is informational.

### Try hot reload

The complete walkthrough, including when to choose a single add-in instead of this host, is in [docs/FIRST-RUN.md](docs/FIRST-RUN.md). The short version:

1. Run `./bim.ps1 deploy -Revit 2024` once. This updates your per-user add-in registration. Start Revit and open **WallChecker** on the shared **Northwind** tab in the **Main** group.
2. Run `./bim.ps1 watch -Revit 2024` in the project directory. Watch waits for edits before deploying.
3. Change a label in `DocumentView.xaml` and the document-title expression in `WallCheckerPlugin.cs`. Save both files. Watch groups rapid edits, builds first and skips deployment on compilation errors.
4. After a successful deployment, reopen **WallChecker** from the original ribbon button. Verify both changes in the same Revit process. Use Ctrl+C to stop watching.
5. Open **Developer dashboard** on the same tab. Before reopening, the module shows loaded stamp `#1`, latest stamp `#N` and *Update ready*; after reopening it shows *Hot-reloaded*, loaded and latest `#N`, version `0.0.0.N` and a DLL path in the newer deploy folder. The [verification record](docs/V0.2-VERIFICATION.md) captures an actual run.

Restart Revit after changing the host, platform, abstractions, hot reload runtime, existing ribbon registration or shared build inputs. Watch monitors source files under `src` and root build configuration and warns about files it recognizes as restart-requiring. Run tests separately.

### Developer dashboard

The host's **Developer dashboard** button opens a modeless diagnostics window that refreshes once per second while visible. Only tables whose values changed are rebuilt, so row selection and automation peers stay stable between real state changes. It shows host startup timings, loaded and latest stamps with DLL paths, hot reload state and restart guidance, failures recorded by the host or loader, registered modeless windows and the host/hot-reload/exception logs. The footer separates transient action messages from **Updated at**, which is the completion time of the last actual snapshot. Eligible module commands can be run again through an external-event Revit API context and the normal newest-build route; availability is checked with `IExternalCommandAvailability` when implemented. Diagnostics are in-memory and read-only. See [docs/FIRST-RUN.md](docs/FIRST-RUN.md#diagnose-what-is-loaded) for the exact semantics.

### ParameterChecker reference module

**ParameterChecker** is the complete reference feature on the shared **Parameters** panel. Its **Parameter checker** button checks selected elements for missing or empty required parameters and configured placeholder values, presents a localized (English/Russian) filterable results table, selects offending elements back in Revit, persists editable rules and window geometry, and opens localized help. The pure rule engine is `BimContour.Revit.ParameterChecker.Core` with TUnit tests. When MCP is present, the same rules are exposed as the read-only skill `parameter_checker.check` (`skill_parameter_checker_check`); it is disabled until explicitly enabled in **MCP → Skills**. **Set parameter** is the reference write operation: it collects typed input and conflict policy, runs a rollback preview, opens the WPF review (counts, before/proposed rows, incomplete-coverage warning, Locate, export, exclusions/recompute, explicit Approve), commits only after review, rejects stale previews and is exposed to MCP only as the strict-preview tool `bim_op_parameterchecker_set_text_parameter`. **Operation history** shows the redacted local log of ribbon/MCP runs. The module has no compile-time reference to MCP and its buttons work when the host is built without it. See [Typed operations](docs/OPERATIONS.md), [Model changes](docs/MODEL-CHANGES.md) and the [English help](src/BimContour.Revit.ParameterChecker/docs-for-user/en/01.%20Getting%20started.md). Keep Sample as the minimal layout reference; use ParameterChecker as the complete feature reference.

### Shared operations

New model-changing business logic is implemented once as a typed operation (`BimContour.Revit.Operations.Core` and the Revit adapter in `Platform`) and dispatched through the shared policy from a hot-reload-compatible ribbon command, tests and an explicitly opted-in MCP tool. The dispatcher owns validation, document and permission checks, edit-constraint preflight, one transaction per write, rollback previews with normalized change sets, stale-preview rejection, cancellation at safe boundaries, read-back verification, audit and redacted local history. MCP write operations always require a real rollback preview (`dryRun: true`) followed by a single-use, input- and document-bound approval token; the default Audit profile stays read-only. ParameterChecker demonstrates the full path, including the WPF review. See [docs/OPERATIONS.md](docs/OPERATIONS.md), [docs/MODEL-CHANGES.md](docs/MODEL-CHANGES.md) and [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

### Repository coding-agent skill

[`.agents/skills/bimcontour-module-author/SKILL.md`](.agents/skills/bimcontour-module-author/SKILL.md) covers modules, commands, windows, MCP skills, tests, diagnostics, review and explicit release preparation. It is shared by Codex and other Agent Skills-compatible tools; `.dsh/skills/bimcontour-module-author/SKILL.md` is the pointer for DSH. The canonical skill and its references also ship in generated projects (brand names are renamed by the template).

## Build and develop

Use Windows with .NET SDK 10 and GNU Make. Run `make build REVIT=24` to compile without installing, `make test` for the Core tests, or `make deploy REVIT=24` to deploy a versioned Debug build. Open Revit once to load the host, then reopen a module from the ribbon after each deployment. Changes to the stable host or hot reload runtime require restarting Revit.

Use `src/BimContour.Revit.Sample` as a starting point for a module. Give the module its own project and ribbon button and add a project reference and help content to the host. Only the host owns an `.addin` manifest.

Generated projects use their own settings directory (`%PUBLIC%\Documents\<Platform>`), bridge discovery directory (`%LOCALAPPDATA%\<Platform>\bridges`) and manifest identity. The template can therefore be installed next to BimContour or another generated add-in without sharing mutable state. Debug `Clean` no longer deletes entries under the real Revit Addins folder; remove an old development deployment explicitly when it is no longer needed.

## Consume the platform

The production modules and installer are in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). That repository pins this repository as the `template/` Git submodule. Its solution builds the template and the modules together so the Debug payload shares one build stamp and one contract assembly.

The host can import a module manifest passed as the MSBuild property `BimContourPluginManifest`. A checkout at `template/` automatically uses `BimContour.PluginModules.props` in its parent repository when the file exists. Use `$(MSBuildThisFileDirectory)` in the manifest for its project and help paths. Use a `ProjectReference` for each module and `Content` items with `LinkBase`, `CopyToOutputDirectory`, `CopyToPublishDirectory`, and `PublishDirectory` for its help pages, following the Sample entries in the host project.

## MCP server

`BimContour.Revit.Mcp` runs in Revit and `BimContour.Revit.Mcp.Server` exposes the stdio connection. Build the standalone MCP server with `dotnet publish src/BimContour.Revit.Mcp.Server -c Release`. The Revit bridge uses session discovery and exposes command controls in its window.

### Safe first run

- A fresh settings file starts in the read-only **Audit** profile with autostart disabled. Open the MCP window and start the bridge explicitly.
- A corrupt settings file is never promoted to more rights: loading falls back to read-only Audit defaults and logs the reason. Saves are atomic and the previous file is kept as `settings.json.bak`; inspect that backup when diagnosing the original file.
- C# execution (`send_code`) is off at every startup and must be enabled explicitly for the current Revit session. Selecting Power mode or another profile never turns it on by itself.
- The stdio server negotiates only explicitly supported MCP protocol revisions (`2025-11-25`, `2025-06-18`, `2025-03-26`, `2024-11-05`) and returns a supported fallback for an unknown revision. Its tool catalog is refreshed when the command schema, permissions or the per-session code capability changes.

The server selects a single live bridge automatically only at startup. If that bridge disappears, or if several bridges were open and only one remains, the selection stays empty until `select_bridge` is called. A model write is bound to the document instance reported by `bridge_status`; switch models only after inspecting `bridge_status` again. A direct JSON-RPC client must pass the returned `documentId` at the top level of every modifying request. The stdio server does this automatically.

### Preview and confirmation

Typed operation tools (`bim_op_*`) always use strict approval for model writes, regardless of the legacy `mutationMode` setting described below. Their `dryRun` rolls back one dispatcher-owned transaction and returns `previewKind: "rollback"`, `data.approvalToken` and `data.approvalExpiresAt`; repeat the same input on the same active document with `approvalToken` to commit. A missing token is `approval_required`; expired, reused, changed-input or wrong-document tokens are `approval_mismatch`; a token on a read-only or preview request is `approval_unsupported`. Existing ported `revit_*` tools and read-only skills retain their behavior.

Ported `revit_*` tools perform a real transaction preview. Pass `dryRun: true` or call `preview_command`/`invoke_command` with `dryRun`; a preview executes inside a transaction and rolls it back. Responses distinguish:

- `previewKind`: `rollback` for a real rolled-back preview, `description` for legacy command estimates that were not executed, `skipped` for a UI action not run, or `none` for a normal call.
- `executed`: whether the command body ran.
- `committed`: whether its transaction was committed. A preview always has `committed: false`.

Legacy commands without a rollback implementation keep their argument-based estimate and report `previewKind: "description"`, `executed: false`, `committed: false`. With `mutationMode: "preview_required"` in `revit-mcp-audit.json`, only commands that can consume the kernel's single-use approval token are allowed to write; direct legacy and skill writes are refused rather than bypassing approval.

When `revit_batch` runs with `stopOnError: false`, each write step has its own `SubTransaction`. A step that fails after changing a parameter is rolled back; the other steps commit together. The response has `ok: false`, `partial: true`, `committed: true` (the outer transaction committed), plus `executedSteps`, `committedSteps` and `failedSteps`. The stdio server marks any `ok: false` or `hadFailures: true` envelope as an MCP tool error while preserving the structured content.

Element ids are parsed as signed 64-bit values. Revit 2024+ accepts positive 64-bit ids; Revit 2022–2023 reject values above `Int32.MaxValue` before calling the 32-bit `ElementId` constructor. Zero, negative service ids, malformed strings and repeated ids are reported separately by `delete_element`. A mixed request containing any invalid or missing id deletes nothing. Successful deletion reports `requestedIds`, `deletedIds` and `dependentIds` after `TransactionStatus.Committed`; a rolled-back commit is an error.

## Tests

In the original template checkout, run `pwsh -File tooling/test-template.ps1 -Revit 24` to reproduce one year of the generated-platform CI matrix. It creates a temporary Northwind project, compiles a stamped Debug host without MCP and stages a sealed Release host with MCP, ParameterChecker and localized module help. It checks that the expected modules are present, that the generated host's optional MCP build excludes MCP binaries while keeping generated and reference modules, and that installer inputs are intact without installing or publishing a release. The generator test and its workflow are excluded from generated projects.

Run `./tooling/test-doctor.ps1` and `./tooling/test-watch.ps1` to check CLI behavior using temporary fixtures without touching active add-ins.

```powershell
make test                 # Core tests (no Revit process required)
make test-revit REVIT=24  # Sample and MCP transaction tests inside the Revit API context
make format-check
make lint-xaml
make lint-cjk
```

The Core suite includes the typed-operation registry, schema/binder, dispatcher, rollback/cancellation, read-back and strict MCP approval policy; v0.4 preview diffs, stale-preview rejection, preflight abort/skip/review policies, exclusions, change-set export, redacted history/retention and unknown-outcome handling; the ParameterChecker rule engine and text-edit validation; progress cancellation/repeated-run state; and hot-reload locator helpers. It also includes a fake TCP bridge driving the stdio server through its streams plus ElementId parsing and settings safety. The Revit-hosted tests under `tests/BimContour.Revit.Sample.Tests` now include temporary-document/element-builder/assertion fixtures and live operation tests for diffs, preflight, rollback and two-document MCP approval. They require a licensed running Revit (`tooling/test-revit-live.ps1 -Revit <year>` on a self-hosted runner); consult [docs/V0.2-VERIFICATION.md](docs/V0.2-VERIFICATION.md), [docs/V0.3-VERIFICATION.md](docs/V0.3-VERIFICATION.md) and [docs/V0.4-VERIFICATION.md](docs/V0.4-VERIFICATION.md) for checks actually run and what was not run.

Release builds are compiled for all supported years with:

```powershell
foreach ($v in 22..27) { dotnet build BimContour.Revit.slnx -c Release.R$v -p:PublishAddin=false -p:DeployAddin=false -p:LaunchRevit=false }
```

The [release workflow](.github/workflows/release.yml) runs on `v*` tags or by manual `workflow_dispatch` with a `version` input. It builds and seals the add-in for each year, publishes the MCP stdio server, compiles the Inno Setup installer from [installer/BimContour.Revit.Template.Setup.iss](installer/BimContour.Revit.Template.Setup.iss), and attaches the executable to the GitHub Release. For a manual release the tag is created only after every artifact has been produced. Optional Authenticode signing uses the `CODE_SIGNING_PFX_BASE64` and `CODE_SIGNING_PFX_PASSWORD` repository secrets and is skipped when they are absent.

## SDK packages and analyzers

For versioned consumers the repository also produces a local/private NuGet feed: `make package-sdk` runs [pack-sdk.ps1](tooling/package/pack-sdk.ps1) and writes SDK, analyzer, template and `-rNN` shared-library packages to `artifacts/packages`. A minimal module project uses `<Project Sdk="BimContour.Revit.Sdk/1.0.0">` and selects the Revit target with `<RevitYear>24</RevitYear>` or `-p:RevitYear=24`; the SDK brings compatible packages, analyzers, Revit/Nice3point references, WPF, ILRepack sealing and deployment targets. `make test-sdk` packs the feed and builds a clean external consumer for Revit 22–27. See [docs/SDK.md](docs/SDK.md) for the package/version scheme and source/submodule preservation, and [docs/ANALYZERS.md](docs/ANALYZERS.md) for diagnostics BIMC001–BIMC010, the transaction code fix, examples and heuristic limits. `bim package` and `bim upgrade` make module packaging and version upgrades reviewable; `make test-upgrade` covers preview, apply, conflicts and idempotency. External nuget.org publication is a separate manual workflow with dry-run preflight and a scoped `NUGET_API_KEY` secret; see [docs/PUBLISHING.md](docs/PUBLISHING.md).

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for component boundaries and command execution, and [docs/FIRST-RUN.md](docs/FIRST-RUN.md) for the developer workflow and live verification guidance.
