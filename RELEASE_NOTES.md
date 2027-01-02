# BimContour Revit Template {{VERSION}}

This release ships a Windows installer for the working add-in built from the template. It includes the Sample, Ribbon Settings and ParameterChecker reference modules, the built-in developer dashboard, the Revit MCP bridge and the MCP stdio server, so the workflow can be evaluated without cloning or building the repository.

## v1.0 — stable module contracts

- **Module manifests and pre-startup resolution:** each module assembly declares a stable id, SemVer version, supported host and Revit ranges, dependencies and capabilities. The host resolves dependencies-first order, reports missing/incompatible dependencies, duplicates and cycles before instantiation, isolates activation/startup failures and skips dependents of failed modules. Four template modules carry 1.0.0 manifests for host `>=1.0.0 <2.0.0`, Revit `2022-2027`.
- **Local enablement profiles:** `%PUBLIC%\Documents\<Brand>\Host\module-profiles.json` holds team roles (`default` wildcard, `minimal` sample-only, or custom). `bim profile -List|-Name|-Enable|-Disable` edits the local profile; disabled modules are never constructed, receive no callbacks and register no ops/tools. Profile changes apply on the next Revit restart.
- **Stable public API gate:** `api/public-api-1.0.txt` records 1043 public/protected shared-package entries. `make test-api` fails removed/changed signatures and prints additive changes. Versioning, deprecation, migration and boundaries are documented in `docs/CONTRACTS.md`; `docs/MODULES.md` covers manifests/profiles and `docs/COMPATIBILITY.md` publishes separate build, live-test and installer status per Revit year with limitations.
- **v1.0 distribution:** SDK/analyzer/template packages and `-r22…-r27` shared libraries default to 1.0.0. The runnable `examples/SdkModule` builds for all six years; the representative 0.5→1.0 upgrade fixture and clean external consumer pass.
- **NuGet.org publication pipeline:** manual `publish-packages` workflow and `tooling/package/publish-sdk.ps1` validate all 45 package payloads, run a credential-free WhatIf plan, then push with a scoped `NUGET_API_KEY` secret using `--skip-duplicate` and write a hash receipt. Package metadata includes MIT license, repository URL and README. Actual external push awaits registry ownership/API-key configuration; see `docs/PUBLISHING.md`.

## SDK, analyzers and upgrades

- **Versioned package distribution:** `tooling/package/pack-sdk.ps1` packs `BimContour.Revit.Sdk`, analyzers and dotnet templates at the base version plus Abstractions, platform, operations, UI, HotReload and Testing packages with compatible `-rNN` Revit-year versions. The SDK selects the Revit target/package set from a minimal `<Project Sdk="BimContour.Revit.Sdk/1.0.0">` file; a clean external consumer builds for Revit 22–27, packs via `bim package`, and installs all three packed dotnet templates.
- **Roslyn analyzers and build checks:** diagnostics cover Core/Revit boundaries, direct ExternalCommand, ElementId compatibility, background thread starts, retained Documents, absolute WPF resource strings, duplicate operation ids, missing transaction declarations, unreleased lifetime events, and a BIMC010 extra-manifest build error. A code fix adds a manual transaction declaration. Positive/negative tests and documented heuristic limits ship in `docs/ANALYZERS.md`.
- **Reviewable upgrades:** `bim package` packages a versioned SDK project; `bim upgrade` previews SDK/property/package-pin changes, requires `-Apply` to write, detects version-pin conflicts atomically, preserves custom modules/settings/manifests and is idempotent on a second run. Source-template and submodule workflows are untouched.

## Model changes and review

- **Preview diffs and stale protection:** rollback previews of typed operations capture stable target identities and before/proposed values in a normalized change set with changed/added/deleted/skipped counts and coverage limitations. Commits with a preview ticket re-read live values, target set and edit constraints first; intervening edits, deletions, document switches, changed constraints and expired tickets return `stale_preview` and require a fresh preview.
- **WPF review:** **Set parameter** now runs a rollback preview and opens a modeless review with summary counts, incomplete-coverage warning, before/proposed rows, **Locate in Revit**, CSV/JSON export, exclusions with preview recomputation, Reject/close without writes and explicit Approve. A stale approval refreshes the preview instead of committing.
- **Edit-constraint preflight:** before a write the reference operation checks linked documents, pinned elements, groups, design options, worksharing ownership and parameter editability with per-element reason codes. `conflictPolicy` supports `abort` (default), `skip` and explicit `review`; the platform never silently borrows ownership, unpins or ungroups. Failed commits report actual rolled-back/committed outcomes.
- **Redacted operation history:** ribbon and MCP runs append local JSONL records with operation id, timestamp, source, outcome, counts, verification and error code. Default logs contain only hashes/codes/counts — no raw model values, tokens or paths — and retain 30 days. **Operation history** opens the newest records in Revit.
- **Revit-hosted fixtures:** reusable throwaway document, element builder and model-state assertions plus Revit-hosted tests for diffs, stale previews, preflight policies, rollback and two-document MCP approval. A manual `revit-live` workflow and script run the fixtures on a self-hosted licensed runner; interactive UI checks are listed in the v0.4 live checklist.

## Shared operations

- **Typed operation platform** (`BimContour.Revit.Operations.Core`, stable Revit adapter in `Platform`, ribbon adapter in `Ui`): stable operation ids, typed input/result and validation, schema-derived MCP tools, one shared dispatcher for document and permission checks, dispatcher-owned transactions, rollback previews, cancellation at safe boundaries, read-back verification and audit. Existing commands and skills remain compatible.
- **Progress and cancellation** in the shared progress window: operations report per-step messages and counts, **Cancel** or closing the window requests cancellation, and the dispatcher rolls a started write back before commit. Repeated runs get a fresh cancellation token.
- **Strict MCP approval for operations**: explicitly exposed operations get `bim_op_*` tools derived from their typed input; private operations stay hidden. MCP writes always require `dryRun` plus a single-use, document- and input-bound approval token; wrong-document, changed-input, expired, reused and unsupported approvals are refused. The default Audit profile remains read-only and existing read-only skills keep working.
- **ParameterChecker reference operation** `parameterchecker.set_text_parameter`: a localized **Set parameter** ribbon dialog and opt-in MCP tool share one typed write operation. It updates writable text parameters of selected elements, reports changed/unchanged/skipped items, rolls back on cancel and verifies committed values by reading them back.

## Developer experience

- **Developer dashboard** on the shared BimContour tab shows host startup timing, loaded and latest module stamps, DLL locations, load failures, registered windows and logs. Eligible module commands can be rerun from the dashboard; restart guidance is shown in the window.
- **ParameterChecker** (Parameters panel) remains a read-only checker with a localized filterable results table, selection back in Revit and editable settings; when MCP is enabled, the same rules are available through the opt-in read-only skill `parameter_checker.check`. Its second button, **Set parameter**, demonstrates the new typed write workflow.
- **CLI and generated templates** cover scaffolding, builds, deployment, watch mode, diagnostics (`bim doctor` text/JSON) and generated-platform verification for Revit 2022–2027. Generated modules now open on the shared tab with sensible default window geometry.
- **Documentation and coding-agent skills** include the first-run choice guide, a recorded live hot reload walkthrough and repository instructions for modules, windows, MCP skills, tests, diagnostics, review and release preparation.

## Install

1. Close Revit.
2. Download and run `BimContour.Revit.Template.Setup-{{VERSION}}.exe`.
3. The installer is per-user and supports Revit 2022–2027 on 64-bit Windows. It places the host and modules in `%APPDATA%\Autodesk\Revit\Addins\<year>\BimContour.Revit.Template` and registers `BimContour.Revit.Template.addin` for each year. Administrator rights are not required.
4. Start Revit and open **MCP bridge** on the BimContour ribbon tab. A fresh configuration uses the read-only **Audit** profile with autostart disabled; start the bridge explicitly in the MCP window.
5. Copy the MCP client configuration from that window. It points at the stdio server installed for the active Revit year under `%APPDATA%\Autodesk\Revit\Addins\<year>\BimContour.Revit.Template\BimContour.Revit.Mcp.Server`.

The template add-in has its own manifest and payload folder. It does not overwrite the production BimContour.Revit plugins, but both packages are based on the same host. Do not enable both add-ins in one Revit session; existing BimContour Revit Plugins users already receive MCP with that package.

Uninstall **BimContour Revit Template** from Windows Settings → Apps.

## Source

The installer is built from the tagged source by the `release` GitHub Actions workflow. The source remains MIT licensed and can still be installed as a `dotnet new` template for creating a new Revit platform.
