# Review, packaging and release preparation

## Before handing back

1. Inspect `git status --short` and the complete diff, including generated project/template
   exclusions and localized help. Remove build output, temp trees, test reports and secrets.
2. Run `make build REVIT=24`, `make test`, `make lint-xaml`, `make lint-cjk` and `make format-check`.
   For contract or template changes run the original checkout's `tooling/test-template.ps1` for the
   supported years you can honestly record; the CI matrix is 22–27. Run Revit-hosted tests/live
   checks only against installed, licensed Revit versions. Report unverified combinations.
3. Update `README.md`, `docs/`, `CHANGELOG`/`RELEASE_NOTES.md` if present, the localized in-app help
   and installer description. Roadmap issues stay open until their acceptance checks are verified.
4. Write a concise English commit message. Do not commit/push/publish unless the user authorized
   that part of the workflow.

## Payload and installer anatomy

The host `Release.RNN` publish output contains loose shared platform assemblies (`Host`,
`Abstractions`, `Platform`, `HotReload.Core`, `Ui`, `Ui.Core`, WPF-UI, Nice3point toolkit/extensions,
CommunityToolkit.Mvvm, Markdig), each module DLL with its loose dependencies and Core, and
`docs-for-user`. `tooling/seal/seal-modules.ps1 -PublishDir <host folder in publish> -RevitVersion 20NN`
merges each module's private dependencies and Core into its DLL with ILRepack, removes merged files
and verifies loose remaining references. New module projects should be discovered automatically
from `BimContour.Revit.*.dll`; never add production modules here. Test a seal for a new module
because missing loose dependencies fail only at runtime.

`tooling/release/stage-addin.ps1 -PublishRoot <publish> -StageDir <dist/RevitNNNN>` copies the host
folder into the isolated `BimContour.Revit.Template` payload and writes a manifest with its own
identity pointing at that folder. Do not edit the source manifest for distribution.

The standalone template is assembled by `.github/workflows/release.yml` for Revit 2022–2027:

- build each year's host in Release, seal modules, stage;
- publish `BimContour.Revit.Mcp.Server` as the stdio server;
- compile `installer/BimContour.Revit.Template.Setup.iss`; it installs only the template payloads
  plus the MCP server per user;
- attach `BimContour.Revit.Template.Setup-<version>.exe` to a GitHub release.

The installer ships Sample, Ribbon Settings and MCP as the standalone template. Production
modules, including parameter checking, and their release automation belong in
[bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins). Verify compatibility before changing any
submodule pointer there.

## Release preparation is explicit

- Workflow files under `.github/workflows` are production automation. Edit them only for an explicitly
  requested release/tooling change. The `release` workflow triggers on `v*` tags or manual
  `workflow_dispatch` with a numeric version; prefer preparing notes/version and let the user decide
  to tag/publish when not asked.
- Local `make seal REVIT=24` only writes under the build output. Inspect the result; do not install
  it over a user's Revit.
- `RELEASE_NOTES.md` uses the `{{VERSION}}` placeholder replaced by workflow. Keep features,
  supported Revit versions, installer contents and safety statements accurate.
- Signing is optional and driven by repository secrets; never request, print or add secrets, PFX
  files or passwords. Do not create releases or upload artifacts from an ordinary development task.
- Version numbers come from the release tag via `-p:Version=`. Do not hand-edit generated
  `Directory.Build.props` versions for a feature branch.

For a local package smoke test use a disposable output directory and `test-template.ps1`; it creates
the renamed project and inspects staged install inputs without compiling or publishing a release.
