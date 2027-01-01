# ParameterChecker walkthrough

ParameterChecker is the complete reference feature for v0.2. Sample stays the minimal reference.

| File | Why it exists |
|---|---|
| `src/BimContour.Revit.ParameterChecker.Core/ParameterCheckRules.cs` | Parses editable rules; trims, removes blanks and deduplicates case-insensitively |
| `.../ParameterCheckEngine.cs` | Pure read-only decisions: missing, empty and placeholder issues |
| `.../ElementSnapshot.cs`, `ParameterObservation.cs`, `ParameterIssue.cs`, `ParameterCheckReport.cs` | Revit-free input/output model |
| `tests/BimContour.Revit.ParameterChecker.Core.Tests/ParameterCheckEngineTests.cs` | TUnit coverage for rules, counts, ordering and errors |
| `src/BimContour.Revit.ParameterChecker/ParameterCheckEvaluator.cs` | Revit adapter: reads instance parameters, resolves `Mark` to localized `ALL_MODEL_MARK`, invokes the engine |
| `.../ParameterCheckerSkill.cs` | Optional read-only MCP skill sharing settings and evaluator |
| `.../ParameterCheckerPlugin.cs`, `CheckParametersCommand.cs`, `Host.cs`, `ParameterCheckerManager.cs` | Ribbon entry point, DI, lifetime and persistence |
| `.../ViewModels/ParameterCheckerViewModel.cs` | RevitTaskExecutor actions, localized summary, selection, settings auto-save |
| `.../Views/ParameterCheckerWindow.xaml(.cs)` | Fluent modeless window, filterable results table, action row, settings tab |
| `.../ParameterCheckerText.cs`, `docs-for-user/{en,ru}` | English/Russian UI and help |
| `src/BimContour.Revit.Host/BimContour.Revit.Host.csproj` | References module, ships it and both help languages |
| `tooling/test-template.ps1` | Checks generated Debug-without-MCP and sealed Release-with-MCP payloads include it |

Runtime flow:

1. Revit starts the host. Host loads the module, calls `ParameterCheckerPlugin.OnStartup`; it
   localizes, starts DI and adds the button to the shared Parameters panel.
2. Clicking the button runs `CheckParametersCommand.RunOwn` in a read-only transaction. It shows the
   window. The timer-free WPF interaction never calls Revit directly.
3. **Check selection** parses and saves settings, posts a closure to `RevitTaskExecutor`, captures
   selected ids, reads snapshots and calls `ParameterCheckEngine`. The UI is updated on the dispatcher.
4. Result rows hold the source document key. **Select in Revit** posts another action, rejects a
   different active document, resolves live ids and sets selection/show-elements for the chosen rows.
5. With MCP loaded, the catalog discovers the parameterless `ParameterCheckerSkill`. After explicit
   permission in MCP → Skills, `skill_parameter_checker_check` reads the same settings file, accepts
   optional element ids or the current selection, and returns the same engine's structured report.

Rules are intentionally bounded: instance parameters only, no type parameters, geometry, linked
models or writes. `Mark` is the one built-in alias; other required names match visible parameter
names. This is a reference for wiring, not a full production validation suite.
