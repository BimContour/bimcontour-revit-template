# Publishing BimContour packages to NuGet.org

The external registry target is **nuget.org** (`https://api.nuget.org/v3/index.json`). Publishing is
manual and two-phase: validate with `publish=false`, then explicitly run with `publish=true`.
Packages are never pushed by a branch build or by tagging `v*` implicitly.

## GitHub Packages (organization visibility)

The same manual workflow can publish the package set to the **BimContour** GitHub organization's
NuGet registry: `https://nuget.pkg.github.com/BimContour/index.json`. The workflow has
`packages: write`, uses the built-in `GITHUB_TOKEN` (no long-lived secret), authenticates a temporary
NuGet.config and removes it after the push. Select `registry=github-packages` or `registry=both`
when dispatching. They are then visible in the repository and organization **Packages** tabs (and
consumable with a GitHub token that has `read:packages`). nuget.org and GitHub Packages are
separate registries: publishing to one does not populate the other.

### GitHub Packages visibility limitation

GitHub's Packages REST API does not support changing NuGet package visibility (`PATCH` returns 404);
packages uploaded with `GITHUB_TOKEN` default to private. The workflow cannot make them public via
API and deliberately does not attempt it. To publish future versions publicly by default, an
organization owner should open **Organization settings → Packages → Package creation** and enable
**Public**. Existing NuGet packages must be changed individually in the web UI: open
`https://github.com/orgs/BimContour/packages?repo_name=bimcontour-revit-template`, choose a package,
then **Package settings → Danger zone → Change visibility → Public**. This is a one-time manual
security setting; never grant broader package scopes to the workflow just to attempt a visibility
change. Publishing to nuget.org remains public and unaffected.

## Trusted Publishing setup (preferred)

The workflow requests a short-lived key via `NuGet/login@v1` and GitHub OIDC; no long-lived secret is
needed for the normal path. On nuget.org create a Trusted Publisher Policy with:

| Field | Value |
|---|---|
| Policy Name | any descriptive name, e.g. `BimContour Revit packages` |
| Package Owner | `bendylot` (the nuget.org profile owning the packages) |
| CI/CD Provider | `GitHub Actions` |
| Repository Owner | `BimContour` |
| Repository | `bimcontour-revit-template` |
| Workflow File | `packages.yml` — file name only, no `.github/workflows/` path or YAML display name |
| Environment | `production` |
| Scope | `Push new packages and package versions` for the first publication |
| Glob Patterns and Packages | `BimContour.Revit.*` |

The GitHub environment `production` exists and the repository variable `NUGET_USER` is `bendylot`.
The workflow file must also exist on the repository's default branch before nuget.org can validate
the policy; commit/push the workflow and scripts before creating the policy or running it.

For a fallback bootstrap when a policy cannot be created before any package exists, create an API
key scoped to `BimContour.Revit.*` with **Push new packages and package owners**, store it as the
`production` environment secret `NUGET_API_KEY`, and run the workflow with `-f auth=api-key`.
After at least one package exists, create the Trusted Publisher Policy and use `auth=trusted` again;
delete the long-lived key when it is no longer needed. Local CLI publishes still use a scoped key
only in the process environment variable `NUGET_API_KEY`; never echo it or pass it as a parameter.

## GitHub Actions — review then publish

The manual workflow is [.github/workflows/packages.yml](../.github/workflows/packages.yml). It checks
out the repository, packs all 45 packages for the requested version, builds the clean external SDK
consumer for Revit 22–27, validates every package payload, and then either performs a WhatIf dry-run
or pushes to nuget.org.

```powershell
# Dry-run: no secret/policy needed, no registry contact. Uploads the package set as a workflow artifact.
gh workflow run packages.yml --repo BimContour/bimcontour-revit-template -f version=1.0.0 -f publish=false

# Trusted Publishing via OIDC (default auth=trusted):
gh workflow run packages.yml --repo BimContour/bimcontour-revit-template -f version=1.0.0 -f publish=true -f auth=trusted -f registry=both

# API-key bootstrap/fallback only:
gh workflow run packages.yml --repo BimContour/bimcontour-revit-template -f version=1.0.0 -f publish=true -f auth=api-key

gh run watch --repo BimContour/bimcontour-revit-template
```

The `publish=true` path fails before any push when trusted login returns no key or the fallback
secret is absent. The job uses a concurrency group to avoid overlapping publications. Either
short-lived OIDC key or fallback key is passed only to `dotnet nuget push` in the final step and
defensively redacted from any error output. Push uses `--skip-duplicate`: a retry skips an
identical package that already exists instead of failing or replacing it. NuGet pushes are
append-only; a bad immutable version must be deprecated (not reused), and a fixed build needs a new
version.

## Local preflight and publish

```powershell
make package-sdk
make test-publish

# Actual push from an authenticated owner machine (set the secret out-of-band):
$env:NUGET_API_KEY = '<read from secure storage, do not put in shell history>'
pwsh ./tooling/package/publish-sdk.ps1 -PackagesDirectory artifacts/packages -Version 1.0.0
Remove-Item Env:NUGET_API_KEY
```

`publish-sdk.ps1` first validates the complete expected set for the version:

- three base-version packages: `BimContour.Revit.Sdk`, `.Analyzers`, `.Templates`;
- seven shared libraries × six Revit years at `<version>-r22` … `<version>-r27`;
- nuspec identity/version matches the filename, MIT license expression and README are present;
- shared packages contain their library DLL; SDK contains `Sdk/Sdk.props`, `Sdk/Sdk.targets` and
  the analyzer; analyzer package contains its analyzer DLL; templates contain platform/module/command
  `.template.config/template.json` payloads.

`-WhatIf` prints the 45 planned pushes with size and SHA-256 and exits without network or
credentials. A real run writes `artifacts/packages/publish-receipt-<version>.json` containing ids,
versions, hashes, source and per-package push result — never the API key. A failure stops at the
first failed push; rerunning after fixing the cause resumes safely with `--skip-duplicate`.

## Verify after publication

After the workflow succeeds (allow time for nuget.org indexing), verify from a clean cache/feed:

```powershell
dotnet package search BimContour.Revit --source https://api.nuget.org/v3/index.json --exact-match
dotnet nuget delete --help   # unlisting is not deletion; immutable published versions remain
```

Also check the nuget.org package pages show the README and MIT license. Then rerun
`tooling/package/test-consumer.ps1` with a `NuGet.config` that uses only nuget.org (not the local
feed) to prove the external packages restore. Only after that real run should the compatibility
record mark external registry publication as verified.

## What has been verified in this working tree

- `pack-sdk.ps1` rebuilt 45 v1.0.0 packages with repository URL, MIT license expression/README
  metadata.
- `publish-sdk.ps1 -WhatIf` validated all 45 identities/payloads and printed exactly 45 planned
  pushes (no network, no API key).
- **Not verified:** GitHub Actions execution of `packages.yml`, actual nuget.org push/ownership,
  post-push indexing or restore from the public feed. Those require credentials and a pushed commit.
