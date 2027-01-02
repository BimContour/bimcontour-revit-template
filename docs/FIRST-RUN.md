# First run and live hot reload

This guide takes a new contributor from a clean checkout to a running renamed platform, a working module and a command-and-XAML hot reload in one Revit session. The [v1.0.0 verification record](V1.0.0-FIRST-RUN-VERIFICATION.md) lists the versions and scenarios actually exercised. The [v0.2 record](V0.2-VERIFICATION.md) is older, pre-v1 evidence and is labelled as such.

## Choose the right starting point

| Starting point | Best for | What you get | Trade-offs |
|---|---|---|---|
| **Single add-in** (a small Nice3point `revit-addin` project or a plain SDK project) | One tool, one development team, a narrow feature that ships as one DLL | Direct `IExternalCommand`/`IExternalApplication`, the smallest project graph, straightforward debugging | No shared module host, no independent module deployment, and you own ribbon/theme/settings infrastructure |
| **Nice3point Revit templates** (`dotnet new install Nice3point.Revit.Templates`) | A standard Revit add-in or solution with package-based installation and IDE entry points | Multi-version builds, WPF/MVVM, dependency injection, CI, plus ready-made [installer and Autodesk Store bundle projects](https://github.com/Nice3point/RevitTemplates#template-features) | These are standard add-in templates, not BimContour's shared module host. Use them directly when you do not need independently built modules sharing one ribbon, settings store, help and diagnostics. |
| **BimContour modular host** (this repository or `dotnet new bim-revit-platform`) | Several compiled C# tools that should load into one host and share theme, tables, settings, help and optional MCP | Builds on the Nice3point SDK, adds one manifest, independently discovered `IBimContourPlugin` modules, reopen-from-ribbon Debug reload, shared UI, developer dashboard, optional MCP and a specific host-packaging pipeline with per-year sealed payloads and one installer | Modules follow `IBimContourPlugin`/`HotCommand`; the platform and existing ribbon registrations need a Revit restart for changes; Release builds are sealed and not stamped |

Choose the modular host when sharing one host and its infrastructure saves more work than the module contract costs. A tiny one-button tool or a fleet of unrelated add-ins may fit the upstream Nice3point templates or single add-ins better. This is a workflow comparison, not a claim of exclusive hot reload or faster execution; see [Choosing a Revit development loop](DEVELOPMENT-LOOP.md).

Production modules built on this host live in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). Parameter checking is such a plugin, not part of this template or its release. Do not load the standalone template add-in and the production host in the same Revit session: they share host code, even though their manifests, payload folders and settings identities are separate.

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

Install the templates once in your PowerShell 7 environment, then create `Northwind` as a sibling of the template checkout, add the wired `WallChecker` module and build it:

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

The sibling directory must not exist yet. Set `DOTNET_CLI_HOME` to an empty temporary directory before `dotnet new install .` when you want an isolated template cache. The generated project does not depend on the template checkout after generation.

`add module` creates `src/Northwind.Revit.WallChecker` with a plugin, a modeless WPF window, settings, localized help folder and a smoke script for the staged Release payload. It adds the project to the solution, references it from the host and copies its help. Its button is placed in the **Main** panel of the shared **Northwind** tab using `NorthwindPanel`/`NorthwindGroups`.

The host pre-creates the predefined groups in their declared order, then hides groups no module populated. Only groups with buttons are shown: a clean template typically displays **Main**, not empty **Semantic model**, **Parameters** or **Model** captions. A module that uses another predefined group makes it visible through `NorthwindPanel.GetOrCreatePanel`; moving or hiding buttons in Ribbon Settings also updates group visibility.

The generated host includes Sample, RibbonSettings, MCP and your generated module. To build a host without MCP (or RibbonSettings), pass the generated platform-prefixed MSBuild property, for example `-p:NorthwindIncludeMcp=false -p:NorthwindIncludeRibbonSettings=false`. Sample and the generated module still ship. The original checkout's `tooling/test-template.ps1` verifies those configurations automatically.

## Run inside Revit

1. The `deploy` command above updates the current user's `%APPDATA%\Autodesk\Revit\Addins\2024\Northwind.Revit.Host.addin` to point at a new timestamped folder under `Northwind.Revit.Host`. It does not launch Revit. A locally built, unsigned add-in may trigger Revit's own security prompt; accept it only when you trust the build you just made.
2. Start Revit 2024, open a disposable model, and select the **Northwind** ribbon tab. In **Main**, click the generated **WallChecker** button first. The generated window shows the active document title and a **Help** button. Its default geometry comes from `ModuleSettings` (460×220), while later sizes are remembered in the module's settings file.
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
4. On the **Northwind → Main** ribbon click **Developer dashboard**. Its **Modules** tab lists four loaded modules with the default build (or three without MCP). Before reopening WallChecker, its row shows the stamp loaded at startup, a higher latest stamp on disk, status *Update ready — reopen from the ribbon* and version `1.0.0.<loaded-stamp>`.
5. Click the original **WallChecker** ribbon button again. `HotCommand` routes the startup click to the matching `ShowDocumentCommand` in the newest stamped build. The previous module window is closed/unregistered and the new window shows both the changed label (XAML from the new build) and the prefixed document title (command from the same build).
6. Click **Refresh** in the dashboard. The WallChecker row now shows state *Hot-reloaded*, equal loaded and latest stamps, status *Current*, version `1.0.0.<new-stamp>` and a path in the newer deploy folder. Other modules still show their startup stamp with an update ready until each is reopened; that is expected because hot loading is per module on its ribbon click.

The exact build stamps, Revit build, timestamps and observed outputs are in [V1.0.0-FIRST-RUN-VERIFICATION.md](V1.0.0-FIRST-RUN-VERIFICATION.md). The historical [V0.2-VERIFICATION.md](V0.2-VERIFICATION.md) used a generated platform from before the v1.0 module manifests and local-version fix; its `0.0.0.N` versions and five-module counts must not be presented as current results.

## Add another ribbon command (optional example)

This is separate from the first run. The command generator creates source only; it does not add a ribbon button, change a project reference or deploy anything.

```powershell
./bim.ps1 add command CheckWalls -Module WallChecker
```

`add command` creates `Commands/CheckWalls.cs`, a `HotCommand` stub that shows a task dialog. Register it explicitly in `src/Northwind.Revit.WallChecker/WallCheckerPlugin.cs` before `OnStartup` returns, after the existing `ShowDocumentCommand` button:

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

Deploy, then close and restart Revit because ribbon registration is created by the startup build:

```powershell
./bim.ps1 deploy -Revit 2024
```

The new **Check walls** button appears in **Main**. Editing only a registered command body or module XAML keeps the normal hot-reload loop; adding or changing a ribbon button requires restarting Revit. The loader routes a ribbon click by command type, so multiple registered `HotCommand` types reopen their matching command in the newest build. The dashboard's single **Run** action invokes the first eligible `HotCommand` it discovers for the module. The generator scripts are also available directly as `pwsh ./tooling/new-module.ps1 -Name WallChecker` and `pwsh ./tooling/new-command.ps1 -Module WallChecker -Name CheckWalls`.

## What reloads and what requires a restart

| Change | What to do |
|---|---|
| Module code, its `.Core`, module XAML/resources, localized help copied to the payload | Save, let watch/build deploy, then reopen that command from its original ribbon button. Help is regenerated when opened. |
| New module added to the host and deployed to a newer timestamped folder | The loader discovers it on Idling and runs its normal startup; it can add its ribbon button during that startup. If watch flags shared build inputs, restart instead. |
| Existing ribbon registration: button text/location change, adding another button by editing startup code of an already loaded startup module | Restart Revit. A hot replacement reuses the ribbon owned by the startup assembly and does not recreate buttons. |
| Host, `Platform`, `Abstractions`, `HotReload.Core`, signing/identity configuration | Restart Revit. These assemblies keep stable identities by design. |
| Root `Directory.Build.props`, `Directory.Packages.props`, imported props/targets, `.csproj`, `.slnx`, `global.json`, profiles or manifests | Watch prints a restart warning for the paths it recognizes. Restart Revit after deploying shared/build changes; profile and manifest changes are applied at startup. |
| Release/flat build, installer payload, production module set | Close Revit, deploy/install the Release build, then start Revit. Release builds are never stamped and do not hot reload. |
| A build fails or a new assembly cannot be loaded | Watch prevents deployment on a source build failure. A failed hot load shows the error and logs it; the previous working build remains active until the problem is fixed. Restart only if a shared platform contract changed. |

Settings changed in a module window are saved under `%PUBLIC%\Documents\<Platform>\<Module>` and do not require restarting. Tests are always run separately from watch.

## Open plugin help

**Help** opens the published plugin page in the Revit session language. Sample uses the [template page](https://bimcontour.github.io/en/projects/bimcontour-revit-template/) and MCP uses its [project page](https://bimcontour.github.io/en/projects/mcp/). Production plugin pages belong to their plugins in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). New modules without a published page retain their packaged HTML guide generated from `docs-for-user`.

## Diagnose what is loaded

The **Developer dashboard** is built into the host on the shared tab's **Main** group. While the window is visible it refreshes once per second, and also immediately on open, activation and **Refresh**. Tables whose values did not change are not rebuilt, so selecting a row or clicking a button is not interrupted by the refresh. The footer stays hidden until a command or log action produces a message or error.

- **Overview** — host version/assembly/path, startup timing (assembly scan, ribbon creation, first Idling UIApplication delivery, startup completion), deploy mode/roots, newer deploy, loaded modules/windows/failures, and a restart guide.
- **Modules** — loaded stamp, latest stamp on disk, current/update-ready state, version and full loaded DLL location. **Run** executes an eligible module command through an external event and normal newest-build routing; it checks `IExternalCommandAvailability` when implemented. Pending modules are shown but disabled. A failed module startup is not rerunnable.
- **Load failures** — host assembly/reflection/creation/startup/ribbon failures and loader failures with time, module, stage and message. Failures are held in memory for the current session.
- **Windows** — visible and hidden registered modeless windows with creating assembly/version. Replaced module windows are removed from the registry.
- **Logs** — opens `BimContour.Revit.Host.log`, `BimContour.HotReload.log`, `BimContour.Exceptions.log` (with platform-prefixed names in a renamed project) or their folder under `%PUBLIC%\Documents\<Platform>\Host\logs`. First-chance entries in the exceptions log can include unrelated transient framework exceptions.

For deeper inspection, `HotReloadLocator.FindLatestModuleAssemblies` in `HotReload.Core` is the pure helper behind the latest-stamp column, covered by tests. When reporting a session, include the Revit build, whether the platform was generated or BimContour, which stamps/folders were loaded, and which restart/failure/window scenarios were actually observed.

## Reference example and where to contribute

- [Sample module](../src/BimContour.Revit.Sample) — minimal module layout and WPF window kept in the template.
- [Production plugins](https://github.com/BimContour/bimcontour-revit-plugins) — concrete feature modules and their tests; these are separate plugins, not part of the template release.
- [Repository coding-agent skill](../.agents/skills/bimcontour-module-author/SKILL.md) — module/window/command/skill recipes, diagnostics, review and explicit release preparation.
- [Roadmap](../ROADMAP.md) and the [GitHub backlog](https://github.com/BimContour/bimcontour-revit-template/issues?q=is%3Aissue%20label%3Aroadmap) — proposed next milestones and current status. Contribution expectations are in [CONTRIBUTING.md](../CONTRIBUTING.md); security reports follow [SECURITY.md](../SECURITY.md).
