using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BimContour.Revit.Host.Ribbon;

/// <summary>
///     Puts the BimContour logo onto the shared "BimContour" ribbon tab header.
///     Revit's public API (<c>Autodesk.Revit.UI</c>) cannot attach an image to a ribbon tab, so this
///     reaches the underlying WPF ribbon (<c>Autodesk.Windows</c> in AdWindows.dll) through reflection,
///     finds the tab's header button and replaces its text-only content with an icon + title.
///     Revit rebuilds the ribbon on theme/UI resets, so the injection self-heals from a dispatcher timer.
/// </summary>
internal static class TabIconInjector
{
    private const string TabTitle = "BimContour";
    private const string Marker = "BimContour.TabIcon";
    private const string IconUri = "/BimContour.Revit.Host;component/Resources/Icons/TabIcon16.png";

    private const string LogFileName = "BimContour.TabIcon.log";

    private static Type? _componentManagerType;
    private static Button? _injectedButton;
    private static DispatcherTimer? _timer;
    private static int _attempts;

    public static void Start()
    {
        Log("=== start ===");
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => EnsureInjected();
        _timer.Start();
        EnsureInjected();
    }

    private static void EnsureInjected()
    {
        _attempts++;

        // The header survives while the injected button stays in the visual tree; a ribbon rebuild
        // detaches it, so this cheap check avoids walking the tree on every timer tick.
        if (_injectedButton is not null && PresentationSource.FromVisual(_injectedButton) is not null)
            return;

        try
        {
            var ribbon = GetRibbon();
            if (ribbon is not DependencyObject ribbonRoot)
            {
                Log($"[{_attempts}] ribbon not found");
                return;
            }

            var tab = FindTab(ribbon);
            if (tab is null)
            {
                Log($"[{_attempts}] tab \"{TabTitle}\" not found");
                return;
            }

            var button = FindTabButton(ribbonRoot, tab);
            if (button is null)
            {
                Log($"[{_attempts}] header button not found");
                return;
            }

            ApplyIcon(button);
            _injectedButton = button;
            Log($"[{_attempts}] INJECTED");
        }
        catch (Exception exception)
        {
            Log($"[{_attempts}] EXCEPTION: {exception}");
        }
    }

    private static object? GetRibbon()
    {
        var type = ComponentManagerType;
        if (type is null)
        {
            Log("  ComponentManager type not found");
            return null;
        }

        return type.GetProperty("Ribbon", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
    }

    private static object? FindTab(object ribbon)
    {
        var tabs = ribbon.GetType().GetProperty("Tabs")?.GetValue(ribbon);
        if (tabs is null)
        {
            Log("  Tabs property is null");
            return null;
        }

        object? found = null;
        var titles = new List<string>();
        foreach (var tab in Enumerate(tabs))
        {
            if (tab is null) continue;
            var title = tab.GetType().GetProperty("Title")?.GetValue(tab) as string;
            titles.Add(title ?? "<null>");
            if (title == TabTitle) found = tab;
        }

        Log($"  tabs({titles.Count}): {string.Join(", ", titles)}");
        return found;
    }

    private static Button? FindTabButton(DependencyObject ribbon, object tab)
    {
        var byDataContext = FindTabButtonCore(ribbon, tab);
        if (byDataContext is not null)
        {
            Log("  header button: DataContext match");
            return byDataContext;
        }

        var byText = FindTabButtonByText(ribbon);
        if (byText is not null)
        {
            Log("  header button: text match");
            return byText;
        }

        Log("  header button: no match; buttons on ribbon:");
        DumpButtons(ribbon);
        return null;
    }

    private static Button? FindTabButtonCore(DependencyObject root, object tab)
    {
        if (root is Button button && ReferenceEquals(button.DataContext, tab))
            return button;

        if (root is not Visual) return null;

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var found = FindTabButtonCore(VisualTreeHelper.GetChild(root, i), tab);
            if (found is not null) return found;
        }

        return null;
    }

    private static Button? FindTabButtonByText(DependencyObject root)
    {
        if (root is Button button && GetButtonText(button) == TabTitle)
            return button;

        if (root is not Visual) return null;

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var found = FindTabButtonByText(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }

        return null;
    }

    private static void DumpButtons(DependencyObject root)
    {
        var seen = 0;
        Walk(root);
        void Walk(DependencyObject node)
        {
            if (seen >= 30) return;
            if (node is Button button)
            {
                var dataContext = button.DataContext?.GetType().Name ?? "<null>";
                Log($"    Button dc={dataContext} text=\"{GetButtonText(button) ?? "<null>"}\"");
                seen++;
            }

            if (node is not Visual) return;
            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count && seen < 30; i++)
                Walk(VisualTreeHelper.GetChild(node, i));
        }
    }

    private static string? GetButtonText(ContentControl button) => button.Content switch
    {
        string text => text,
        TextBlock block => block.Text,
        _ => null,
    };

    private static void ApplyIcon(Button button)
    {
        if (button.Content is StackPanel existing && (string?)existing.Tag == Marker) return;

        var text = button.Content switch
        {
            string s => new TextBlock { Text = s, VerticalAlignment = VerticalAlignment.Center },
            TextBlock block => block,
            _ => new TextBlock { Text = TabTitle, VerticalAlignment = VerticalAlignment.Center },
        };

        var image = new Image
        {
            Source = CreateIcon(),
            Width = 16,
            Height = 16,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Stretch = Stretch.Uniform,
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Tag = Marker,
        };
        panel.Children.Add(image);
        panel.Children.Add(text);

        button.Content = panel;
    }

    private static ImageSource CreateIcon()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri(IconUri, UriKind.Relative));
        if (resource is null)
            throw new InvalidOperationException($"resource not found: {IconUri}");

        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = resource.Stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static IEnumerable<object?> Enumerate(object collection)
    {
        var getEnumerator = collection.GetType().GetMethod("GetEnumerator");
        if (getEnumerator is null) yield break;

        var enumerator = getEnumerator.Invoke(collection, null);
        if (enumerator is null) yield break;

        var moveNext = enumerator.GetType().GetMethod("MoveNext");
        var current = enumerator.GetType().GetProperty("Current");
        if (moveNext is null || current is null) yield break;

        while ((bool)moveNext.Invoke(enumerator, null)!)
            yield return current.GetValue(enumerator);
    }

    private static Type? ComponentManagerType =>
        _componentManagerType ??= Type.GetType("Autodesk.Windows.ComponentManager, AdWindows")
            ?? AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Autodesk.Windows.ComponentManager"))
                .FirstOrDefault(type => type is not null);

    private static void Log(string message)
    {
        HostLog.AppendLine(LogFileName, message);
    }
}
