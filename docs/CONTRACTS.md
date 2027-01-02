# Public contracts, versioning and migration (v1.0)

## API boundaries

The v1.0 compatibility baseline is `api/public-api-1.0.txt` — 1043 public/protected surface entries
extracted from these shared packages:

| Boundary | Stability | Consumer contract |
|---|---|---|
| `BimContour.Revit.Abstractions` | Stable 1.x | `IBimContourPlugin`, `IBimContourUiPlugin`, skill contracts and v1.0 module manifest attributes. Modules implement these; the host drives lifecycle. |
| `BimContour.Revit.HotReload.Core` | Stable 1.x | Hot-reload path/assembly naming contracts and Revit-free module manifest DTOs, semantic ranges, resolver and profile settings. |
| `BimContour.Revit.Operations.Core` | Stable 1.x | Operation ids/schema, registry, dispatcher policy, preflight, change sets, approvals, history. Business writes use this boundary, not a parallel transaction. |
| `BimContour.Revit.Ui.Core` | Stable 1.x | Revit-free progress/UI helpers; safe in tests. |
| `BimContour.Revit.Platform` | Stable 1.x | Adapts stable contracts to Revit: operation runtime/context, hot-command base, providers, window registry. |
| `BimContour.Revit.Ui` | Stable 1.x | Shared WPF theme, windows, ribbon, review/history views. |
| Module projects (`*.Sample`, `*.ParameterChecker`, `*.Mcp`, `RibbonSettings`) | Versioned product modules | Reference implementations; not a substitute for shared contracts. |
| Host, dashboard, installer, `tooling/`, SDK MSBuild internals | Internal implementation | May change between minor releases; no source compatibility promise. `BimContour.Revit.Sdk` public MSBuild properties are documented in [SDK.md](SDK.md). |

`*.Core` projects never reference the Revit API. Internal/public modules may call stable platform
APIs; consumers should not use reflection against host internals. Assembly identities stay stable
within a Revit year so Debug stamping/hot reload can replace only module builds.

## Versioning policy

- Shared packages follow SemVer with a Revit-year suffix: `1.0.0-r22` … `1.0.0-r27`. A package is
  compatible only with its year and the Revit/Nice3point dependency closure selected by the SDK.
- **Patch** releases fix implementation bugs without removing or changing public signatures.
  **Minor** releases may add public types/members/optional properties and new modules/capabilities;
  callers must not use exhaustive `switch` assumptions over public enums without a default.
- **Major** releases may remove/rename contracts, change required interface members, alter
  validation semantics or drop a Revit year. Major upgrades require the migration checklist below.
- The source baseline is checked with `make test-api`. Removed or changed entries fail; additions
  are printed for review and intentionally accepted by updating the baseline with
  `pwsh -File tooling/check-api-compat.ps1 -Update`. This is a source-signature gate, not a binary
  ABI or runtime behavior test; review XML docs/semantics and run package consumer tests too.
- Public API changes require release notes and either a compatible additive design or a major
  version. Do not edit the baseline to hide a breaking change within 1.x.

## Deprecation and migration

Mark a public contract `[Obsolete("Use X instead. Removed in 2.0.", error: false)]` in the minor
release that introduces its replacement. Keep the old member functional for the whole major line
and document the replacement in this file/release notes. An `[Obsolete]` marker is recorded in the
baseline and may be added in a minor release; removing the member waits for 2.0. Avoid silent
behavior changes under an unchanged signature.

For an SDK consumer:

```powershell
# 1. Review only; nothing is written.
./bim.ps1 upgrade -Version 1.1.0 -Preview -Json

# 2. Resolve conflicts (customized version pin, disagrees with SDK, or a multi-project drift).
# 3. Apply only managed version fields; custom modules, settings and manifest identity stay intact.
./bim.ps1 upgrade -Version 1.1.0 -Apply -Json

# 4. Rebuild and rerun tests against the new package year.
dotnet build MyModule.csproj -c Release -p:RevitYear=24
```

For a source/submodule consumer, merge the template/submodule change normally; `bim upgrade` leaves
`Nice3point.Revit.Sdk` source projects untouched. When migrating an old member to its replacement,
follow the `[Obsolete]` message, compile with warnings visible and rerun module manifest/load tests.

## Runnable examples

1. **Fresh SDK module:** [examples/README.md](../examples/README.md) and
   [Example.SdkModule.csproj](../examples/SdkModule/Example.SdkModule.csproj). `make package-sdk` then
   `dotnet build examples/SdkModule/Example.SdkModule.csproj -c Release -p:RevitYear=24` restores only
   from the local feed and compiles a module with a v1.0 manifest, host/Revit range and dependency.
2. **Module manifest + profile management:** [MODULES.md](MODULES.md). `./bim.ps1 profile -List`
   shows local profiles; `./bim.ps1 profile -Disable bimcontour.parameterchecker` edits the active
   profile; restart Revit to apply. Disabled modules are never instantiated or called.
3. **Representative existing consumer upgrade:** `pwsh -File tooling/test-upgrade.ps1` builds a
   0.5.0 SDK project with custom module/settings/manifest, previews 1.0.0, applies managed changes,
   preserves custom files, rejects a conflicting pin atomically and verifies the second run is
   idempotent.
4. **Freshly generated consumer:** `pwsh -File tooling/package/test-consumer.ps1 -FeedDirectory artifacts/packages`
   builds a clean project for Revit 22–27 through the SDK, tests the BIMC010 build guard, packs the
   module with `bim package`, installs all three packed dotnet templates and generates a renamed
   platform. `tooling/test-template.ps1 -Revit 24` verifies the source template workflow and staging.

## Compatibility matrix

See [COMPATIBILITY.md](COMPATIBILITY.md) for separate build, live test and installer status per
Revit year and known limitations. A build result is not a live Revit or installer result.
