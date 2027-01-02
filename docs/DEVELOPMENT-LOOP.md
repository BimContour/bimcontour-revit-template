# Choosing a Revit development loop

Status: source and documentation review against
[v1.0.0](https://github.com/BimContour/bimcontour-revit-template/releases/tag/v1.0.0)
(`91ff0ca`), 2027-01-02. This is **not** a timed benchmark and makes no speed claim.

## Decision for the first article

Lead with maintaining a family of compiled C# tools. Generate a WPF module, change both its
logic and XAML, then reopen it from the original ribbon button and verify which assembly is
running. Avoid claims of exclusive hot reload or faster execution.

This review does not replace hands-on evidence from the
[first-run verification](V1.0.0-FIRST-RUN-VERIFICATION.md). The comparison below explains when
another tool is a better fit and which BimContour behaviours the article must demonstrate.

## Findings

| Alternative | When to choose it | What BimContour should demonstrate |
|---|---|---|
| [Nice3point RevitTemplates](https://github.com/Nice3point/RevitTemplates#template-features) | A standard add-in or solution with package-based installation and IDE entry points. The upstream templates already offer multi-version builds, WPF/MVVM, dependency injection, CI, an installer and Autodesk Store bundle projects. | Build on the Nice3point stack. Generate a second compiled module that shares one host, settings infrastructure, ribbon, help and diagnostics. A single command rarely justifies all of these conventions. BimContour's distinct layer is its modular host and its host-packaging pipeline, not the existence of installers. |
| [pyRevit](https://github.com/pyrevitlabs/pyRevit/blob/develop/docs/build-extensions/how-pyrevit-works.md) | A script or extension bundle with folder-based UI and Reload. Its [CLI and telemetry](https://github.com/pyrevitlabs/pyRevit) address team deployment and usage. | Show the compiled C# and WPF lifecycle. Updating an existing ribbon registration still requires a restart here. The developer dashboard diagnoses one session, not fleet usage. |
| [Revit Add-In Manager](https://github.com/chuongmep/RevitAddInManager) | Run an external command from rebuilt assemblies without restarting Revit. | Show replacement of a modeless window from the original product button and how to diagnose a failed load. |
| [ricaun CommandLoader](https://github.com/ricaun-io/RevitAddin.CommandLoader) | Compile an external command and expose a button in an open session. | Show how the same module goes from a Debug iteration to a sealed Release payload. For a small experiment the full host adds setup. |

## What the article must show

1. Generate a renamed platform and its `WallChecker` module, then click the generated ribbon
   button in Revit.
2. Change both a C# expression and a XAML label, save, build and deploy without restarting the
   Revit process.
3. Reopen **WallChecker** from the original button. Both changes appear together and the
   developer dashboard distinguishes the loaded stamp from the newest stamp on disk.
4. Break the build. Watch reports the failure, does not deploy, and the previously deployed
   module remains usable.
5. Close and reopen the review window during a parameter change, and confirm that rejecting
   or closing it leaves the model unchanged.

The first four steps exercise the source workflow. A Release build is sealed and is not
hot-reloaded; installing a new Release still requires closing Revit.

## Evidence and limits

- [V0.2-VERIFICATION.md](V0.2-VERIFICATION.md) is the historical live record. It was captured on
  a generated platform before the v1.0 module manifests and local-version fix, so its
  `0.0.0.N` module versions must not be presented as v1.0.0 results.
- [V1.0-VERIFICATION.md](V1.0-VERIFICATION.md) separates package, SDK-consumer and build checks
  from live Revit checks. It did not certify the release binary in an interactive session.
- [V1.0.0-FIRST-RUN-VERIFICATION.md](V1.0.0-FIRST-RUN-VERIFICATION.md) records the release-tag
  run, the installed binary check and the separate generated-platform check. Read its table
  before stating which Revit years are live-tested.
- [HotReloadRuntime.cs](../src/BimContour.Revit.Platform/HotReload/HotReloadRuntime.cs) and
  [FIRST-RUN.md](FIRST-RUN.md) define the reload boundary. Host, platform, abstractions, hot
  reload runtime, shared build inputs, profiles and existing ribbon registrations need a
  restart.

## Remaining benchmark — not run

The following is the protocol for a later, separately published measurement. It is not
evidence that one tool is faster. No five-run timings have been collected for this revision.

- Pin Windows build, CPU/RAM, Revit build, SDK/runtime versions, exact tool commits, a disposable
  model, UI language, hardware and whether the model is local or workshared.
- Separate one-time setup (installation, template generation, first build, initial deployment)
  from the warm editing loop.
- For every compatible tool, make the same visible output change, run it in the active document
  and record the document title, observed output, manual steps, restarts, failures and the
  save-to-visible duration for five warm runs. Publish the median and all raw runs.
- Exercise the modeless WPF/XAML scenario separately where the tool supports it. Mark tools
  that cannot run that scenario as out of scope for that comparison rather than assigning a
  zero or inferred time.
- Attach raw observations and versions before publishing any speed comparison. Until then,
  this repository states only the workflow differences documented above.
