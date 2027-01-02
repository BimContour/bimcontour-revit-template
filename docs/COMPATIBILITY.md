# Compatibility matrix — v1.0

Package line: `BimContour.Revit.Sdk` / analyzers / templates **1.0.0**; shared libraries
**1.0.0-r22 … 1.0.0-r27**. Build results below were run on this worktree on 2027-01-02 with .NET SDK
10.0.401 on Windows. Build, live test and installer are separate gates and are not inferred from one
another.

| Revit | Package suffix / TFM | Build: source Release solution | Build: clean SDK consumer | Upgrade fixture | Live Revit test | Installer |
|---|---|---|---|---|---|---|
| 2022 | `-r22` / `net48` | PASS, 0 warnings/errors | PASS | Not separately run | **Not run / unverified** | **Not rebuilt/signed or installed in v1.0; unverified** |
| 2023 | `-r23` / `net48` | PASS, 0 warnings/errors | PASS | Not separately run | **Not run / unverified** | **Not rebuilt/signed or installed in v1.0; unverified** |
| 2024 | `-r24` / `net48` | PASS, 0 warnings/errors | PASS | PASS (`bim upgrade` 0.5→1.0 fixture) | **Not run / unverified** | **Not rebuilt/signed or installed in v1.0; unverified** |
| 2025 | `-r25` / `net8.0-windows` | PASS, 0 warnings/errors | PASS | Not separately run | **Not run / unverified** | **Not rebuilt/signed or installed in v1.0; unverified** |
| 2026 | `-r26` / `net8.0-windows` | PASS, 0 warnings/errors | PASS | Not separately run | **Not run / unverified** | **Not rebuilt/signed or installed in v1.0; unverified** |
| 2027 | `-r27` / `net10.0-windows` | PASS, 0 warnings/errors | PASS | Not separately run | **Not run / unverified** | **Not rebuilt/signed or installed in v1.0; unverified** |

## What each result means

- **Source Release solution:** full `dotnet build BimContour.Revit.slnx -c Release.RNN` with
  publish/deploy/launch disabled; covers host, platform, modules, analyzers and Core tests.
- **Clean SDK consumer:** `tooling/package/test-consumer.ps1` creates a project outside the
  repository using only the local v1.0 feed, builds each year, checks the BIMC010 manifest guard,
  runs `bim package` and verifies packed templates install/generate.
- **Live Revit test:** requires a licensed interactive Revit runner, loading built add-ins and
  exercising startup, ribbon, profiles, failure isolation, windows and hot reload. None was launched
  for v1.0. The v0.4 live checklist and manual workflow remain available but are not passed.
- **Installer:** Inno Setup compilation, Authenticode signing, installation and uninstall were not
  run in v1.0. Previous v0.4/v0.5 records remain historical; host startup changed in v1.0, so the
  installer is not claimed compatible until the release workflow is rerun.

## Known limitations

- Manifest/profile evaluation happens at host startup; a profile change needs a Revit restart.
  Hot-reloaded module builds reuse the admitted module set and do not resolve newly declared
  dependencies.
- The resolver checks declared metadata; legacy assemblies without a manifest are treated as
  wildcard compatible. It cannot prove implementation capabilities or undo partial state from a
  module whose `OnStartup` threw.
- Revit API behavior, WPF lifetime and ribbon interactions are not exercised without live Revit even
  though all target years compile.
- `api/public-api-1.0.txt` is a source-signature baseline, not a binary ABI or behavioral contract.
  Removed/changed entries fail `make test-api`; additions require review and explicit baseline update.
- Analyzer diagnostics are heuristic; see [ANALYZERS.md](ANALYZERS.md). Public NuGet registry
  publication/signing was not performed; the feed is publish-ready local packages.
- The installer and live-test cells must be updated only from their own real runs; a green build
  does not upgrade those cells.
