# BimContour Revit Template

Build from the repository root with `make build REVIT=24`. Run `make test` for changes that affect the Core projects and `make format-check` before publishing changes. Test against a running Revit when the change affects host startup, window lifetime, or hot reload. Report any Revit checks that could not be run.

Keep one add-in manifest in `BimContour.Revit.Host`. The host loads `IBimContourPlugin` implementations and may import module references and help resources from a consumer manifest. Keep `Abstractions`, `Platform`, and `HotReload.Core` assembly identities stable across Debug builds. Keep the Sample module available as the reference for module layout and windows.

Use `BimContour.Revit.Ui` for window, theme, table and help behavior. Use Nice3point Toolkit and Extensions for Revit integration where applicable. `*.Core` projects remain independent of the Revit API. Centralize NuGet versions in `Directory.Packages.props`.

Keep production modules and production installer release automation in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). Verify compatibility before updating its submodule pointer. This repository's `release` workflow publishes only the standalone template add-in (Sample, Ribbon Settings, the ParameterChecker reference module and MCP, with the MCP stdio server); keep it free of production modules.

Write repository documentation and commit messages in English. Keep localized in-app help consistent with the application's language.

## Coding-agent guidance

Start with the repository skill in [`.agents/skills/bimcontour-module-author/SKILL.md`](.agents/skills/bimcontour-module-author/SKILL.md). It covers modules, ribbon commands, windows, MCP skills, Core tests, hot reload diagnosis, review and release preparation. ParameterChecker is the complete reference module; keep Sample minimal.
