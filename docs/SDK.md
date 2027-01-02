# BimContour SDK, packages and upgrades (v1.0)

`v1.0` keeps the v0.5 versioned distribution layer without removing the source-template and submodule
workflows. A consumer can reference the shared infrastructure from a local/private NuGet feed
instead of copying platform source.

## Packages and versioning

`tooling/package/pack-sdk.ps1 -Version 1.0.0 -OutputDirectory artifacts/packages` builds and packs:

| Package | Version scheme | Contents |
|---|---|---|
| `BimContour.Revit.Sdk` | `1.0.0` | MSBuild SDK (`Sdk/Sdk.props`, `Sdk/Sdk.targets`), bundled analyzer, dependency on `Nice3point.Revit.Sdk 6.3.1`. |
| `BimContour.Revit.Analyzers` | `1.0.0` | Roslyn diagnostics and the transaction code fix in `analyzers/dotnet/cs`. |
| `BimContour.Revit.Templates` | `1.0.0` | `dotnet new` template package: platform, module and command templates. |
| `BimContour.Revit.Abstractions` | `1.0.0-rNN` | Stable plugin/skill contracts. |
| `BimContour.Revit.HotReload.Core` | `1.0.0-rNN` | Revit-free hot-reload path contracts. |
| `BimContour.Revit.Operations.Core` | `1.0.0-rNN` | Typed operations, schema, dispatcher policy, history. |
| `BimContour.Revit.Ui.Core` | `1.0.0-rNN` | Revit-free UI helpers and progress cancellation. |
| `BimContour.Revit.Platform` | `1.0.0-rNN` | Stable Revit platform and operation runtime. |
| `BimContour.Revit.Ui` | `1.0.0-rNN` | Shared WPF controls, ribbon and review/history windows. |
| `BimContour.Revit.Testing` | `1.0.0-rNN` | Temporary document, element builder and model assertions. |

`NN` is the Revit year suffix (22–27). The base version and suffix are both part of compatibility:
the SDK picks `<BimContourVersion>-r<RevitYear>`, so a Revit 2024 consumer never loads a library
compiled against another Revit API year. Assembly identities stay stable within the year; the
NuGet SemVer carries the year compatibility marker. `pack-sdk.ps1` builds shared libraries with
the numeric base assembly version (`1.0.0`) and packs the `-rNN` package metadata version.

The script writes only to its output directory (default `artifacts/packages`, ignored by git).
Packages are publish-ready `.nupkg` files; no external NuGet registry push is performed by the
repository scripts or this milestone. A release pipeline can upload the output directory or run
`dotnet nuget push "artifacts/packages/*.nupkg"` against its chosen feed.

## Minimal SDK consumer

```xml
<Project Sdk="BimContour.Revit.Sdk/1.0.0">
  <PropertyGroup>
    <RevitYear>24</RevitYear>
    <BimContourVersion>1.0.0</BimContourVersion>
    <AssemblyName>Northwind.WallChecker</AssemblyName>
  </PropertyGroup>
</Project>
```

The project can contain only C# source files. `BimContour.Revit.Sdk` selects `RevitVersion=2024`,
the target framework (`net48` for 22–24, `net8.0-windows7.0` for 25–26, `net10.0-windows7.0` for
27), Revit packages and compatible `-rNN` BimContour packages, enables WPF, brings the analyzer and
adds ILRepack for sealing. Useful properties:

| Property | Default | Meaning |
|---|---|---|
| `RevitYear` | `24` | Revit target 22–27; set `-p:RevitYear=27` or in the project. |
| `RevitVersion` | `20$(RevitYear)` | Full year; a `Debug.R24`/`Release.R27` configuration also selects it through Nice3point SDK. |
| `BimContourVersion` | `1.0.0` | Base version of the shared package set. |
| `BimContourPackageVersion` | `$(BimContourVersion)-r$(RevitYear)` | Exact shared package version. |
| `BimContourSdkAutoReferences` | `true` | Adds Contracts/Operations/Core/Platform/Ui references and Revit/Nice3point runtime packages. Set false to manage PackageReferences manually. |
| `BimContourIncludeTesting` | `false` | Adds `BimContour.Revit.Testing` automatically. |
| `BimContourModule` | `true` | Enables the extra-manifest build check (BIMC010); set false for a single host project. |
| `BimContourSkipChecks` | unset | Disables the manifest build target only. |
| `IsRepackable` | `true` | Nice3point SDK seals private dependencies into the module during add-in publish. |

Source projects remain on `<Project Sdk="Nice3point.Revit.Sdk">` with `ProjectReference`s; the
repository root and generated templates keep using their existing Makefile, `tooling/seal/` and
installer workflows. Submodule consumers are unchanged. Only `bim.ps1 package` and
`bim.ps1 upgrade` require a versioned `BimContour.Revit.Sdk/<version>` project.

### Build, pack, deploy and seal

```powershell
dotnet build Northwind.WallChecker.csproj -c Release -p:RevitYear=24
dotnet pack  Northwind.WallChecker.csproj -c Release -p:RevitYear=24 -p:IsPackable=true -o out
```

For an add-in project set `PublishAddin=true` (or `DeployAddin=true` for the current user's Revit
add-ins folder). Nice3point's SDK runs patch manifest, publish, ILRepack sealing and deploy targets;
`IsRepackable=true` is the SDK default. The local SDK test project is a module library, not an
installed add-in, so deployment is a documented/target-supported path rather than an executed
install step in the verification record.

Install the packed templates:

```powershell
dotnet new install .\artifacts\packages\BimContour.Revit.Templates.1.0.0.nupkg
```

`tooling/package/test-consumer.ps1 -FeedDirectory artifacts/packages` creates a clean temporary
project outside the repository whose only dependency is `BimContour.Revit.Sdk/1.0.0`, restores from
the local feed, builds for every selected year, checks assembly output, verifies the extra-manifest
BIMC010 build guard, runs `bim package`, installs all three packed templates into an isolated
`DOTNET_CLI_HOME` and generates a renamed platform template.

## CLI: `bim package` and `bim upgrade`

Run from a consumer directory (or pass `-Project`):

```powershell
./bim.ps1 package [-Project path] [-Revit 24] [-Version 1.2.3] [-Output artifacts/packages] [-Json]
./bim.ps1 upgrade -Version 1.1.0 [-Project path] [-Preview | -Apply] [-Json]
```

- **package** runs `dotnet pack -c Release` for one versioned SDK project, forcing `RevitYear` and
  `IsPackable=true`, and reports the produced `.nupkg`. A non-SDK/source-template project is refused
  with guidance to keep its existing `make`/`dotnet pack` workflow.
- **upgrade** defaults to preview. It updates only version declarations: the SDK version in
  `Sdk="BimContour.Revit.Sdk/..."`, a matching `<BimContourVersion>` property, and managed
  `BimContour.Revit.*` pins in `Directory.Packages.props` preserving their `-rNN` suffix. It never
  rewrites module source, settings, help, `.addin` manifests/AddInId or custom modules.
- Conflicts abort the apply before any write: a `BimContourVersion` that disagrees with the SDK
  reference, a non-managed custom package version (not `<base>-rNN`), a package pin whose base
  differs from the SDK version, or multiple SDK projects with different versions. JSON output lists
  `changes`, `conflicts`, `from`, `to` and `upToDate`; conflict exits with code 1.
- Applying the same version twice is idempotent (`upToDate: true`, no file changes). Preview never
  writes. `-Preview` and `-Apply` are mutually exclusive; omitting both previews.
- Source-template projects using `Nice3point.Revit.Sdk` are left untouched and the command exits
  with an explanatory error rather than guessing an upgrade.

`pwsh -File ./tooling/test-upgrade.ps1` covers a 0.5.0 → 1.0.0 project, preview/no-write, apply,
custom module/settings/manifest preservation, independent package pins, a conflicting customization
that is rejected without writes, an idempotent second run and source-project preservation.
