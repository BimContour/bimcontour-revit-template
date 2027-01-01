# BimContour Revit Template {{VERSION}}

This release ships a Windows installer for the working add-in built from the template. It includes the Sample, Ribbon Settings and ParameterChecker reference modules, the built-in developer dashboard, the Revit MCP bridge and the MCP stdio server, so the workflow can be evaluated without cloning or building the repository.

## Developer experience

- **Developer dashboard** on the shared BimContour tab shows host startup timing, loaded and latest module stamps, DLL locations, load failures, registered windows and logs. Eligible module commands can be rerun from the dashboard; restart guidance is shown in the window.
- **ParameterChecker** (Parameters panel) is a read-only reference feature: it checks selected elements for missing or empty required parameters and placeholder values, shows a localized filterable results table, selects affected elements in Revit and stores editable settings. When MCP is enabled, the same rules are available through the opt-in read-only skill `parameter_checker.check`.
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
