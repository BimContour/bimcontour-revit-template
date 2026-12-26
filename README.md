# BimContour Revit Template

A starter repository for Autodesk Revit 2022–2027. The host loads modules implementing `IBimContourPlugin`. The template includes the shared window and ribbon infrastructure, Debug hot reload, ribbon settings, a Sample module and the Revit MCP bridge with its stdio server.

## Build and develop

Use Windows with .NET SDK 10 and GNU Make. Run `make build REVIT=24` to compile without installing, `make test` for Core tests, or `make deploy REVIT=24` to deploy a versioned Debug build. Open Revit once to load the host, then reopen a module from the ribbon after each deployment. Changes to the stable host or hot reload runtime require restarting Revit.

Use `src/BimContour.Revit.Sample` as a starting point for a module. Give the module its own project and ribbon button and add a project reference and help content to the host. Only the host owns an `.addin` manifest.

## Consume the platform

The production modules and installer are in [bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). That repository pins this repository as the `template/` Git submodule. Its solution builds the template and the modules together so the Debug payload shares one build stamp and one contract assembly.

The host can import a module manifest passed as the MSBuild property `BimContourPluginManifest`. A checkout at `template/` automatically uses `BimContour.PluginModules.props` in its parent repository when the file exists. Use `$(MSBuildThisFileDirectory)` in the manifest for its project and help paths. Use a `ProjectReference` for each module and `Content` items with `LinkBase`, `CopyToOutputDirectory`, `CopyToPublishDirectory`, and `PublishDirectory` for its help pages, following the Sample entries in the host project.

## MCP server

`BimContour.Revit.Mcp` runs in Revit and `BimContour.Revit.Mcp.Server` exposes the stdio connection. Build the standalone MCP server with `dotnet publish src/BimContour.Revit.Mcp.Server -c Release`. The Revit bridge uses session discovery and exposes command controls in its window.
