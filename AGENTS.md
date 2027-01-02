# BimContour Revit Template

Build from the repository root with `make build REVIT=24`. Run `make test` for changes that affect the Core projects and `make format-check` before publishing changes. Test against a running Revit when the change affects host startup, window lifetime, or hot reload. Report any Revit checks that could not be run.

Keep one add-in manifest in `BimContour.Revit.Host`. The host loads `IBimContourPlugin` implementations and may import module references and help resources from a consumer manifest. Keep `Abstractions`, `Platform`, and `HotReload.Core` assembly identities stable across Debug builds. Keep the Sample module available as the reference for module layout and windows.

Use `BimContour.Revit.Ui` for window, theme, table and help behavior. Use Nice3point Toolkit and Extensions for Revit integration where applicable. `*.Core` projects remain independent of the Revit API. Centralize NuGet versions in `Directory.Packages.props`.

Keep production modules and production installer release automation in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). Verify compatibility before updating its submodule pointer. This repository's `release` workflow publishes only the standalone template add-in (Sample, Ribbon Settings and MCP, with the MCP stdio server); keep it free of production modules. Parameter checking and other feature plugins belong in the production repository, not here.

Write repository documentation and commit messages in English. Keep localized in-app help consistent with the application's language.

## Coding-agent guidance

Start with the repository skill in [`.agents/skills/bimcontour-module-author/SKILL.md`](.agents/skills/bimcontour-module-author/SKILL.md). It covers modules, ribbon commands, windows, MCP skills, typed operations, Core tests, hot reload diagnosis, review and release preparation. Keep Sample minimal; concrete feature modules and their examples belong in the production repository, while the shared operations/UI platform stays reusable here.

New model-changing business logic goes through the shared typed-operation dispatcher (`BimContour.Revit.Operations.Core` plus the `Platform` Revit adapter). The dispatcher owns validation policy, permissions, document checks, the transaction, cancellation, preview/approval, read-back and audit. Do not start a competing transaction inside an operation or expose an operation to MCP implicitly. Existing read-only skills and ported MCP commands remain supported.

For v0.4 reviewable writes implement the optional preview/preflight/exclusion capabilities and keep raw model values out of default history/audit logs. WPF review commits only through explicit approval with the preview ticket; never unpin, ungroup or borrow ownership in preflight. Live Revit tests live under `tests/BimContour.Revit.Sample.Tests` and require a licensed interactive runner; report unrun live checks separately.

For v0.5 keep the source/submodule workflow intact while maintaining the additive SDK/package layer: `sdk/BimContour.Revit.Sdk`, `src/BimContour.Revit.Analyzers`, `tooling/package/`, and the `bim package`/`bim upgrade` commands. Versioned shared packages use the numeric base assembly version with `-rNN` NuGet package suffixes; run `make test-sdk` and `make test-upgrade` for packaging/CLI changes. Document analyzer heuristics and limits in `docs/ANALYZERS.md`.

For v1.0 keep public shared contracts stable: `make test-api` compares against `api/public-api-1.0.txt`; do not remove/change entries in 1.x without following `docs/CONTRACTS.md` deprecation/migration policy. Module startup is manifest- and profile-driven through `BimContour.Revit.HotReload.Core.Modules`; host log must explain load order/rejections, and disabled or blocked modules must never be instantiated. Profile/manifest changes need a Revit restart; live Revit checks remain an explicit separate result in `docs/COMPATIBILITY.md`.
