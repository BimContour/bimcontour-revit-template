# Tests, hot reload and diagnostics

## Test layers

| Layer | Location | Command | Requires Revit |
|---|---|---|---|
| Pure Core unit tests | `tests/BimContour.Revit.<Feature>.Core.Tests` | `dotnet test <csproj> -c Debug` or `make test` | No |
| Revit-hosted TUnit tests | `tests/BimContour.Revit.Sample.Tests` | `dotnet test <csproj> -c Debug.R24` / `make test-revit REVIT=24` | Running installed Revit |
| CLI fixtures | `tooling/test-doctor.ps1`, `tooling/test-watch.ps1` | `pwsh -File ./tooling/test-doctor.ps1` | No |
| Generated platform/package matrix | original checkout `tooling/test-template.ps1` | `pwsh -File ./tooling/test-template.ps1 -Revit 24` | No |

`make test` is the canonical Core list; new Core test projects must be added to the `test` recipe.
Core test projects target `net10.0`, use TUnit, reference only the Core project and use plain
`[Test]` methods with `await Assert.That(...)`. Cover clean input, missing/empty/null values,
trimming and case-insensitivity, duplicates, boundaries, malformed input and empty rules. Test
rule decisions, not WPF or Revit wrappers, in Core. Plugin-specific Core suites, including the
production parameter checker, live with their plugins in the production repository.

The original-template generator test creates an isolated temporary Northwind project, runs the CLI
module/command scaffolding, compiles a stamped Debug host without MCP and stages a sealed Release
payload with the MCP server. It asserts independent manifest identities, renamed contracts, module
help and installer inputs without installing or publishing. It is excluded from generated projects.
Generated projects use the running Revit only for `make test-revit`.

## Build and format gates

```powershell
make build REVIT=24
make test
make lint-xaml
make lint-cjk
make format-check
```

`make build` compiles Debug.R24 without launching Revit. `make format-check` expects restored assets
and may need `make build REVIT=24` first. The repository requires PowerShell 7.3+ (`pwsh`) for
`bim.ps1` and tooling scripts; GNU Make's own recipes use the installed PowerShell. Tooling test
fixtures use temporary directories and must not touch active `%APPDATA%\Autodesk\Revit\Addins`.

## Hot reload contract

- `make build REVIT=24` compiles only.
- `make deploy REVIT=24` / `pwsh -File ./bim.ps1 deploy -Revit 2024` builds and updates the
  per-user add-in manifest to a fresh timestamped folder. This modifies the real user's add-in
  registration; do it only for an explicit developer workflow test.
- `make watch REVIT=24` / `./bim.ps1 watch -Revit 2024` first takes a source snapshot, waits for
  changes under `src` or root `*.props`, `*.targets`, `*.slnx`, `global.json`, debounces rapid saves,
  then calls `make build` followed by `make deploy`. It skips deployment when the build fails, so the
  last successful deployment remains registered. It ignores `bin`, `obj`, `.git`, `.vs`,
  `TestResults` and junctions. Run tests separately.
- Debug module/Core/Ui assemblies get `AssemblyName` and `AssemblyVersion` suffixes from `DevStamp`.
  Host, Abstractions, Platform, HotReload.Core, Operations.Core and tests stay stable. Release is never stamped.
- A ribbon click uses `HotReloadRuntime.TryRunNewest`: it finds the newest stamped build of that
  module, starts its plugin on first load and runs its `HotCommand`. Reopen the command from the
  ribbon. A new module in a newer versioned deploy is loaded on Idling; existing ribbon registrations
  cannot be added by hot reload.
- Restart Revit after changing Host, Platform, Abstractions, HotReload.Core, a root build file, or
  ribbon registration. A failed source build or hot load leaves the previously running module in
  place. `watch.ps1` flags the path categories it can recognize, but reviewers must still judge
  semantic changes to shared stable contracts.

Typed operations have their own Revit-free Core suite: duplicate ids and owner generations,
invalid arguments and schema binding, read-only/write/rollback/commit/read-back, cancellation before
execution and at the commit boundary, MCP strict approval (missing, wrong document, changed input,
expired, reused, unsupported), audit and catalog exposure. The operation registry stores a lease
per owner generation so a hot-reloaded module replaces its operations atomically. Live ribbon
cancellation, rollback in a real Revit document and the WPF progress/dialog still require a Revit
session; report them as live follow-ups when no Revit is running.

## Developer dashboard and logs

The built-in **Developer dashboard** button is on the shared **Main** group. Its **Overview** shows
host version/assembly/location, startup timestamps in milliseconds (plugins scanned, ribbon ready,
UIApplication delivered, startup completed), deployment mode, roots and counts. **Modules** lists
loaded modules, loaded stamp, latest stamp on disk, build status, version and DLL path; **Run**
invokes an eligible module command through `HotReloadRuntime` in an external-event API context and
respects `IExternalCommandAvailability`. Pending modules and modules with no suitable `HotCommand`
are not runnable. **Load failures** combines host load/reflection/construction/startup errors and
hot-loader failures. **Windows** reads `ModelessWindowRegistry.GetOpenWindows()` and distinguishes
visible from hidden registered windows. **Logs** exposes host, hot reload and exception logs and
their folder.

Logs live under `%PUBLIC%\Documents\BimContour\Host\logs`:

- `BimContour.Revit.Host.log` — startup, plugin load and failures;
- `BimContour.HotReload.log` — hot loader messages;
- `BimContour.Exceptions.log` — deduplicated first-chance managed exceptions.

Diagnostics are best-effort and must never throw into Revit. `HotReloadLocator.FindLatestModuleAssemblies`
and scan/build lists are pure and covered by tests. `HostDiagnostics` and loader snapshots are
in-memory only; they describe the current session. For a live check: deploy two stamps, confirm the
dashboard changes from startup stamp to hot-loaded stamp after reopening the ribbon button, introduce
a failing hot-load/build and confirm it is listed while the old window/module still works, then
confirm replaced module windows leave the registry and newly opened windows appear. State the Revit
version and exact scenarios actually exercised. If Revit is unavailable or unlicensed, report those
live checks as not run rather than inferring success from a build.
