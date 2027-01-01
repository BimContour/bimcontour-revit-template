# First run and live hot reload

This guide takes a new contributor from a clean checkout to a running renamed platform, a working module and a command-and-XAML hot reload in one Revit session. The [v0.2 verification record](V0.2-VERIFICATION.md) states which parts were exercised on the implementation machine and what remains environment-dependent.

## Choose the right starting point

| Starting point | Best for | What you get | Trade-offs |
|---|---|---|---|
| **Single add-in** (a small Nice3point `revit-addin` project or a plain SDK project) | One tool, one development team, a narrow feature that ships as one DLL | Direct `IExternalCommand`/`IExternalApplication`, the smallest project graph, straightforward debugging | No shared module host, no independent module deployment, and you own ribbon/theme/settings infrastructure |
| **Nice3point Revit templates** (`dotnet new install Nice3point.Revit.Templates`) | Starting a standard Revit add-in or solution without BimContour conventions | SDK project layout, versioned configurations, hosting and test scaffolding chosen by the templates | No BimContour host contract, shared WPF toolkit, stamped hot reload, generated installer or ParameterChecker reference |
| **BimContour modular host** (this repository or `dotnet new bim-revit-platform`) | Several features that should load into one host and share theme, tables, settings, help and optional MCP | One manifest, independently discovered modules, Debug hot reload, shared UI, developer dashboard, optional MCP and installer pipeline | Modules follow `IBimContourPlugin`/`HotCommand`; stable platform changes and existing ribbon registrations need a Revit restart; Release builds are sealed and not stamped |

Choose the modular host when the platform features save more work than the contract costs. A tiny one-button tool is usually simpler as a single add-in. Production modules built on this host live in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins); they are not part of this template's release.

## Prerequisites

- Windows with .NET SDK 10 (the repository's `global.json` selects the 10.0 feature band) and the matching Revit year for live checks. Compiling does not require a running Revit; `doctor` can tell you which supported years are installed.
- PowerShell 7.3 or newer as `pwsh` for `bim.ps1` and the tooling scripts. GNU Make is optional if you invoke the equivalent `dotnet` commands; it is used by `bim.ps1 build|deploy|test` and CI recipes.
- Node.js only for the XAML pack-URI and CJK lint scripts.
- Optional: Inno Setup (`iscc`) only when compiling the installer locally.

Run repository tooling from the repository root. For a non-destructive inspection of SDK selection, Revit folders, registrations and optional MCP sessions:

```powershell
pwsh -File ./bim.ps1 doctor -Revit 2024
pwsh -File ./bim.ps1 doctor -Json
```

`doctor` only reads files and process ids. It never connects to a bridge or modifies an installation. Errors return exit code 1; a stopped optional bridge is informational.

## Create and run a renamed platform

Install the templates once in your PowerShell 7 environment, then create a project named `Northwind` outside the template checkout:

```powershell
dotnet new install .
$bim = (Resolve-Path ./bim.ps1).Path
Set-Location ..
& $bim new platform Northwind
Set-Location Northwind
```

In the generated project add a wired module and an additional command stub:

```powershell
./bim.ps1 add module WallChecker
./bim.ps1 add command CheckWalls -Module WallChecker
./bim.ps1 doctor -Revit 2024
./bim.ps1 build -Revit 2024
./bim.ps1 test
```

`add module` creates `src/Northwind.Revit.WallChecker` with a plugin, a modeless WPF window, settings, localized help folder and a smoke script for the staged Release payload. It adds the project to the solution, references it from the host and copies its help. Its button is placed in the **Main** panel of the shared **Northwind** tab using `NorthwindPanel`/`NorthwindGroups`.

The host pre-creates the predefined groups in their declared order, then hides groups no module populated. Only groups with buttons are shown: a clean template typically displays **Main** and **Parameters**, not empty **Semantic model** or **Model** captions. A module that uses another predefined group makes it visible through `NorthwindPanel.GetOrCreatePanel`; moving or hiding buttons in Ribbon Settings also updates group visibility.

`add command CheckWalls` creates `Commands/CheckWalls.cs`, a `HotCommand` stub that shows a task dialog. It does not register another ribbon button automatically. Wire it in the plugin's startup (or keep one primary hot-reload command and route business operations through it) when the extra command should be visible. The loader routes a ribbon click by command type, so multiple registered `HotCommand` types reopen their matching command in the newest build. The dashboard's single Run action invokes the first eligible `HotCommand` it discovers for the module.

The generated host includes Sample, RibbonSettings, MCP and the ParameterChecker reference module. To build a host without MCP (or RibbonSettings), pass the generated platform-prefixed MSBuild property, for example `-p:NorthwindIncludeMcp=false -p:NorthwindIncludeRibbonSettings=false`. ParameterChecker and the generated module still ship. The original checkout's test-template script verifies both configurations automatically.

## Run inside Revit

1. Close Revit if you install a Release build. For a Debug iteration, deploy once:

   ```powershell
   ./bim.ps1 deploy -Revit 2024
   ```

   This updates the current user's `%APPDATA%\Autodesk\Revit\Addins\2024\Northwind.Revit.Host.addin` to point at a new timestamped folder under `Northwind.Revit.Host`. It does not launch Revit. A locally built, unsigned add-in may trigger Revit's own security prompt; accept it only when you trust the build you just made.
2. Start Revit 2024, open any model, and select the **Northwind** ribbon tab. In **Main**, click **WallChecker**. The generated window shows the active document title and a **Help** button. Its default geometry comes from `ModuleSettings` (460×220), while later sizes are remembered in the module's settings file.
3. In the generated project start watching:

   ```powershell
   ./bim.ps1 watch -Revit 2024
   ```

   Watch waits for an edit before deploying. It debounces rapid saves, builds the complete solution first and skips deployment when the build fails, leaving the last successful build in place. Stop it with Ctrl+C. It does not run tests.

## Demonstrate a command and XAML change in one session

Keep Revit and the WallChecker window open from the previous step. With `watch` running:

1. In `src/Northwind.Revit.WallChecker/WallCheckerPlugin.cs`, change the line that assigns `_view.DocumentName.Text`. For example prefix the existing document title expression with `"Hot build #2 — "` (use the typographic or ASCII dash consistently; this is a demo label).
2. In `src/Northwind.Revit.WallChecker/DocumentView.xaml`, change the first label from `Active document` to `Active document — XAML from hot build #2`.
3. Save both files. Watch reports a successful Debug build and a new timestamped deployment. Do not restart Revit.
4. On the **Northwind → Main** ribbon click **Developer dashboard**. Its **Modules** tab lists five loaded modules. Before reopening a module, each row shows loaded stamp `#1`, latest stamp `#3`, status *Update ready — reopen from the ribbon* and version `0.0.0.1`.
5. Click the original **WallChecker** ribbon button again. `HotCommand` routes the startup click to the matching `ShowDocumentCommand` in the newest stamped build. The previous module window is closed/unregistered and the new window shows both the changed label (XAML from the new build) and the prefixed document title (command from the same build).
6. Click **Refresh** in the dashboard. The WallChecker row now shows state *Hot-reloaded*, loaded `#3`, latest `#3`, status *Current*, version `0.0.0.3` and a `.3.dll` path in the newer deploy folder. Other modules still show loaded `#1` with an update ready until each is reopened; that is expected because hot loading is per module on its ribbon click.

The exact exercised build stamps, timestamps, logs and one intentionally failed hot load are recorded in [V0.2-VERIFICATION.md](V0.2-VERIFICATION.md). The verification was performed on a generated renamed platform, not only on the BimContour-named checkout.

## What reloads and what requires a restart

| Change | What to do |
|---|---|
| Module code, its `.Core`, module XAML/resources, localized help copied to the payload | Save, let watch/build deploy, then reopen that command from its original ribbon button. Help is regenerated when opened. |
| New module added to the host and deployed to a newer timestamped folder | The loader discovers it on Idling and runs its normal startup; it can add its ribbon button during that startup. If watch flags shared build inputs, restart instead. |
| Existing ribbon registration: button text/location change, adding another button by editing startup code of an already loaded startup module | Restart Revit. A hot replacement reuses the ribbon owned by the startup assembly and does not recreate buttons. |
| Host, `Platform`, `Abstractions`, `HotReload.Core`, signing/identity configuration | Restart Revit. These assemblies keep stable identities by design. |
| Root `Directory.Build.props`, `Directory.Packages.props`, imported props/targets, `.csproj`, `.slnx`, `global.json` | Watch prints a restart warning for these paths. Restart Revit after deploying shared/build changes; only pure module code/assets are candidates for live reload. |
| Release/flat build, installer payload, production module set | Close Revit, deploy/install the Release build, then start Revit. Release builds are never stamped and do not hot reload. |
| A build fails or a new assembly cannot be loaded | Watch prevents deployment on a source build failure. A failed hot load shows the error and logs it; the previous working build remains active until the problem is fixed. Restart only if a shared platform contract changed. |

Settings changed in a module window are saved under `%PUBLIC%\Documents\<Platform>\<Module>` and do not require restarting. Tests are always run separately from watch.

## Diagnose what is loaded

The **Developer dashboard** is built into the host on the shared tab's **Main** group. While the window is visible it refreshes once per second, and also immediately on open, activation and **Refresh**. Tables whose values did not change are not rebuilt, so selecting a row or clicking a button is not interrupted by the refresh. The footer's **Updated at** is the completion time of the last actual snapshot; transient command/log messages appear separately on its left.

- **Overview** — host version/assembly/path, startup timing (assembly scan, ribbon creation, first Idling UIApplication delivery, startup completion), deploy mode/roots, newer deploy, loaded modules/windows/failures, and a restart guide.
- **Modules** — loaded stamp, latest stamp on disk, current/update-ready state, version and full loaded DLL location. **Run** executes an eligible module command through an external event and normal newest-build routing; it checks `IExternalCommandAvailability` when implemented. Pending modules are shown but disabled. A failed module startup is not rerunnable.
- **Load failures** — host assembly/reflection/creation/startup/ribbon failures and loader failures with time, module, stage and message. Failures are held in memory for the current session.
- **Windows** — visible and hidden registered modeless windows with creating assembly/version. Replaced module windows are removed from the registry.
- **Logs** — opens `BimContour.Revit.Host.log`, `BimContour.HotReload.log`, `BimContour.Exceptions.log` (with platform-prefixed names in a renamed project) or their folder under `%PUBLIC%\Documents\<Platform>\Host\logs`. First-chance entries in the exceptions log can include unrelated transient framework exceptions.

For deeper inspection, `HotReloadLocator.FindLatestModuleAssemblies` in `HotReload.Core` is the pure helper behind the latest-stamp column, covered by tests. When reporting a session, include the Revit version, whether the platform was generated or BimContour, which stamps/folders were loaded, and which restart/failure/window scenarios were actually observed.

## Reference example and where to contribute

- [ParameterChecker getting started](../src/BimContour.Revit.ParameterChecker/docs-for-user/en/01.%20Getting%20started.md) (also available in Russian in Revit and in [the Russian help](../src/BimContour.Revit.ParameterChecker/docs-for-user/ru/01.%20%D0%9D%D0%B0%D1%87%D0%B0%D0%BB%D0%BE%20%D1%80%D0%B0%D0%B1%D0%BE%D1%82%D1%8B.md)) — ribbon button, localized filterable results table, selection back in Revit, settings, help, Core tests and the optional read-only MCP skill.
- [Repository coding-agent skill](../.agents/skills/bimcontour-module-author/SKILL.md) — module/window/command/skill recipes, diagnostics, review and explicit release preparation.
- [Roadmap](../ROADMAP.md) and the [GitHub backlog](https://github.com/BimContour/bimcontour-revit-template/issues?q=is%3Aissue%20label%3Aroadmap) — proposed next milestones and current status. Contribution expectations are in [CONTRIBUTING.md](../CONTRIBUTING.md); security reports follow [SECURITY.md](../SECURITY.md).
