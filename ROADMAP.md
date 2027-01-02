# BimContour Revit Template roadmap

A module author should be able to implement a Revit operation once and reuse it from a ribbon button, an automated test and an explicitly enabled MCP tool. The platform should handle deployment, validation, transaction boundaries and reporting.

This plan starts from [v0.1.1](https://github.com/BimContour/bimcontour-revit-template/releases/tag/v0.1.1). Milestones describe intended scope and order without fixed dates. Follow the [GitHub backlog](https://github.com/BimContour/bimcontour-revit-template/issues?q=is%3Aissue%20label%3Aroadmap) for current status and acceptance criteria.

## Priorities

- **P0** improves the first run and the development loop.
- **P1** covers operation correctness, model review and engineering checks.
- **P2** covers distribution, upgrades and long-term compatibility.

Dependencies determine delivery order. Each issue also has area labels. Proposed API and CLI names may change during implementation.

## [v0.2 · Developer experience](https://github.com/BimContour/bimcontour-revit-template/milestone/1)

Create, deploy and diagnose a working module from a clean checkout.

| Priority | Work item | Outcome |
| --- | --- | --- |
| P0 | [#7 Test generated platforms in CI](https://github.com/BimContour/bimcontour-revit-template/issues/7) | Catch regressions that only appear after renaming the template. |
| P0 | [#8 Add a CLI for scaffolding, builds and watch mode](https://github.com/BimContour/bimcontour-revit-template/issues/8) | Shorten the edit, deploy and reopen cycle. |
| P0 | [#9 Diagnose installations with bim doctor](https://github.com/BimContour/bimcontour-revit-template/issues/9) | Explain why a local installation fails before opening Revit. |
| P0 | [#10 Show loaded modules and hot reload state in a developer dashboard](https://github.com/BimContour/bimcontour-revit-template/issues/10) | Make the active build visible inside Revit. |
| P0 | [#11 Ship repository skills for Codex and other coding agents](https://github.com/BimContour/bimcontour-revit-template/issues/11) | Help contributors generate modules that follow the host contract. |
| P0 | [#12 Build a ParameterChecker reference module](https://github.com/BimContour/bimcontour-revit-template/issues/12) | Historical: ParameterChecker is a regular plugin and was removed from the template; it belongs to [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). Sample remains the minimal reference. |
| P0 | [#13 Document the first run and demonstrate live hot reload](https://github.com/BimContour/bimcontour-revit-template/issues/13) | Let readers reproduce the workflow from the published template. |

**Completion check** — Generate a renamed platform with Sample and a generated module, then change a command and its XAML in the same Revit session. Confirm the new build in the dashboard.

## [v0.3 · Shared operations](https://github.com/BimContour/bimcontour-revit-template/milestone/2)

Run one typed operation from the ribbon, tests and an explicitly enabled MCP tool.

| Priority | Work item | Outcome |
| --- | --- | --- |
| P1 | [#14 Define typed operations and a shared dispatcher](https://github.com/BimContour/bimcontour-revit-template/issues/14) | Reuse module business logic across entry points. |
| P1 | [#15 Connect ribbon commands to operations with progress and cancellation](https://github.com/BimContour/bimcontour-revit-template/issues/15) | Make long operations controllable from the shared UI. |
| P1 | [#16 Expose opted-in operations through MCP with strict preview support](https://github.com/BimContour/bimcontour-revit-template/issues/16) | Allow module authors to offer verified writes under preview_required. |

**Completion check** — Run one example through a ribbon button, a test and an opted-in MCP tool. Verify consistent transaction rules, cancellation and strict approval for MCP writes. Check the add-in without MCP as well.

## [v0.4 · Model changes](https://github.com/BimContour/bimcontour-revit-template/milestone/3)

Review proposed changes, handle worksharing constraints and verify the outcome.

| Priority | Work item | Outcome |
| --- | --- | --- |
| P1 | [#17 Capture parameter diffs and reject stale previews](https://github.com/BimContour/bimcontour-revit-template/issues/17) | Prevent writes based on obsolete model values. |
| P1 | [#18 Review proposed model changes in WPF](https://github.com/BimContour/bimcontour-revit-template/issues/18) | Shared WPF review/progress/history UI remains in the platform; concrete operation examples belong to their plugins. |
| P1 | [#19 Check worksharing and edit constraints before writes](https://github.com/BimContour/bimcontour-revit-template/issues/19) | Report likely edit failures before starting a bulk operation. |
| P1 | [#20 Provide a local operation history and result verification](https://github.com/BimContour/bimcontour-revit-template/issues/20) | Help users distinguish previews, rollbacks, partial commits and unknown outcomes. |
| P1 | [#21 Provide Revit test fixtures and end-to-end coverage](https://github.com/BimContour/bimcontour-revit-template/issues/21) | Extend the existing TUnit suite with repeatable module and host tests. |

**Completion check** — Review and cancel a parameter edit, then invalidate a second preview with a concurrent edit. Confirm the final report distinguishes actual writes from skipped and rolled-back edits.

## [v0.5 · SDK and upgrades](https://github.com/BimContour/bimcontour-revit-template/milestone/4)

Distribute versioned development tools and upgrade a consumer without losing local changes.

| Priority | Work item | Outcome |
| --- | --- | --- |
| P2 | [#22 Publish versioned NuGet packages and an MSBuild SDK](https://github.com/BimContour/bimcontour-revit-template/issues/22) | Let consumers update infrastructure without copying platform source. |
| P1 | [#23 Add Roslyn analyzers and build checks for module authors](https://github.com/BimContour/bimcontour-revit-template/issues/23) | Catch frequent architecture violations during development. |
| P2 | [#24 Add package and upgrade commands to the CLI](https://github.com/BimContour/bimcontour-revit-template/issues/24) | Make upgrades reviewable and repeatable for existing consumers. |

**Completion check** — Build an external consumer from packages and upgrade it without losing a custom module. Keep source and Git submodule workflows working.

## [v1.0 · Stable platform](https://github.com/BimContour/bimcontour-revit-template/milestone/5)

Support compatible modules across the documented Revit and platform versions.

| Priority | Work item | Outcome |
| --- | --- | --- |
| P2 | [#25 Validate module manifests and manage local profiles](https://github.com/BimContour/bimcontour-revit-template/issues/25) | Let teams choose compatible modules for each role. |
| P2 | [#26 Stabilize public contracts and publish the compatibility matrix](https://github.com/BimContour/bimcontour-revit-template/issues/26) | Give consumers a predictable upgrade path to v1.0. |

**Completion check** — Load a local module profile, diagnose an incompatible module and migrate an existing project using published guidance. Record exactly which configurations were exercised.

## Delivery sequence and boundaries

1. Keep Sample as the minimal reference. Production plugins, including parameter checking, live in the plugins repository; the template carries only shared platform infrastructure and its minimal modules.
2. Establish the typed dispatcher before building adapters. Preserve existing skills and keep MCP exposure opt-in. The default Audit profile stays read-only.
3. Start with parameter diffs. Recheck the live document and affected values before applying changes. Report incomplete coverage for geometry and dependent elements. Worksharing preflight cannot guarantee commit success.
4. Use integration tests to establish compatibility before stabilizing the SDK. Track compilation, live Revit checks and installer verification separately for 2022–2027.
5. Start with local module profiles. A public marketplace, a replacement for RevitLookup and a visual programming environment are outside this plan.
