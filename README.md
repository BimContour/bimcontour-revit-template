# BimContour Revit Template

A starter repository for Autodesk Revit 2022–2027 add-ins. One host add-in loads modules that implement `IBimContourPlugin`. The template includes the shared WPF shell and ribbon infrastructure, Debug hot reload, ribbon settings, the minimal Sample module, the built-in developer dashboard and the optional Revit MCP bridge with its stdio server.

Parameter checking and other product features are plugins, not part of this template. They live in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). See [Choosing a Revit development loop](docs/DEVELOPMENT-LOOP.md) for when this modular host is a better fit than a single add-in or another Revit toolkit.

## Try the released add-in

Each [release](https://github.com/BimContour/bimcontour-revit-template/releases) ships `BimContour.Revit.Template.Setup-<version>.exe` for trying the working host without building the source. It is per-user, needs no administrator rights and supports 64-bit Revit 2022–2027.

**Do not enable this template and production BimContour.Revit add-ins in the same Revit session.** The installer uses its own manifest identity and payload folder under `%APPDATA%\Autodesk\Revit\Addins\<year>\BimContour.Revit.Template`, so it does not overwrite a production installation. Both packages still use the same host code. Close Revit, temporarily disable the production host if both are installed, and test only one of them per session. Users of BimContour Revit Plugins already have MCP and the production plugins in that package and do not need this template's installer.

1. Close Revit.
2. Download `BimContour.Revit.Template.Setup-<version>.exe` from the release and run it.
3. Start Revit and open a disposable model. The installed modules add the **BimContour** tab with **Developer dashboard**, **MCP bridge** and **Ribbon settings**. Sample loads as the minimal module reference.
4. To remove the test add-in, close Revit and uninstall **BimContour Revit Template** from Windows Settings → Apps. Re-enable any production host you disabled for the test.

The v1.0.0 installer predates the removal of the old ParameterChecker module from the template. Its live checks are recorded separately in [the v1.0.0 first-run verification](docs/V1.0.0-FIRST-RUN-VERIFICATION.md); use the current source for the reduced module set.

A fresh MCP configuration starts in the read-only **Audit** profile with autostart disabled. Open **MCP bridge**, start it explicitly, then connect an MCP client using the configuration copied from that window. Its command points at that year's `BimContour.Revit.Mcp.Server\BimContour.Revit.Mcp.Server.exe`.

## Develop a renamed platform

You need Windows with .NET SDK 10, PowerShell 7.3+ (`pwsh`) and GNU Make (or the equivalent `dotnet` commands). A matching installed Revit version is required only to deploy and run inside Revit; Node.js is required only for the XAML pack-URI and CJK lint scripts.

From a clean clone of this template, generate a `Northwind` platform beside the checkout, add a wired `WallChecker` module, then diagnose, build and deploy it:

```powershell
dotnet new install .
$bim = (Resolve-Path ./bim.ps1).Path
Set-Location ..
& $bim new platform Northwind
Set-Location Northwind
./bim.ps1 add module WallChecker
./bim.ps1 doctor -Revit 2024
./bim.ps1 build -Revit 2024
./bim.ps1 deploy -Revit 2024
```

`dotnet new install .` registers the platform and item templates once. To keep that registration separate from your normal template cache, set `DOTNET_CLI_HOME` to an empty temporary directory before the first command. The sibling `Northwind` directory must not exist yet.

`add module WallChecker` creates `src\Northwind.Revit.WallChecker`, adds it to the solution and references it from the host. The module already registers its **WallChecker** button in the **Main** group of the shared **Northwind** tab, with a modeless WPF window, its own default geometry, settings, localized help folder and a payload smoke test. Only the host owns an `.addin` manifest.

Start Revit 2024, open a disposable model and click **Northwind → Main → WallChecker** first. The window shows the active document title. `doctor` only reads installations and diagnostics, `build` compiles without deploying, and `deploy` updates your per-user registration for a Debug iteration.

The complete walkthrough, including choosing a starting point and diagnosing what loaded, is in [docs/FIRST-RUN.md](docs/FIRST-RUN.md). The [v1.0.0 verification record](docs/V1.0.0-FIRST-RUN-VERIFICATION.md) lists the versions and scenarios actually exercised.

### Try hot reload

1. With Revit and the WallChecker window open, run `./bim.ps1 watch -Revit 2024` in the `Northwind` directory. Watch waits for edits before deploying.
2. Change the document-title expression in `WallCheckerPlugin.cs` and a label in `DocumentView.xaml`, then save both files.
3. Watch groups rapid edits, builds the whole solution first and skips deployment on compilation errors. After a successful deployment, reopen **WallChecker** from the original ribbon button without restarting Revit. Both changes appear together.
4. Open **Developer dashboard** on the shared tab. Before reopening, the module shows its loaded stamp `#1`, latest stamp `#N`, *Update ready* and version `1.0.0.N`; after reopening it shows *Hot-reloaded* with loaded and latest `#N` and the newer DLL path. Use Ctrl+C to stop watching. Run tests separately.

Restart Revit after changing the host, platform, abstractions, hot reload runtime, an existing ribbon registration, a profile or shared build inputs. Watch monitors source files under `src` and root build configuration and warns about files it recognizes as restart-requiring.

The [v0.2 live record](docs/V0.2-VERIFICATION.md) is historical evidence from a generated platform built before the v1.0 manifests and local-version fix; it shows the workflow but is not evidence for the current release. Use the [v1.0.0 record](docs/V1.0.0-FIRST-RUN-VERIFICATION.md) for the versions tested against the release tag.

### Add another ribbon command

This optional example is separate from the first run. The command generator creates source only; it does not add a button, a project reference or a deployment change.

```powershell
./bim.ps1 add command CheckWalls -Module WallChecker
```

Register the new command explicitly in `src\Northwind.Revit.WallChecker\WallCheckerPlugin.cs`. Add this before `OnStartup` returns, after the existing `ShowDocumentCommand` registration:

```csharp
var command = typeof(CheckWallsCommand);
if (!NorthwindPanel.HasPushButton<CheckWallsCommand>(panel))
{
    panel.AddItem(new PushButtonData(
        command.FullName,
        isRussian ? "Проверить стены" : "Check walls",
        command.Assembly.Location,
        command.FullName));
}
```

Then deploy and restart Revit, because ribbon buttons belong to the startup registration:

```powershell
./bim.ps1 deploy -Revit 2024
```

Close and reopen Revit. The new **Check walls** button appears in the **Main** group and opens its task dialog. Editing only the command body or the module's XAML keeps the normal hot-reload loop; adding or changing a ribbon button requires this restart. The same pattern works with the direct item templates.

### Templates and CLI reference

The install registers three templates:

| Template | Short name | Purpose |
|---|---|---|
| Platform | `bim-revit-platform` | Host, modules, tests and tooling; renames the brand, namespaces, assemblies, settings and bridge discovery folders and generates a new AddInId. |
| Module | `bim-revit-module` | A button on the shared tab, modeless WPF window with default geometry, settings, help page and payload smoke test. |
| Command | `bim-revit-command` | A `HotCommand`-based Revit command for an existing module; ribbon registration is manual. |

Inside an already generated `Northwind` project, the direct item-template examples are:

```powershell
dotnet new bim-revit-module -n WallChecker --PlatformName Northwind -o src\Northwind.Revit.WallChecker
dotnet new bim-revit-command -n CheckWalls --PlatformName Northwind --Module WallChecker -o src\Northwind.Revit.WallChecker\Commands
```

The platform template sets `PlatformName` to the project name passed with `-n`. The MCP bridge is included by default; set `BimContourIncludeMcp=false` (or the renamed `NorthwindIncludeMcp=false`) to build a smaller host without MCP or its help files. `BimContourIncludeRibbonSettings=false` removes the settings module in the same way. Sample and the consumer module manifest remain available in every configuration.

Runnable examples in a generated project:

```powershell
./bim.ps1 doctor -Revit 2024
./bim.ps1 test
./bim.ps1 profile -List
```

The full command syntax, where brackets mark optional arguments, is:

| Command | Syntax |
|---|---|
| Package | `./bim.ps1 package [-Project path] [-Version 1.0.0] [-Revit 2024] [-Output dir] [-Json]` |
| Upgrade | `./bim.ps1 upgrade -Version 1.1.0 [-Project path] [-Preview\|-Apply] [-Json]` |
| Profile | `./bim.ps1 profile [-List] [-Name default\|minimal] [-Enable id,id] [-Disable id] [-Json]` |

Run `./bim.ps1 doctor -Json` to inspect all supported years. It checks SDK selection, default Revit installation folders, per-user and machine registrations, missing or duplicate host assemblies and local MCP discovery records. It never connects to the bridge. Errors return exit code 1; a stopped optional bridge is informational.

### Developer dashboard

The host's **Developer dashboard** button opens a modeless diagnostics window that refreshes once per second while visible. Only tables whose values changed are rebuilt, so row selection and automation peers stay stable between real state changes. It shows host startup timings, loaded and latest stamps with DLL paths, hot reload state and restart guidance, failures recorded by the host or loader, registered modeless windows and the host/hot-reload/exception logs. The footer appears only for action messages and errors. Eligible module commands can be run again through an external-event Revit API context and the normal newest-build route; availability is checked with `IExternalCommandAvailability` when implemented. Diagnostics are in-memory and read-only. See [docs/FIRST-RUN.md](docs/FIRST-RUN.md#diagnose-what-is-loaded) for the exact semantics.

### Shared operations

New model-changing business logic is implemented once as a typed operation (`BimContour.Revit.Operations.Core` and the Revit adapter in `Platform`) and dispatched through the shared policy from a hot-reload-compatible ribbon command, tests and an explicitly opted-in MCP tool. The dispatcher owns validation, document and permission checks, edit-constraint preflight, one transaction per write, rollback previews with normalized change sets, stale-preview rejection, cancellation at safe boundaries, read-back verification, audit and redacted local history. MCP write operations always require a real rollback preview (`dryRun: true`) followed by a single-use, input- and document-bound approval token; the default Audit profile stays read-only. The shared UI provides the review window, progress and operation history used by plugins; concrete operations ship with their plugins in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). See [docs/OPERATIONS.md](docs/OPERATIONS.md), [docs/MODEL-CHANGES.md](docs/MODEL-CHANGES.md) and [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

### Repository coding-agent skill

[`.agents/skills/bimcontour-module-author/SKILL.md`](.agents/skills/bimcontour-module-author/SKILL.md) covers modules, commands, windows, MCP skills, typed operations, tests, diagnostics, review and explicit release preparation. It is shared by Codex and other Agent Skills-compatible tools; `.dsh/skills/bimcontour-module-author/SKILL.md` is the pointer for DSH. The canonical skill and its references also ship in generated projects (brand names are renamed by the template).

## Build and develop

Use Windows with .NET SDK 10 and GNU Make. Run `make build REVIT=24` to compile without installing, `make test` for the Core tests, or `make deploy REVIT=24` to deploy a versioned Debug build. Open Revit once to load the host, then reopen a module from the ribbon after each deployment. Changes to the stable host or hot reload runtime require restarting Revit.

Use `src/BimContour.Revit.Sample` as the starting point for a module. Give the module its own project and ribbon button and add a project reference and help content to the host. Only the host owns an `.addin` manifest.

Generated projects use their own settings directory (`%PUBLIC%\Documents\<Platform>`), bridge discovery directory (`%LOCALAPPDATA%\<Platform>\bridges`) and manifest identity. Debug `Clean` no longer deletes entries under the real Revit Addins folder; remove an old development deployment explicitly when it is no longer needed.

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

In the original template checkout, run `pwsh -File tooling/test-template.ps1 -Revit 24` to reproduce one year of the generated-platform CI matrix. It creates a temporary Northwind project, compiles a stamped Debug host without MCP and stages a sealed Release host with MCP and localized module help. It checks the expected module set, that ParameterChecker is absent from the template payload, that the optional MCP build excludes MCP binaries while keeping generated modules, and that installer inputs are intact without installing or publishing a release. The generator test and its workflow are excluded from generated projects.

Run `./tooling/test-doctor.ps1` and `./tooling/test-watch.ps1` to check CLI behavior using temporary fixtures without touching active add-ins.

```powershell
make test                 # Core tests (no Revit process required)
make test-revit REVIT=24  # Revit-hosted fixture and transaction tests
make format-check
make lint-xaml
make lint-cjk
```

The Core suite includes typed-operation registry, schema/binder, dispatcher, rollback/cancellation, read-back, strict MCP approval, preview diffs, stale rejection, preflight policies, exclusions, export, redacted history/retention and unknown outcomes; progress cancellation/repeated-run state; hot-reload locator helpers; a fake TCP bridge driving the stdio server; ElementId parsing and settings safety. It no longer contains plugin-specific tests: concrete plugins and their Core suites live in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins).

The Revit-hosted project under `tests/BimContour.Revit.Sample.Tests` provides throwaway-document, element-builder and assertion fixtures, a Sample smoke test and MCP transaction-safety tests. Run it against a licensed Revit with `pwsh -File tooling/test-revit-live.ps1 -Revit 24`. Skipped live checks are reported separately from Core and build results. Consult [docs/V0.2-VERIFICATION.md](docs/V0.2-VERIFICATION.md), [docs/V0.4-VERIFICATION.md](docs/V0.4-VERIFICATION.md), [docs/V1.0-VERIFICATION.md](docs/V1.0-VERIFICATION.md) and [the current first-run record](docs/V1.0.0-FIRST-RUN-VERIFICATION.md) for what each run actually covered.

Release builds are compiled for all supported years with:

```powershell
foreach ($v in 22..27) { dotnet build BimContour.Revit.slnx -c Release.R$v -p:PublishAddin=false -p:DeployAddin=false -p:LaunchRevit=false }
```

The [release workflow](.github/workflows/release.yml) runs on `v*` tags or by manual `workflow_dispatch` with a `version` input. It builds and seals the add-in for each year, publishes the MCP stdio server, compiles the Inno Setup installer from [installer/BimContour.Revit.Template.Setup.iss](installer/BimContour.Revit.Template.Setup.iss), and attaches the executable to the GitHub Release. For a manual release the tag is created only after every artifact has been produced. Optional Authenticode signing uses the `CODE_SIGNING_PFX_BASE64` and `CODE_SIGNING_PFX_PASSWORD` repository secrets and is skipped when they are absent.

## SDK packages and analyzers

For versioned consumers the repository also produces a local/private NuGet feed: `make package-sdk` runs [pack-sdk.ps1](tooling/package/pack-sdk.ps1) and writes SDK, analyzer, template and `-rNN` shared-library packages to `artifacts/packages`. A minimal module project uses `<Project Sdk="BimContour.Revit.Sdk/1.0.0">` and selects the Revit target with `<RevitYear>24</RevitYear>` or `-p:RevitYear=24`; the SDK brings compatible packages, analyzers, Revit/Nice3point references, WPF, ILRepack sealing and deployment targets. `make test-sdk` packs the feed and builds a clean external consumer for Revit 22–27. See [docs/SDK.md](docs/SDK.md) for the package/version scheme and source/submodule preservation, and [docs/ANALYZERS.md](docs/ANALYZERS.md) for diagnostics BIMC001–BIMC010, the transaction code fix, examples and heuristic limits. `bim package` and `bim upgrade` make module packaging and version upgrades reviewable; `make test-upgrade` covers preview, apply, conflicts and idempotency. External nuget.org publication is a separate manual workflow with dry-run preflight and a scoped `NUGET_API_KEY` secret; see [docs/PUBLISHING.md](docs/PUBLISHING.md).

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for component boundaries and command execution, and [docs/FIRST-RUN.md](docs/FIRST-RUN.md) for the developer workflow and live verification guidance.
