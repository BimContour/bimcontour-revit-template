---
name: bimcontour-module-author
description: >
  Develop, test, diagnose and prepare BimContour Revit Template changes for review. Covers module
  layout, ribbon commands, WPF windows, typed operations, read-only MCP skills, Core tests, live hot reload diagnosis
  and release preparation. Use when adding or changing a module, ribbon entry point, window, skill
  or developer tool in this repository or a generated BimContour-style project.
---

# BimContour module author

Use the repository as it actually is: inspect the existing contracts and reference modules before
editing. The platform supports Revit 2022–2027 on Windows and .NET SDK 10. Keep Sample as the
minimal template module. Concrete feature modules and their complete implementations belong to
their plugins in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins).

## Guardrails

- Keep one `.addin` manifest in `BimContour.Revit.Host`. A module is a library loaded by the host,
  never a second add-in registration.
- Keep `Abstractions`, `Platform` and `HotReload.Core` independent of business logic and keep their
  assembly identities stable. `*.Core` projects must not reference the Revit API.
- Use `BimContour.Revit.Ui` for theme, window lifetime, settings, tables and help. Use Nice3point
  Toolkit and Extensions for Revit integration. Put NuGet versions only in `Directory.Packages.props`.
- Keep production modules and production installer automation in
  [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). This repository
  ships Sample, Ribbon Settings and MCP only.
- Do not publish, tag a release, install an add-in into a real Revit profile or write model data
  unless the user explicitly asks for that action. Read the matching reference before doing it.
- Write repository documentation and commits in English. Keep in-app text and help in the session
  language; new modules should support both Russian and English.

## Workflow

1. **Classify the change.** Read [references/module-window-command.md](references/module-window-command.md)
   for modules, commands, windows, settings and help. Read [references/mcp-skills.md](references/mcp-skills.md)
   for an optional AI-facing capability. Follow [references/tests-and-diagnostics.md](references/tests-and-diagnostics.md)
   for tests and hot-reload work. Use [references/review-and-release.md](references/review-and-release.md)
   before handing work back or preparing a package.
2. **Inspect the current contract.** Open the interfaces under `src/BimContour.Revit.Abstractions`,
   the host `Application.cs`, the shared Ui types you intend to use and the closest existing module.
   Sample shows the minimal module/window setup, while RibbonSettings demonstrates a singleton
   modeless window and the shared tab. For complete feature examples, inspect the owning plugin in
   the production repository instead of copying a production module into this template.
3. **Scaffold rather than copy blindly.** From a repository with templates installed:

   ```powershell
   pwsh -File ./bim.ps1 new platform Northwind   # run from the template repository
   pwsh -File ./bim.ps1 add module WallChecker   # run from the generated project
   pwsh -File ./bim.ps1 add command CheckWalls -Module WallChecker
   ```

   The scaffold is deliberately minimal. Wire its ribbon button, window, help and smoke test into the
   module's real layout after generation. Review the host project reference and solution entry the
   script adds. Keep new permanent projects in source control.
4. **Separate decisions from Revit.** Put rules, formatting and data transforms in a `*.Core`
   project with no Revit references. Write TUnit tests there first. Keep the Revit module as an
   adapter: read API objects, call Core, update the UI or return data. Existing skills stay read-only;
   new writes use the shared typed-operation dispatcher and are registered explicitly.
5. **Build and verify.** Run `make build REVIT=24` for compilation. Run `make test` for Core tests,
   `make lint-xaml`, `make lint-cjk` and `make format-check` before publishing changes. Use the
   original checkout's `pwsh -File ./tooling/test-template.ps1 -Revit 24` when template generation or
   packaging changed. Report exactly which Revit years and live scenarios were exercised and which
   were not.

## Hot reload and diagnostics

Debug builds stamp hot-reloadable assemblies with `DevStamp`: the DLL is named
`BimContour.Revit.<Module>.<stamp>.dll` and the assembly version carries the same stamp. The host
loads the newest stamped build from timestamped folders below the versioned deploy root. The original
ribbon click is routed by `HotCommand`; reopen the command from its existing ribbon button after a
successful deployment.

Open **Developer dashboard** on the BimContour ribbon tab to see:

- each loaded module, its stamp, assembly version and DLL path;
- the newest stamped build found on disk and whether it is current, pending or hot-loaded;
- host startup milestones, recorded host and hot-loader failures, and registered modeless windows;
- links to the host, hot-reload and exception logs plus a **Run** action for eligible `HotCommand`
  entry points, executed through the normal loader route and availability check.

`make watch` / `bim.ps1 watch -Revit 2024` polls source metadata, waits for rapid edits to settle,
builds the whole solution before deploying and leaves the last successful deployment in place on a
failed build. It flags restart-requiring paths but cannot decide every semantic change. Restart
Revit after changing the host, Platform, Abstractions, HotReload.Core, existing ribbon registration
or root build files. Module code, its Core and stamped Ui builds can reload by reopening the ribbon
command. A new module is picked up from a newer deploy folder on Idling. Running tests is separate
from watching. See [references/tests-and-diagnostics.md](references/tests-and-diagnostics.md).

## Review checklist

- The module implements `IBimContourPlugin`, has a stable `Name`, localizes titles at startup and
  persists shown geometry in `OnShutdown`. Multi-command modules route each ribbon click to the same
  command type in the newest build; a scaffolded extra command needs its own ribbon registration.
- A second ribbon startup does not duplicate buttons; a hot replacement returns before ribbon
  creation and reuses the original button.
- Window text, table headers, settings and help match the Revit UI language. The window is modeless,
  owned by Revit, hides on close and uses shared Ui persistence.
- Core logic has tests for clean input, each issue path, boundaries and malformed input. Revit-only
  behavior is verified live when Revit is available.
- An MCP skill is discovered without an explicit registration, has a parameterless side-effect-free
  constructor, returns serializable data and is read-only unless the user explicitly requested and
  designed a typed write operation. New model writes implement `IRevitOperation` and register in
  `OperationHub.Registry`; read [references/operations.md](references/operations.md) first. The
  module still works when MCP is excluded from the host build.
- `git diff` contains no build output, generated caches, secrets, personal paths or unrelated edits.
  README, localized help, architecture notes, release notes and the installer description agree
  with the behavior.

## References

- [Module, command, window, settings and help](references/module-window-command.md)
- [Typed operations, progress, cancellation and strict MCP approval](references/operations.md)
- [SDK packages, analyzers, CLI package/upgrade and heuristic limits](../../../docs/SDK.md)
- [MCP skills](references/mcp-skills.md)
- [Tests, hot reload and diagnostics](references/tests-and-diagnostics.md)
- [Review, packaging and release preparation](references/review-and-release.md)
