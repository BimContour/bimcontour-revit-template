# Module manifests, load order and local profiles (v1.0)

Every module assembly can declare its identity and constraints before any code runs:

```csharp
[assembly: BimContourModule("acme.wallchecker", "1.2.0",
    DisplayName = "Acme wall checker",
    SupportedHostVersions = ">=1.0.0 <2.0.0",
    SupportedRevitVersions = "2022-2027",
    Capabilities = "rule-checking,typed-operations")]
[assembly: BimContourModuleDependency("bimcontour.sample", ">=1.0.0 <2.0.0")]
```

- **ID** is a stable lower-case dotted identifier; **version** is SemVer.
- **Supported host versions** use `*`, an exact version or space/comma-separated comparators
  (`>=1.0.0 <2.0.0`). **Supported Revit versions** use inclusive ranges/lists (`2022-2027`,
  `2024,2026`); `*` accepts any.
- **Dependencies** are zero or more ids with a SemVer range. Capabilities are informational names
  for teams selecting modules; they do not auto-enable dependencies.
- Legacy module DLLs without an attribute are accepted as wildcard-version legacy modules for
  backward compatibility. New modules should declare a manifest. The four template modules declare
  `bimcontour.sample`, `bimcontour.ribbonsettings`, `bimcontour.mcp` and
  `bimcontour.parameterchecker` at 1.0.0 for host `>=1.0.0 <2.0.0` and Revit `2022-2027`.

## Pre-startup validation

The host discovers manifests before instantiating any plugin and runs the Revit-free
`ModuleResolver` (`BimContour.Revit.HotReload.Core.Modules`). It reports stable issue codes:
`invalid_manifest`, `duplicate_module_id`, `incompatible_host`, `incompatible_revit`,
`missing_dependency`, `dependency_disabled`, `incompatible_dependency`, `dependency_unavailable`
and `dependency_cycle`.

Valid modules are ordered **dependencies first**, then by stable module id. The host writes the
effective order to its log, for example:

```
module profile 'default' (module-profiles.json). Profile changes apply after Revit restarts.
load order: bimcontour.sample 1.0.0 -> bimcontour.parameterchecker 1.0.0 -> ...
```

A missing, disabled or incompatible dependency blocks the dependent. Cycles reject all modules in
the cycle. Rejected modules are not instantiated and receive no startup callback. A module whose
constructor or `OnStartup` fails is isolated: healthy unrelated modules still start, while its
dependents are skipped with an explanatory failure. The same dependency-first rule applies to UI
delivery and shutdown of modules that were actually started. Fix manifests/DLLs, replace the
module or disable it in a profile, then **restart Revit**; manifest compatibility and profile
selection are evaluated only at startup.

## Local enablement profiles

The local file is `%PUBLIC%\Documents\<Brand>\Host\module-profiles.json` (`BimContour` for this
repository, or the renamed brand in a generated platform). It is created/read by the host and can be
managed without editing code:

```powershell
./bim.ps1 profile -List
./bim.ps1 profile -Name minimal -List
./bim.ps1 profile -Name default -Disable bimcontour.parameterchecker
./bim.ps1 profile -Enable bimcontour.parameterchecker
./bim.ps1 profile -List -Json
```

`default` enables `*` with no exclusions; `minimal` enables only `bimcontour.sample`. A profile has
`EnabledModules` (an explicit list or `*`) and `DisabledModules` (always wins). Unrelated team roles
can be added to the JSON. `DisabledModules` is the safe way to keep a module inactive even under the
wildcard default. Disabled modules never enter the load order, are never constructed, get no ribbon
or startup callbacks and register no operations/MCP tools. `profile` edits are local to this
machine and take effect after restarting Revit. The CLI does not start Revit and cannot prove a
loaded module's runtime activity; live host verification remains an explicit manual check.

If the profile file is malformed the existing `JsonSettingsStore` falls back to the normalized
default settings (safe startup with default modules); the bad file should be fixed or removed.
Activation/startup failures are isolated as above, with diagnostics in the host log and startup
error report. The manager `ModuleProfiles` UI is not added in v1.0; profiles are a documented JSON
file plus CLI.

## Limits

Profiles and manifest resolution are applied to the host's startup discovery path. Hot-reloaded
module builds reuse the already admitted module set and are not re-evaluated as new manifest
dependencies; do not add a new dependency during a hot swap. A failed startup may have left partial
state inside the failed module; the host does not roll it back. The dependency resolver validates
declared metadata only, not a module's actual behavior or capability implementation. Live
Revit/ribbon/load-failure scenarios are not claimed by the unit/package checks.
