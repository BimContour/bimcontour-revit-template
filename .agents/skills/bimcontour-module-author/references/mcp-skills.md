# MCP skills

The optional `BimContour.Revit.Mcp` module scans loaded module assemblies for skills. A skill is a
public concrete class implementing `IBimContourSkill` with a public parameterless constructor. Its
constructor stays side-effect free: the catalog may construct it while listing tools. No module
registers a scanned skill manually. Constructor-injected skills can be registered explicitly through
`BimContourSkillRegistry`, but a stateless parameterless skill is simpler and is what
`ParameterCheckerSkill` demonstrates.

## Contract

`IBimContourSkill` supplies:

- `Id` — stable machine identity such as `parameter_checker.check`; it becomes the MCP tool name
  `skill_parameter_checker_check` (lowercase; every non-alphanumeric character becomes `_`).
- `Plugin`, `Name`, `Description` — user-facing text. Resolve it through
  `BimContourSkillContext.IsRussian` / `.Text(ru, en)`, which the MCP runtime sets from Revit's UI
  language before listing.
- `IsReadOnly` — `true` for checks such as ParameterChecker. It allows the tool to run without model
  modification permission. Never claim read-only for a skill that writes.
- `Execute(UIApplication, BimContourSkillArguments)` — runs on the Revit thread in the MCP skill
  external event. Return an object the bridge can serialize (anonymous objects, arrays, simple
  records/dictionaries). Do not return WPF objects, Revit elements or exceptions as data.

Implement `IBimContourSkillWithArguments` to publish an `inputSchema` and get malformed top-level
arguments rejected before dispatch. Each `BimContourSkillArgument` has a name, localized hint,
`required` and `isArray`. Values arrive normalized as strings (scalar has one item); parse numbers
with `CultureInfo.InvariantCulture`. The bridge validates shape, not domain rules, so validate
positive ids, ranges and missing values in the skill and throw a clear localized
`InvalidOperationException`.

## Permissions and failure behavior

- Skills are opt-in. `McpSettings.SkillPermissions` is empty by default; a newly discovered id is
  hidden from `tools/list` and cannot be called until the user enables it on the **MCP → Skills**
  tab. Never write directly to that permission map or bypass the catalog.
- The MCP module is optional at build time (`<Platform>IncludeMcp=false`) and at runtime. A module
  may reference only `Abstractions` (for the skill interfaces) and its own code; it must not reference
  `BimContour.Revit.Mcp`. The ribbon button and tests must pass with MCP absent.
- Return structured `summary` and `issues`; include a stable machine `kind` and optionally localized
  display text. Report partial data explicitly (ParameterChecker returns `missingElementIds` and
  sets `ok` false when any requested id was absent).
- Read-only skills still execute inside Revit. Do not start transactions or touch `Document` in a
  property getter or constructor. Keep work bounded and cancellation-friendly where possible.

## Model writes and typed operations

Do not add a writing skill casually. The existing skill contract remains read-only-oriented;
under `mutationMode: "preview_required"` a legacy/direct skill write is refused because it cannot
produce and consume a rollback approval. New model writes should be typed operations instead:
implement `IRevitOperation<TInput,TResult>` in the module and register it with
`OperationRegistrationOptions { ExposeToMcp = true }`. The operation gets a derived JSON Schema,
dynamic `bim_op_*` MCP tool, strict rollback preview and single-use approval, audit and optional
read-back from the shared dispatcher. It must not reference `BimContour.Revit.Mcp`; see
[operations.md](operations.md) and `parameterchecker.set_text_parameter`.

Skills registered through `IBimContourSkill`, `IBimContourSkillWithArguments` and
`BimContourSkillRegistry` keep their ids, argument normalization and per-skill permissions. The
Audit profile still exposes only read-only tools; operation exposure never widens it to writes.

## ParameterChecker example

`src/BimContour.Revit.ParameterChecker/ParameterCheckerSkill.cs`:

- id `parameter_checker.check`, tool `skill_parameter_checker_check`;
- optional `elementIds` array; omitted means the current Revit selection;
- loads the same `%PUBLIC%\Documents\BimContour\ParameterChecker\settings.json` rules as the window;
- calls `ParameterCheckEvaluator`, which delegates to the pure `ParameterCheckEngine`;
- returns `ok`, `readOnly`, `document`, `summary` and `issues`;
- throws localized errors for no active document, no selection, invalid ids, no rules or unsupported
  ids on older Revit versions.

To enable it, build with MCP included, open the MCP window, **Skills**, enable the skill, then call
its tool with an MCP client. The test-template job also builds a host with MCP excluded to ensure
the reference module still ships. A live MCP tool call requires a running licensed Revit and an
enabled bridge; record it separately from pure Core tests.
