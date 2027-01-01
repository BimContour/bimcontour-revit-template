using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RibbonSettings.Ribbon;

/// <summary>
///     Owns the plugin buttons on the shared «BimContour» tab: builds the catalog once the modules
///     have added their buttons, applies the persisted visibility, group and display-format choices
///     and lets the settings window change them without restarting Revit. Large buttons are direct
///     panel items, small buttons live in <c>RibbonRowPanel</c> columns and the «В списке» format puts
///     buttons into the per-group «Ещё» pulldown.
/// </summary>
internal static class RibbonLayout
{
    /// <summary>Last item of every group dropdown; selecting it creates a custom group.</summary>
    internal const string CreateGroupOption = "+ создать новую группу";

    private const string MoreName = "BimContour.More";
    private const string RowPanelMarker = "BimContour.RowPanel";
    private const string LegacySettingsCommandName = "BimContour.Revit.Host.Ribbon.RibbonSettingsCommand";
    private const string LargeFormat = "large";
    private const string SmallFormat = "small";
    private const string ListFormat = "list";

    private static readonly string SettingsCommandName =
        typeof(StartupCommand).FullName ?? "BimContour.Revit.RibbonSettings.StartupCommand";

    private static readonly LocalizedText LargeFormatText = new("Крупная кнопка", "Large button");
    private static readonly LocalizedText SmallFormatText = new("Маленькая кнопка", "Small button");
    private static readonly LocalizedText ListFormatText = new("В списке", "In list");
    private static readonly LocalizedText MoreText = new("Ещё", "More");

    private static readonly List<RibbonGroupInfo> Groups = new();
    private static readonly List<RibbonButtonInfo> Buttons = new();
    private static readonly Dictionary<string, RibbonGroupInfo> GroupsByKey = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, RibbonButtonInfo> ButtonsByCommand = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Hidden = new(StringComparer.Ordinal);

    private static AppSettings _settings = new();
    private static UIControlledApplication? _application;
    private static RevitTaskExecutor? _executor;
    private static object? _ribbonTab;
    private static object? _settingsButtonAdItem;
    private static bool _hasSettingsButton;
    private static ImageSource? _moreIcon16;
    private static ImageSource? _moreIcon32;
    private static ImageSource? _fallbackIcon;
    private static bool _isRussian = true;
    private static int _nextOrder;

    /// <summary>Whether Revit runs in the Russian UI.</summary>
    public static bool IsRussian => _isRussian;

    /// <summary>The localized title of the ribbon-settings window.</summary>
    public static string WindowTitle => _isRussian ? "Настройка ленты" : "Ribbon settings";

    /// <summary>The loaded module settings, shared by the window geometry persistence and visibility state.</summary>
    public static AppSettings Settings => _settings;

    /// <summary>
    ///     Loads the module settings and prepares the group panels and the «Ещё» containers. The
    ///     module calls it from its own OnStartup, so ribbon groups it needs for the live layout
    ///     exist even when the module was loaded through hot reload after all plugin buttons were
    ///     created.
    /// </summary>
    /// <param name="application">The controlled application whose live ribbon is used.</param>
    /// <param name="isRussian">Whether Revit runs in the Russian UI.</param>
    public static void Prepare(UIControlledApplication application, bool isRussian)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));

        _application = application;
        _isRussian = isRussian;
        _settings = RibbonSettingsStore.Load();
        NormalizeSettings();
        Hidden.Clear();
        foreach (var commandName in _settings.HiddenRibbonButtons)
            Hidden.Add(commandName);

        _moreIcon16 = LoadIcon("MoreIcon16.png");
        _moreIcon32 = LoadIcon("MoreIcon32.png");
        _fallbackIcon = LoadIcon("RibbonIcon16.png");
        _ribbonTab = AdWindowsRibbon.FindTab(BimContourPanel.TabName);

        CacheGroups();
        ApplyGroupOrder();
    }

    /// <summary>
    ///     Creates the external event used to apply ribbon changes from the modeless settings window.
    ///     Called from the settings command, where a live UIApplication exists.
    /// </summary>
    public static void EnsureExecutor() => _executor ??= new RevitTaskExecutor();

    /// <summary>
    ///     Rescans the ribbon for buttons added after startup (for example by a hot-loaded module),
    ///     applies the saved layout and returns. Called on the Revit thread.
    /// </summary>
    public static void RefreshCatalog()
    {
        if (_application is null) return;

        ScanButtons();
        if (HasCustomLayout()) ApplyLayout();
    }

    /// <summary>
    ///     Refreshes the ribbon from the settings window: nudge the hot-reload watcher to pick up a
    ///     newly deployed module, rescan the buttons and reapply the saved layout, then invoke
    ///     <paramref name="completed" /> on the Revit thread so the window can rebuild its table.
    /// </summary>
    public static void RequestRefresh(Action? completed = null)
    {
        ExecuteOnRevit(() =>
        {
            HotReloadRuntime.RequestNewModuleScan();
            RefreshCatalog();
        }, completed);
    }

    /// <summary>The plugin buttons in catalog order.</summary>
    public static IReadOnlyList<RibbonButtonInfo> GetButtons() => new List<RibbonButtonInfo>(Buttons);

    /// <summary>The ribbon groups in their configured left-to-right order.</summary>
    public static IReadOnlyList<RibbonGroupInfo> GetGroups() => new List<RibbonGroupInfo>(Groups);

    /// <summary>The localized target group titles.</summary>
    public static IReadOnlyList<string> GetGroupChoices()
        => Groups.Select(group => group.Title).ToList();

    /// <summary>The localized button display-format titles.</summary>
    public static IReadOnlyList<string> GetFormatChoices()
    {
        var choices = new List<string>
        {
            LargeFormatText.Resolve(_isRussian),
            SmallFormatText.Resolve(_isRussian)
        };
        if (CanUseList) choices.Add(ListFormatText.Resolve(_isRussian));
        return choices;
    }

    /// <summary>Whether the button is currently enabled in the persisted ribbon settings.</summary>
    public static bool IsButtonVisible(RibbonButtonInfo button) => !Hidden.Contains(button.CommandName);

    /// <summary>The localized title of the group the button currently belongs to.</summary>
    public static string GetButtonGroupTitle(RibbonButtonInfo button)
    {
        var key = EffectiveGroupKey(button);
        return GroupsByKey.TryGetValue(key, out var group) ? group.Title : key;
    }

    /// <summary>The localized title of the button's current display format.</summary>
    public static string GetButtonFormatTitle(RibbonButtonInfo button)
        => FormatTitle(EffectiveFormatKey(button));

    /// <summary>Shows or hides one button and persists the choice.</summary>
    public static void SetButtonVisible(RibbonButtonInfo button, bool visible)
    {
        if (visible) Hidden.Remove(button.CommandName);
        else Hidden.Add(button.CommandName);

        ApplyLayoutAndSave();
    }

    /// <summary>Shows or hides every plugin button at once and persists the choice.</summary>
    public static void SetAllVisible(bool visible)
    {
        foreach (var button in Buttons)
        {
            if (visible) Hidden.Remove(button.CommandName);
            else Hidden.Add(button.CommandName);
        }

        ApplyLayoutAndSave();
    }

    /// <summary>Moves the button to the group with the given localized title and persists the choice.</summary>
    public static void SetButtonGroup(RibbonButtonInfo button, string groupTitle)
    {
        var group = Groups.Find(candidate =>
            string.Equals(candidate.Title, groupTitle, StringComparison.Ordinal));
        if (group is null) return;

        if (string.Equals(group.Key, button.DefaultGroupKey, StringComparison.Ordinal))
            _settings.RibbonButtonGroups.Remove(button.CommandName);
        else
            _settings.RibbonButtonGroups[button.CommandName] = group.Key;

        ApplyLayoutAndSave();
    }

    /// <summary>Changes the button display format and persists the choice.</summary>
    public static void SetButtonFormat(RibbonButtonInfo button, string formatTitle)
    {
        var format = FormatKeyFromTitle(formatTitle);
        if (format is null) return;

        if (string.Equals(format, LargeFormat, StringComparison.Ordinal))
            _settings.RibbonButtonFormats.Remove(button.CommandName);
        else
            _settings.RibbonButtonFormats[button.CommandName] = format;

        ApplyLayoutAndSave();
    }

    /// <summary>Persists the ribbon-settings window geometry.</summary>
    public static void SaveWindowSettings(UiSettings settings)
    {
        if (settings is AppSettings moduleSettings) RibbonSettingsStore.Save(moduleSettings);
    }

    private static void NormalizeSettings()
    {
        _settings.HiddenRibbonButtons ??= new List<string>();
        _settings.RibbonButtonGroups ??= new Dictionary<string, string>();
        _settings.RibbonButtonFormats ??= new Dictionary<string, string>();
        _settings.RibbonCustomGroups ??= new List<string>();
    }

    private static void CacheGroups()
    {
        Groups.Clear();
        GroupsByKey.Clear();
        if (_application is null) return;

        var panels = _application.GetRibbonPanels(BimContourPanel.TabName);
        foreach (var group in BimContourGroups.Ordered)
        {
            var key = group.Ru;
            var title = group.Resolve(_isRussian);
            var panel = panels.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, title, StringComparison.Ordinal));
            if (panel is null) continue;

            var adPanel = AdWindowsRibbon.FindPanel(_ribbonTab, title);
            var info = new RibbonGroupInfo(key, title, panel, adPanel, false);
            CreateMoreButton(info);
            Groups.Add(info);
            GroupsByKey[key] = info;
        }

        foreach (var custom in _settings.RibbonCustomGroups)
        {
            var title = custom?.Trim();
            if (title is null || title.Length == 0) continue;
            if (string.Equals(title, CreateGroupOption, StringComparison.OrdinalIgnoreCase)) continue;
            if (IsGroupNameTaken(title)) continue;

            var adPanel = AdWindowsRibbon.FindPanel(_ribbonTab, title)
                          ?? AdWindowsRibbon.EnsurePanel(_ribbonTab, title);
            if (adPanel is null)
            {
                RibbonSettingsLog.Write($"RibbonSettings: не удалось создать пользовательскую группу «{title}».");
                continue;
            }

            var info = new RibbonGroupInfo(title, title, null, adPanel, true);
            CreateMoreButton(info);
            Groups.Add(info);
            GroupsByKey[info.Key] = info;
        }
    }

    /// <summary>
    ///     Creates a custom ribbon group and makes it available to the settings window. The group is
    ///     persisted immediately; the button is moved into it by the caller.
    /// </summary>
    /// <param name="name">User-entered group title.</param>
    /// <param name="error">Localized reason when the name is invalid or the panel cannot be created.</param>
    public static bool TryCreateGroup(string? name, out string error)
    {
        var title = name?.Trim() ?? string.Empty;
        if (title.Length == 0)
        {
            error = "Введите название группы.";
            return false;
        }

        if (title.Length > 40)
        {
            error = "Название группы слишком длинное (максимум 40 символов).";
            return false;
        }

        if (title.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0)
        {
            error = "Название группы не должно содержать переносы строк и табуляцию.";
            return false;
        }

        if (string.Equals(title, CreateGroupOption, StringComparison.OrdinalIgnoreCase))
        {
            error = "Это название зарезервировано для служебного пункта списка.";
            return false;
        }

        if (IsGroupNameTaken(title))
        {
            error = $"Группа с названием «{title}» уже существует.";
            return false;
        }

        object? adPanel = null;
        try
        {
            adPanel = AdWindowsRibbon.FindPanel(_ribbonTab, title)
                      ?? AdWindowsRibbon.EnsurePanel(_ribbonTab, title);
        }
        catch (Exception exception)
        {
            RibbonSettingsLog.Write($"RibbonSettings: не удалось создать группу «{title}»: {exception}");
        }

        if (adPanel is null)
        {
            error = "Не удалось создать группу на ленте.";
            return false;
        }

        var info = new RibbonGroupInfo(title, title, null, adPanel, true);
        CreateMoreButton(info);
        _settings.RibbonCustomGroups.Add(title);
        Groups.Add(info);
        GroupsByKey[info.Key] = info;
        SyncGroupOrder();
        RibbonSettingsStore.Save(_settings);
        error = string.Empty;
        return true;
    }

    private static bool IsGroupNameTaken(string title)
        => BimContourGroups.Ordered.Any(group =>
               string.Equals(group.Ru, title, StringComparison.OrdinalIgnoreCase)
               || string.Equals(group.En, title, StringComparison.OrdinalIgnoreCase))
           || Groups.Any(group => string.Equals(group.Title, title, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Moves a group one position up or down, persists the new order and reorders the live tab.
    /// </summary>
    public static bool MoveGroup(string key, int delta)
    {
        if (delta == 0) return false;

        var index = Groups.FindIndex(group => string.Equals(group.Key, key, StringComparison.Ordinal));
        if (index < 0) return false;

        var target = index + delta;
        if (target < 0 || target >= Groups.Count) return false;

        var group = Groups[index];
        Groups.RemoveAt(index);
        Groups.Insert(target, group);
        ReorderRibbonPanels();
        SyncGroupOrder();
        RibbonSettingsStore.Save(_settings);
        return true;
    }

    private static void ApplyGroupOrder()
    {
        if (Groups.Count == 0) return;

        var ordered = new List<RibbonGroupInfo>(Groups.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in _settings.RibbonGroupOrder)
        {
            if (string.IsNullOrEmpty(key) || !seen.Add(key)) continue;
            if (GroupsByKey.TryGetValue(key, out var group)) ordered.Add(group);
        }

        foreach (var group in Groups)
            if (seen.Add(group.Key)) ordered.Add(group);

        if (ordered.Count == Groups.Count)
        {
            Groups.Clear();
            Groups.AddRange(ordered);
        }

        ReorderRibbonPanels();

        var currentOrder = Groups.Select(group => group.Key).ToList();
        if (!_settings.RibbonGroupOrder.SequenceEqual(currentOrder))
        {
            _settings.RibbonGroupOrder = currentOrder;
            RibbonSettingsStore.Save(_settings);
        }
    }

    private static void ReorderRibbonPanels()
    {
        if (_ribbonTab is null) return;

        var panels = AdWindowsRibbon.GetProperty(_ribbonTab, "Panels") as IList;
        if (panels is null) return;

        var desired = new List<object>();
        foreach (var group in Groups)
        {
            if (group.AdPanel is not null && panels.Contains(group.AdPanel)) desired.Add(group.AdPanel);
        }

        // Keep panels that do not belong to a known group after the managed groups rather than
        // dropping them from the tab order.
        foreach (var panel in panels)
        {
            if (panel is not null && !desired.Contains(panel)) desired.Add(panel);
        }

        for (var target = 0; target < desired.Count; target++)
            AdWindowsRibbon.MovePanel(_ribbonTab, desired[target], target);
    }

    private static void SyncGroupOrder()
        => _settings.RibbonGroupOrder = Groups.Select(group => group.Key).ToList();

    private static void CreateMoreButton(RibbonGroupInfo group)
    {
        if (group.AdPanel is null) return;

        try
        {
            var source = AdWindowsRibbon.GetSource(group.AdPanel);
            if (group.IsCustom)
            {
                var existing = FindCustomMore(source);
                if (existing is not null)
                {
                    group.MoreAdItem = existing;
                    ConfigureMoreAdItem(existing);
                    return;
                }

                CreateAdWindowsMore(group);
                return;
            }

            var existingPublic = group.Panel?.GetItems()
                .OfType<PulldownButton>()
                .FirstOrDefault(item => string.Equals(item.Name, MoreName, StringComparison.Ordinal));
            if (existingPublic is not null)
            {
                group.MoreItem = existingPublic;
                group.MoreAdItem = AdWindowsRibbon.GetLiveItem(existingPublic, source);
                if (_moreIcon16 is not null) existingPublic.Image = _moreIcon16;
                if (_moreIcon32 is not null) existingPublic.LargeImage = _moreIcon32;
                ConfigureMoreAdItem(group.MoreAdItem);
                return;
            }

            // The public ribbon API works during startup and for a new module loaded on Idling.
            // A hot build is started from a click, so there the existing list is reused and AdWindows
            // is the fallback.
            if (group.Panel is not null && !HotReloadRuntime.IsStartingHotModule)
            {
                try
                {
                    var data = new PulldownButtonData(MoreName, MoreText.Resolve(_isRussian));
                    if (group.Panel.AddItem(data) is PulldownButton more)
                    {
                        if (_moreIcon16 is not null) more.Image = _moreIcon16;
                        if (_moreIcon32 is not null) more.LargeImage = _moreIcon32;
                        more.Visible = false;
                        group.MoreItem = more;
                        group.MoreAdItem = AdWindowsRibbon.GetLiveItem(more, source);
                        ConfigureMoreAdItem(group.MoreAdItem);
                        return;
                    }
                }
                catch (Exception exception)
                {
                    RibbonSettingsLog.Write($"RibbonSettings: публичное создание списка группы «{group.Title}» не удалось: {exception}");
                }
            }

            CreateAdWindowsMore(group);
        }
        catch (Exception exception)
        {
            RibbonSettingsLog.Write($"RibbonSettings: не удалось создать список «{MoreText.Resolve(_isRussian)}» группы «{group.Title}»: {exception}");
        }
    }

    private static object? FindCustomMore(object? source)
    {
        var items = AdWindowsRibbon.GetItems(source);
        if (items is null) return null;

        foreach (var item in items)
        {
            if (item is not null && string.Equals(AdWindowsRibbon.GetTag(item) as string, MoreName, StringComparison.Ordinal))
                return item;
        }

        return null;
    }

    private static void CreateAdWindowsMore(RibbonGroupInfo group)
    {
        if (group.AdPanel is null) return;

        var more = AdWindowsRibbon.Create("RibbonSplitButton");
        if (more is null) return;

        AdWindowsRibbon.SetProperty(more, "Id", "BimContour.More." + group.Key);
        AdWindowsRibbon.SetProperty(more, "Tag", MoreName);
        AdWindowsRibbon.SetProperty(more, "Text", MoreText.Resolve(_isRussian));
        AdWindowsRibbon.SetProperty(more, "IsSplit", false);
        AdWindowsRibbon.SetEnum(more, "ListStyle", "List");
        AdWindowsRibbon.SetEnum(more, "ListImageSize", "Standard");
        AdWindowsRibbon.SetProperty(more, "IsVisible", false);
        ConfigureMoreAdItem(more);

        var sourceItems = AdWindowsRibbon.GetItems(AdWindowsRibbon.GetSource(group.AdPanel));
        if (sourceItems is null) return;
        sourceItems.Add(more);
        group.MoreAdItem = more;
    }

    private static void ConfigureMoreAdItem(object? adItem)
    {
        if (adItem is null) return;

        if (_moreIcon16 is not null) AdWindowsRibbon.SetProperty(adItem, "Image", _moreIcon16);
        if (_moreIcon32 is not null) AdWindowsRibbon.SetProperty(adItem, "LargeImage", _moreIcon32);
        AdWindowsRibbon.SetProperty(adItem, "Text", MoreText.Resolve(_isRussian));
        AdWindowsRibbon.SetProperty(adItem, "ShowText", true);
        AdWindowsRibbon.SetProperty(adItem, "ShowImage", true);
        AdWindowsRibbon.SetEnum(adItem, "Size", "Large");
        AdWindowsRibbon.SetProperty(adItem, "Orientation", System.Windows.Controls.Orientation.Vertical);
        AdWindowsRibbon.SetProperty(adItem, "IsSplit", false);
        AdWindowsRibbon.SetEnum(adItem, "ListStyle", "List");
        AdWindowsRibbon.SetEnum(adItem, "ListImageSize", "Standard");
        AdWindowsRibbon.SetProperty(adItem, "IsVisible", false);
    }

    private static void ScanButtons()
    {
        if (_application is null) return;

        foreach (var group in Groups)
        {
            var panel = group.Panel;
            if (panel is null) continue;

            IList<RibbonItem> items;
            try
            {
                items = panel.GetItems();
            }
            catch (Exception exception)
            {
                RibbonSettingsLog.Write($"RibbonSettings: не удалось прочитать кнопки панели «{group.Title}»: {exception}");
                continue;
            }

            var source = AdWindowsRibbon.GetSource(group.AdPanel);
            foreach (var item in items)
            {
                if (item is not PushButton push) continue;

                var name = item.Name;
                if (string.Equals(name, LegacySettingsCommandName, StringComparison.Ordinal)) continue;

                if (string.Equals(name, SettingsCommandName, StringComparison.Ordinal))
                {
                    _hasSettingsButton = true;
                    _settingsButtonAdItem ??= AdWindowsRibbon.GetLiveItem(item, source);
                    continue;
                }

                if (ButtonsByCommand.ContainsKey(name)) continue;

                ImageSource? icon = null;
                try
                {
                    icon = push.LargeImage ?? push.Image;
                }
                catch
                {
                    // An icon is decorative in the settings table; a missing image must not hide the button.
                    RibbonSettingsLog.Write($"RibbonSettings: не удалось получить иконку кнопки «{name}».");
                }

                var button = new RibbonButtonInfo(
                    name,
                    Describe(item),
                    group.Key,
                    icon ?? _fallbackIcon,
                    item,
                    AdWindowsRibbon.GetLiveItem(item, source),
                    _nextOrder++);
                Buttons.Add(button);
                ButtonsByCommand[name] = button;
            }
        }
    }

    private static void ApplyLayoutAndSave()
    {
        ExecuteOnRevit(() =>
        {
            ApplyLayout();
            SaveSettings();
        });
    }

    private static void ApplyLayout()
    {
        // Destination panels may be hidden after startup because they were empty. Make every
        // predefined panel available while moving live buttons, then hide the ones that remain empty.
        foreach (var group in Groups)
        {
            if (group.Panel is null) continue;
            try
            {
                group.Panel.Visible = true;
            }
            catch (Exception exception)
            {
                RibbonSettingsLog.Write($"RibbonSettings: не удалось показать группу «{group.Title}» перед раскладкой: {exception}");
            }
        }

        foreach (var button in Buttons)
        {
            try
            {
                button.Item.Visible = !Hidden.Contains(button.CommandName);
            }
            catch (Exception exception)
            {
                RibbonSettingsLog.Write($"RibbonSettings: не удалось изменить видимость кнопки «{button.Text}»: {exception}");
            }
        }

        foreach (var group in Groups)
        {
            try
            {
                CleanGroup(group);
                LayoutGroup(group);
            }
            catch (Exception exception)
            {
                RibbonSettingsLog.Write($"RibbonSettings: не удалось применить раскладку группы «{group.Title}»: {exception}");
                try
                {
                    ApplyFallbackLayout(group);
                }
                catch (Exception fallbackException)
                {
                    RibbonSettingsLog.Write($"RibbonSettings: не удалось восстановить группу «{group.Title}»: {fallbackException}");
                }
            }
        }

        SyncGroupVisibility();
    }

    /// <summary>
    ///     A predefined group is visible only while it owns at least one button that is not hidden by
    ///     the user. Empty groups stay available in the catalog so a button can be moved into them.
    /// </summary>
    private static void SyncGroupVisibility()
    {
        foreach (var group in Groups)
        {
            if (group.Panel is null) continue;
            try
            {
                var hasVisibleButtons = Buttons.Any(button =>
                    !Hidden.Contains(button.CommandName)
                    && string.Equals(EffectiveGroupKey(button), group.Key, StringComparison.Ordinal));
                group.Panel.Visible = hasVisibleButtons;
            }
            catch (Exception exception)
            {
                RibbonSettingsLog.Write($"RibbonSettings: не удалось обновить видимость группы «{group.Title}»: {exception}");
            }
        }
    }

    private static void CleanGroup(RibbonGroupInfo group)
    {
        var source = AdWindowsRibbon.GetSource(group.AdPanel);
        var items = AdWindowsRibbon.GetItems(source);
        if (items is null) return;

        for (var index = items.Count - 1; index >= 0; index--)
        {
            var item = items[index];
            if (IsPluginItem(item) || IsRowPanel(item))
            {
                items.RemoveAt(index);
                continue;
            }

            if (item is not null && AdWindowsRibbon.HasItems(item)) RemovePluginItems(item);
        }
    }

    private static void RemovePluginItems(object container)
    {
        var items = AdWindowsRibbon.GetItems(container);
        if (items is null) return;

        for (var index = items.Count - 1; index >= 0; index--)
        {
            var item = items[index];
            if (IsPluginItem(item) || IsRowPanel(item))
            {
                items.RemoveAt(index);
                continue;
            }

            if (item is not null && AdWindowsRibbon.HasItems(item)) RemovePluginItems(item);
        }
    }

    private static void LayoutGroup(RibbonGroupInfo group)
    {
        var source = AdWindowsRibbon.GetSource(group.AdPanel);
        var items = AdWindowsRibbon.GetItems(source);
        if (items is null) return;

        var visible = new List<RibbonButtonInfo>();
        foreach (var button in Buttons)
        {
            if (button.AdItem is null) continue;
            if (Hidden.Contains(button.CommandName)) continue;
            if (!string.Equals(EffectiveGroupKey(button), group.Key, StringComparison.Ordinal)) continue;

            visible.Add(button);
        }

        if (IsSettingsGroup(group) && _settingsButtonAdItem is not null && !items.Contains(_settingsButtonAdItem))
            items.Add(_settingsButtonAdItem);

        var layoutItems = new List<object>();
        var smallButtons = new List<RibbonButtonInfo>();
        var listButtons = new List<RibbonButtonInfo>();

        foreach (var button in visible)
        {
            var format = EffectiveFormatKey(button);
            if (string.Equals(format, SmallFormat, StringComparison.Ordinal))
            {
                smallButtons.Add(button);
                continue;
            }

            if (string.Equals(format, ListFormat, StringComparison.Ordinal))
            {
                listButtons.Add(button);
                continue;
            }

            ConfigureButton(button, LargeFormat);
            layoutItems.Add(button.AdItem!);
        }

        AddSmallButtons(smallButtons, layoutItems);

        if (!ConfigureMore(group, listButtons))
        {
            foreach (var button in listButtons)
            {
                ConfigureButton(button, LargeFormat);
                layoutItems.Add(button.AdItem!);
            }
        }

        InsertLayout(group, layoutItems);
        MoveMoreToEnd(group);
        SetPanelVisible(group, visible.Count > 0 || IsSettingsGroup(group));
    }

    private static void AddSmallButtons(List<RibbonButtonInfo> smallButtons, List<object> layoutItems)
    {
        for (var start = 0; start < smallButtons.Count; start += 3)
        {
            var row = AdWindowsRibbon.Create("RibbonRowPanel");
            if (row is null)
            {
                for (var index = start; index < smallButtons.Count && index < start + 3; index++)
                {
                    var button = smallButtons[index];
                    ConfigureButton(button, LargeFormat);
                    layoutItems.Add(button.AdItem!);
                }

                continue;
            }

            AdWindowsRibbon.SetProperty(row, "Tag", RowPanelMarker);
            var rowItems = AdWindowsRibbon.GetItems(row);
            if (rowItems is null)
            {
                for (var index = start; index < smallButtons.Count && index < start + 3; index++)
                {
                    var button = smallButtons[index];
                    ConfigureButton(button, LargeFormat);
                    layoutItems.Add(button.AdItem!);
                }

                continue;
            }

            for (var index = start; index < smallButtons.Count && index < start + 3; index++)
            {
                var button = smallButtons[index];
                ConfigureButton(button, SmallFormat);
                rowItems.Add(button.AdItem!);
            }

            layoutItems.Add(row);
        }
    }

    private static bool ConfigureMore(RibbonGroupInfo group, List<RibbonButtonInfo> listButtons)
    {
        if (group.MoreAdItem is null)
        {
            if (group.MoreItem is not null)
            {
                try
                {
                    group.MoreItem.Visible = false;
                }
                catch (Exception exception)
                {
                    RibbonSettingsLog.Write($"RibbonSettings: не удалось скрыть список «{MoreText.Resolve(_isRussian)}»: {exception}");
                }
            }

            return listButtons.Count == 0;
        }

        var moreItems = AdWindowsRibbon.GetItems(group.MoreAdItem);
        if (listButtons.Count == 0 || moreItems is null)
        {
            SetMoreVisible(group, false);
            return listButtons.Count == 0;
        }

        var sourceItems = AdWindowsRibbon.GetItems(AdWindowsRibbon.GetSource(group.AdPanel));
        if (sourceItems is not null && !sourceItems.Contains(group.MoreAdItem)) sourceItems.Add(group.MoreAdItem);

        foreach (var button in listButtons)
        {
            if (button.AdItem is null) continue;
            ConfigureButton(button, ListFormat);
            moreItems.Add(button.AdItem);
        }

        SetMoreVisible(group, true);
        return true;
    }

    private static void MoveMoreToEnd(RibbonGroupInfo group)
    {
        if (group.MoreAdItem is null) return;

        var sourceItems = AdWindowsRibbon.GetItems(AdWindowsRibbon.GetSource(group.AdPanel));
        if (sourceItems is null) return;

        var currentIndex = sourceItems.IndexOf(group.MoreAdItem);
        if (currentIndex < 0) return;

        sourceItems.RemoveAt(currentIndex);
        sourceItems.Add(group.MoreAdItem);
    }

    private static void SetMoreVisible(RibbonGroupInfo group, bool visible)
    {
        try
        {
            if (group.MoreItem is not null) group.MoreItem.Visible = visible;
        }
        catch (Exception exception)
        {
            RibbonSettingsLog.Write($"RibbonSettings: не удалось изменить видимость списка «{MoreText.Resolve(_isRussian)}»: {exception}");
        }

        AdWindowsRibbon.SetProperty(group.MoreAdItem, "IsVisible", visible);
    }

    private static void InsertLayout(RibbonGroupInfo group, IReadOnlyList<object> layoutItems)
    {
        var sourceItems = AdWindowsRibbon.GetItems(AdWindowsRibbon.GetSource(group.AdPanel));
        if (sourceItems is null) return;

        var index = 0;
        if (IsSettingsGroup(group) && _settingsButtonAdItem is not null)
        {
            var settingsIndex = sourceItems.IndexOf(_settingsButtonAdItem);
            if (settingsIndex >= 0) index = settingsIndex;
        }

        foreach (var item in layoutItems)
        {
            if (index >= 0 && index <= sourceItems.Count) sourceItems.Insert(index, item);
            else sourceItems.Add(item);
            index++;
        }
    }

    private static void SetPanelVisible(RibbonGroupInfo group, bool visible)
    {
        // Hide the WPF panel itself and leave the public RibbonPanel.Visible flag alone: a hidden
        // public panel can drop out of UIControlledApplication.GetRibbonPanels, which would stop a
        // hot-loaded module from finding its group panel.
        if (group.AdPanel is not null)
        {
            AdWindowsRibbon.SetProperty(group.AdPanel, "IsVisible", visible);
            return;
        }

        if (group.Panel is null) return;

        try
        {
            group.Panel.Visible = visible;
        }
        catch (Exception exception)
        {
            RibbonSettingsLog.Write($"RibbonSettings: не удалось изменить видимость панели «{group.Title}»: {exception}");
        }
    }

    private static void ApplyFallbackLayout(RibbonGroupInfo group)
    {
        CleanGroup(group);
        var layoutItems = new List<object>();
        var visibleCount = 0;

        foreach (var button in Buttons)
        {
            if (button.AdItem is null) continue;
            if (Hidden.Contains(button.CommandName)) continue;
            if (!string.Equals(EffectiveGroupKey(button), group.Key, StringComparison.Ordinal)) continue;

            ConfigureButton(button, LargeFormat);
            layoutItems.Add(button.AdItem);
            visibleCount++;
        }

        ConfigureMore(group, new List<RibbonButtonInfo>());
        InsertLayout(group, layoutItems);
        MoveMoreToEnd(group);
        SetPanelVisible(group, visibleCount > 0 || IsSettingsGroup(group));
    }

    private static void ConfigureButton(RibbonButtonInfo button, string format)
    {
        var item = button.AdItem;
        if (item is null) return;

        AdWindowsRibbon.SetProperty(item, "IsVisible", true);
        AdWindowsRibbon.SetProperty(item, "ShowText", true);
        AdWindowsRibbon.SetProperty(item, "ShowImage", true);

        if (string.Equals(format, LargeFormat, StringComparison.Ordinal))
        {
            AdWindowsRibbon.SetEnum(item, "Size", "Large");
            AdWindowsRibbon.SetProperty(item, "Orientation", System.Windows.Controls.Orientation.Vertical);
        }
        else
        {
            AdWindowsRibbon.SetEnum(item, "Size", "Standard");
            AdWindowsRibbon.SetProperty(item, "Orientation", System.Windows.Controls.Orientation.Horizontal);
        }
    }

    private static bool IsPluginItem(object? item)
    {
        if (item is null) return false;

        foreach (var button in Buttons)
        {
            if (button.AdItem is not null && ReferenceEquals(button.AdItem, item)) return true;
        }

        return false;
    }

    private static bool IsRowPanel(object? item)
    {
        if (item is null) return false;

        // The marker is a string, so row panels created by a previous hot build are still
        // recognized. The type check also catches row panels of the old host-side layout, whose
        // marker object came from an assembly that is no longer loaded as the current layout.
        if (string.Equals(item.GetType().FullName, "Autodesk.Windows.RibbonRowPanel", StringComparison.Ordinal))
            return true;

        return string.Equals(AdWindowsRibbon.GetTag(item) as string, RowPanelMarker, StringComparison.Ordinal);
    }

    private static bool IsSettingsGroup(RibbonGroupInfo group)
        => string.Equals(group.Key, BimContourGroups.Main.Ru, StringComparison.Ordinal) && _hasSettingsButton;

    private static bool HasCustomLayout()
    {
        if (_settings.RibbonCustomGroups.Count > 0) return true;

        foreach (var button in Buttons)
        {
            if (Hidden.Contains(button.CommandName)) return true;
            if (!string.Equals(EffectiveGroupKey(button), button.DefaultGroupKey, StringComparison.Ordinal)) return true;
            if (!string.Equals(EffectiveFormatKey(button), LargeFormat, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    private static string EffectiveGroupKey(RibbonButtonInfo button)
    {
        if (_settings.RibbonButtonGroups.TryGetValue(button.CommandName, out var key)
            && GroupsByKey.ContainsKey(key))
            return key;

        return button.DefaultGroupKey;
    }

    private static string EffectiveFormatKey(RibbonButtonInfo button)
    {
        if (_settings.RibbonButtonFormats.TryGetValue(button.CommandName, out var format)
            && IsKnownFormat(format)
            && (!string.Equals(format, ListFormat, StringComparison.Ordinal) || CanUseList))
            return format;

        return LargeFormat;
    }

    private static bool CanUseList
        => Groups.Count > 0
           && Groups.All(group => group.MoreAdItem is not null);

    private static bool IsKnownFormat(string? format)
        => string.Equals(format, LargeFormat, StringComparison.Ordinal)
           || string.Equals(format, SmallFormat, StringComparison.Ordinal)
           || string.Equals(format, ListFormat, StringComparison.Ordinal);

    private static string? FormatKeyFromTitle(string title)
    {
        if (string.Equals(LargeFormatText.Resolve(_isRussian), title, StringComparison.Ordinal)) return LargeFormat;
        if (string.Equals(SmallFormatText.Resolve(_isRussian), title, StringComparison.Ordinal)) return SmallFormat;
        if (string.Equals(ListFormatText.Resolve(_isRussian), title, StringComparison.Ordinal)) return ListFormat;
        return null;
    }

    private static string FormatTitle(string format)
    {
        if (string.Equals(format, SmallFormat, StringComparison.Ordinal)) return SmallFormatText.Resolve(_isRussian);
        if (string.Equals(format, ListFormat, StringComparison.Ordinal)) return ListFormatText.Resolve(_isRussian);
        return LargeFormatText.Resolve(_isRussian);
    }

    private static void SaveSettings()
    {
        _settings.HiddenRibbonButtons = Hidden
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
        RibbonSettingsStore.Save(_settings);
    }

    private static string Describe(RibbonItem item)
    {
        var text = item.ItemText;
        if (string.IsNullOrWhiteSpace(text)) return item.Name;
        return text.Replace("\r", " ").Replace("\n", " ").Trim();
    }

    private static ImageSource? LoadIcon(string fileName)
    {
        try
        {
            var assemblyName = typeof(RibbonLayout).Assembly.GetName().Name ?? "BimContour.Revit.RibbonSettings";
            var uri = new Uri($"/{assemblyName};component/Resources/Icons/{fileName}", UriKind.Relative);
            var resource = System.Windows.Application.GetResourceStream(uri);
            if (resource is null) return null;

            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = resource.Stream;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static void ExecuteOnRevit(Action action, Action? completed = null)
    {
        var executor = _executor;
        if (executor is null)
        {
            RibbonSettingsLog.Write("RibbonSettings: диспетчер ленты не инициализирован.");
            completed?.Invoke();
            return;
        }

        executor.Post(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                RibbonSettingsLog.Write($"RibbonSettings: не удалось применить настройки ленты: {exception}");
            }
            finally
            {
                completed?.Invoke();
            }
        });
    }
}

internal sealed class RibbonGroupInfo
{
    internal RibbonGroupInfo(string key, string title, RibbonPanel? panel, object? adPanel, bool isCustom)
    {
        Key = key;
        Title = title;
        Panel = panel;
        AdPanel = adPanel;
        IsCustom = isCustom;
    }

    internal string Key { get; }

    internal string Title { get; }

    internal RibbonPanel? Panel { get; }

    internal object? AdPanel { get; }

    internal bool IsCustom { get; }

    internal PulldownButton? MoreItem { get; set; }

    internal object? MoreAdItem { get; set; }
}

internal sealed class RibbonButtonInfo
{
    internal RibbonButtonInfo(
        string commandName,
        string text,
        string defaultGroupKey,
        ImageSource? icon,
        RibbonItem item,
        object? adItem,
        int order)
    {
        CommandName = commandName;
        Text = text;
        DefaultGroupKey = defaultGroupKey;
        Icon = icon;
        Item = item;
        AdItem = adItem;
        Order = order;
    }

    internal string CommandName { get; }

    internal string Text { get; }

    internal string DefaultGroupKey { get; }

    internal ImageSource? Icon { get; }

    internal RibbonItem Item { get; }

    internal object? AdItem { get; }

    internal int Order { get; }
}
