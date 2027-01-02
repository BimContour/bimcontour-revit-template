# Module, command, window, settings and help

## Project layout

A feature normally has two projects:

| Project | Responsibility | Revit API |
|---|---|---|
| `src/BimContour.Revit.<Feature>.Core` | Pure rules, snapshots, result models, formatting decisions | Never |
| `src/BimContour.Revit.<Feature>` | Revit adapter, plugin, command, view models, WPF window, optional skill | Yes, through the SDK's versioned references |

The module `.csproj` is a library using `Nice3point.Revit.Sdk`, with `PublishAddin=false`,
`IsRepackable=false`, `UseWPF=true`, all `Debug.R22`…`Debug.R27` and `Release.R22`…`Release.R27`
configurations, and the same package pattern as `BimContour.Revit.Sample`. Reference `Abstractions`,
`Ui`, `Platform` and its Core project. A module that uses the shared file logger and logging defaults
source-links `..\Shared.PluginInfrastructure\**\*.cs`; do not make that a loose shared assembly.

Register the module in three places:

1. the module project is part of the `.slnx` solution;
2. the host has a `ProjectReference` to it, so its DLL and dependencies flow to the payload;
3. the host copies `docs-for-user/<Module>/**/*.md` with `LinkBase`, `CopyToOutputDirectory`,
   `CopyToPublishDirectory` and `PublishDirectory`.

`tooling/new-module.ps1` / `./bim.ps1 add module <Name>` performs these steps, including adding a
platform-prefixed host reference and help content. Inspect its diff. The host is the only add-in
manifest owner.

## Plugin entry point

Implement `IBimContourPlugin` from `BimContour.Revit.Abstractions`:

- `Name` is a stable diagnostic identity. Use the full module root, for example
  `BimContour.Revit.MyModule`.
- `OnStartup(UIControlledApplication)` resolves the localized display name from
  `application.IsRussian()`, starts the module container, then creates its ribbon. If the assembly is
  a hot replacement (`HotReloadRuntime.IsStartingHotModule`), return before creating ribbon items.
- `OnShutdown(UIControlledApplication)` persists geometry of the window that was actually shown.
  WPF does not raise `Closing` for plugin windows when Revit exits.
- Optional `IBimContourUiPlugin` gives access to the live `UIApplication` on the first Idling after
  startup. Keep that callback short.

`SamplePlugin`, `SampleManager` and `Host` show the minimal module setup; `RibbonSettingsPlugin`
shows a singleton modeless window on the shared tab. A production plugin's own `Host` typically
uses `ServiceCollection` and `AddLoggingDefaults(controlledApplication, "<Module>")`, registers its
settings store, `RevitTaskExecutor`, `InstructionManager`, view model, window and manager, and
exposes `GetService<T>()`. A hot build has a new assembly identity and new static container state.
Do not cache instances across rebuilds in stable platform statics. For DI, selection and skill
examples, read the owning plugin in
[bimcontour-revit-plugins](https://github.com/BimContour/bimcontour-revit-plugins).

## Ribbon command

Create commands as `HotCommand` (from `BimContour.Revit.Ui.HotReload`) with an explicit
`[Transaction(TransactionMode.ReadOnly)]`, `[Transaction(TransactionMode.Manual)]` or the minimum
mode the work needs. `RunOwn(UIApplication)` is the command body.

Join the shared tab instead of creating another tab:

```csharp
var panel = BimContourPanel.GetOrCreatePanel(
    application,
    BimContourGroups.Parameters.Resolve(isRussian));
if (BimContourPanel.HasPushButton<CheckParametersCommand>(panel)) return;

var icons = RibbonIcons.For<CheckParametersCommand>();
panel.AddPushButton<CheckParametersCommand>(buttonText.Resolve(isRussian))
    .SetImage(icons.Small)
    .SetLargeImage(icons.Large)
    .SetToolTip(toolTip.Resolve(isRussian))
    .SetLongDescription(description.Resolve(isRussian));
```

`BimContourGroups` supplies localized shared group names. `RibbonIcons.For<T>()` derives the pack
URIs from the command assembly, which matters because Debug assembly names are stamped. The
scaffolded module adds its own unframed button to the shared tab's Main panel through
`BimContourPanel`; add localized text, a tooltip and the module's generated icon resources as the
feature matures.

The loader routes each ribbon click by the invoked command's type, so a module may expose several
`HotCommand` classes; each replacement build instantiates the matching type with a public
parameterless constructor. The developer dashboard shows one Run action per module and invokes the
first eligible `HotCommand` it finds, which is the primary command for single-command modules. A
scaffolded `add command` adds another command file but does not register a ribbon button: wire it in
the plugin's startup (`application.CreateRibbonPanel` / `panel.AddItem`) when it should be visible.
For model-changing business logic derive the command from
`BimContour.Revit.Ui.Operations.OperationRibbonCommand<TInput, TResult>` instead of calling
`HotCommand`/`RevitTaskExecutor` directly. It keeps the hot-reload route, opens the shared progress
window, passes a fresh cancellation token and executes through the shared operation dispatcher.
Register the operation in the plugin's `OnStartup` and dispose the registration lease in
`OnShutdown`; see [operations.md](operations.md) and `SetTextParameterCommand`.

## Modeless WPF window

Derive from `BimContour.Revit.Ui.Windows.PluginWindow` (code-behind partial class) and use
`windows:PluginWindow` as the XAML root. It applies the Fluent theme, hides instead of closing,
tracks the native frame and owns geometry persistence hooks. Add a `ui:TitleBar` or the shared
`controls:PluginTitleBar`; merge `<ui:ControlsDictionary />` and `<controls:UiResources />` in the
window resources.

Create one instance per module build and call `ShowOwned(application.MainWindowHandle)`. Reuse it on
later clicks. In the constructor call `RestoreGeometry(LoadSettings)`, optionally
`WindowStatePersistence.AttachPerTab(this, tabs, LoadSettings, SaveSettings)` and
`ColumnWidthsPersistence.Track(grid, "Module.Grid", LoadSettings, SaveSettings)`. Load and save
`AppSettings : UiSettings` through the module's `JsonSettingsStore<AppSettings>`; the store writes
under `%PUBLIC%\Documents\BimContour\<Module>\settings.json` (or the generated platform's root).

For table windows use `Style="{StaticResource FilterableTableStyle}"`, set
`tables:TableFiltering.FilterPath` on filterable columns and use `controls:TableEmptyOverlay` with
`IsEmpty`/`Message` bound to the view model. `TableFiltering.EnsureController(grid)` returns the
controller; subscribe to `Changed` to refresh empty-state text. `StatusMessageBar` and
`SelectionActionBar` exist in the shared Ui; the action bar has fixed Russian text, so a localized
module may compose its own action row with the same behavior.

**Never write an absolute pack URI to a hot module assembly in XAML or code.** Its Debug assembly
name carries a stamp, so `/BimContour.Revit.MyModule;component/...` fails at runtime. Use relative
URIs such as `../Resources/Icons/RibbonIcon16.png` for module resources. `make lint-xaml` enforces
this. Icons come from `icons.json` via `make icons` (MDI symbols are downloaded and cached).

## Revit API context, selection and settings

WPF click handlers are not a valid Revit API context. Marshal reads, selection and transactions
through `RevitTaskExecutor.Post(...)`: its Toolkit external event drains a queue on the Revit thread.
Update bound properties on the captured dispatcher with `_dispatcher.InvokeIfNeeded(...)`. Capture
strings/rows before posting. Do not call Revit from a timer.

Store document identity with `DocumentIdentity.Key(document)` alongside results. Element ids are
document-local. Before `Selection.SetElementIds` and `ShowElements`, verify that the active document
matches the source key and that the ids still resolve. Cap large selections and deduplicate ids.
For 64-bit ids across 2022–2027 use a version-neutral helper: `ElementId.Value` from 2024,
`IntegerValue` before, and reject values above `Int32.MaxValue` before constructing an old Revit id.

Settings belong in `AppSettings : UiSettings`. Use a `Normalize` hook for missing lists/dictionaries.
Persist only rules and geometry, never live Revit objects. A window editor can auto-save its
editable rules when a check starts and expose explicit Save/Restore defaults; a plugin may share
that store with its MCP skill.

## Help and localization

Resolve localized labels in code or constants from `LocalizedText`. Do not add another temporary
language switcher. For an in-app page, `new InstructionManager(() => DisplayName, docsRoot).Open()`
generates an offline HTML site under `%PUBLIC%\Documents\BimContour\<Module>\Docs` and opens the
default browser. The title provider reads the current localized name each time.

A localized module keeps separate `docs-for-user/ru` and `docs-for-user/en` trees and chooses the
root from the session language; both trees ship. Existing Sample docs are Russian, matching their
original content. When adding a localized module, update both languages when behavior or defaults
change.
