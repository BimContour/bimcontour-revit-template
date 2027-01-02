# Module-author analyzers and build checks (v0.5)

`BimContour.Revit.Analyzers` is a Roslyn analyzer assembly packed into
`BimContour.Revit.Analyzers` and bundled in `BimContour.Revit.Sdk`. SDK consumers receive the
diagnostics automatically. Source-template projects do not reference the analyzer by default, so
existing source/submodule builds keep their behavior. The analyzer assembly also provides a code
fix provider for IDE use (`Microsoft.CodeAnalysis.CSharp.Workspaces`).

| ID | Default | Detects | Suggested action |
|---|---|---|---|
| `BIMC001` | Error | A project whose assembly name ends in `.Core` has `using Autodesk.Revit...` or a qualified `Autodesk.Revit.*` reference. | Move the adapter to the Revit module; keep rules/schemas/operations Core Revit-free. |
| `BIMC002` | Warning | A concrete class derives directly from Nice3point `ExternalCommand` instead of `HotCommand`/`OperationRibbonCommand`. | Derive from `HotCommand` or `OperationRibbonCommand` so clicks select the newest stamped build. |
| `BIMC003` | Warning | Direct `ElementId.IntegerValue` or `ElementId.Value` access outside `RevitIdCompat`/`ElementIdCompat`/`ElementIdExtensions`. | Use the version-neutral helper for Revit 2022–2027. |
| `BIMC004` | Warning | `Task.Run`, `Task.Factory.StartNew` or `new Thread(...)` appears in a module compilation. | Use `RevitTaskExecutor`, an `ExternalEvent` or the shared operation dispatcher for Revit API work. |
| `BIMC005` | Warning | A non-static field or property is typed as `Autodesk.Revit.DB.Document`. | Store a document key/stable ids and resolve the live document per call. |
| `BIMC006` | Warning | A C# string literal starts with `/` and contains `;component/`. | Use a relative WPF resource path; absolute stamped-assembly pack URIs break hot reload. |
| `BIMC007` | Warning | The same literal id appears in more than one `OperationId.Parse("...")` within one project. | Use a unique stable operation id. Cross-project duplicates are rejected at runtime by the shared registry. |
| `BIMC008` | Warning | A concrete `ExternalCommand`/`HotCommand`/`OperationRibbonCommand` command has no `[Transaction(...)]`. | Add the minimum explicit transaction mode; the code fix adds `[Transaction(TransactionMode.Manual)]` and the missing `using Autodesk.Revit.Attributes;`. |
| `BIMC009` | Warning | A `+=` subscription to an observed lifetime event (`Idling`, `DocumentOpened`, `DocumentChanged`, `DocumentClosing`, `ViewActivated`, `DialogBoxShowing`, `Closing`, `Closed`) has no `-=` in the same type within the compilation. | Unsubscribe in shutdown/dispose. |
| `BIMC010` | Error (MSBuild target) | A module project (`BimContourModule=true`) contains `*.addin` files in its project directory. | Keep one manifest in the host; set `BimContourModule=false` on that single host project. |

## Examples and tests

`tests/BimContour.Revit.Analyzers.Tests` compiles snippets with Roslyn in memory and has positive
and negative cases for each analyzer: Revit using in `.Core` vs module, direct `ExternalCommand` vs
`HotCommand` with a transaction, missing transaction attribute, direct ElementId reads vs compat
helper, background work/retained document/unreleased event vs clean static/local usage and matching
unsubscribe, absolute vs relative WPF resource string, and duplicate vs distinct operation ids.
`TransactionCodeFixAddsUsingAndManualAttribute` applies the code fix action and asserts the using and
attribute output. The external consumer test in `tooling/package/test-consumer.ps1` creates a stray
`.addin` in an SDK consumer and asserts build failure with `BIMC010`; removing it restores a clean
build.

## Heuristic limits

These diagnostics are guardrails, not a proof of runtime safety:

- `BIMC001` checks syntax references in the compiled project; it cannot see a Revit type hidden in a
  generated reference or a transitive assembly, and it does not replace project-reference review.
- `BIMC002` only catches direct Nice3point `ExternalCommand` inheritance in source; commands from
  other frameworks or compiled dependencies are not inspected.
- `BIMC003` flags every direct `.Value`/`.IntegerValue` receiver whose semantic type is ElementId;
  it intentionally exempts only the named compatibility helpers. Generated/interpolated code and
  reflection-based access are outside the rule.
- `BIMC004` flags the thread-start API, not what the lambda actually touches. It may warn on a
  background job that genuinely never calls Revit API (suppress locally with justification) and
  cannot prove a dispatcher/event callback is on the correct thread.
- `BIMC005` checks fields/properties in source types. Captured locals in long-lived closures,
  collection contents and dependency-injected singletons are not tracked; static fields are exempt
  from this warning because they are often deliberate caches.
- `BIMC006` covers C# string literals only. XAML pack URIs are covered by `make lint-xaml`, which
  scans `.xaml` and C# for absolute hot-module pack URIs; resource aliases built dynamically need
  review.
- `BIMC007` only compares literal `OperationId.Parse` calls in one compilation. Ids assembled at
  runtime, from constants or across modules are enforced by `OperationRegistry` at startup/hot reload.
- `BIMC008` checks the attribute's presence on concrete source command types; it cannot validate that
  the declared mode is the minimum required mode.
- `BIMC009` is a coarse same-type/same-compilation heuristic. A matching `-=` anywhere suppresses it
  even if the path is unreachable; conditional/event-list subscriptions, lambdas kept in fields and
  subscriptions in base/external types require manual review. It flags observed lifecycle event
  names only.
- `BIMC010` checks manifests directly in the project directory. Manifests generated after build or
  placed in subdirectories/other projects need separate review.

Suppress a warning locally only with a reason, for example
`#pragma warning disable BIMC004 // background job does not touch Revit API`.
