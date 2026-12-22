using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace BimContour.Revit.Ui.Controls;

/// <summary>
///     The page workspace of the second plugin-window variant: a vertical list of plugin pages on
///     the left and the selected page's content on the right. The plugin supplies page view models
///     through <see cref="Pages" />; the selected page's view comes from the plugin's implicit
///     <see cref="DataTemplate" /> for that view-model type (or from
///     <see cref="PageContentTemplate" />). The first page is selected automatically, so a window
///     that only assigns <see cref="Pages" /> still opens with content.
/// </summary>
/// <remarks>
///     A page's view is built once and cached: switching pages hides the previous view instead of
///     recreating it, so a loaded table, filters and column widths survive a round trip through the
///     page list. A plain <see cref="ContentControl" /> per page is used instead of loading the data
///     template by hand, which keeps the implicit template lookup and the WPF name scope intact.
/// </remarks>
public partial class PagesHost : UserControl
{
    private readonly Dictionary<object, ContentControl> _views = new();

    /// <summary>The page view models shown in the left list.</summary>
    public static readonly DependencyProperty PagesProperty = DependencyProperty.Register(
        nameof(Pages), typeof(IEnumerable), typeof(PagesHost),
        new PropertyMetadata(null, OnPagesChanged));

    /// <summary>
    ///     The selected page view model. Two-way: the left list writes the user's choice back to
    ///     the plugin's main view model.
    /// </summary>
    public static readonly DependencyProperty SelectedPageProperty = DependencyProperty.Register(
        nameof(SelectedPage), typeof(object), typeof(PagesHost),
        new FrameworkPropertyMetadata(
            null,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnSelectedPageChanged));

    /// <summary>
    ///     Optional template for the selected page's content. When null, the implicit
    ///     <see cref="DataTemplate" /> of the page view-model type is used.
    /// </summary>
    public static readonly DependencyProperty PageContentTemplateProperty = DependencyProperty.Register(
        nameof(PageContentTemplate), typeof(DataTemplate), typeof(PagesHost), new PropertyMetadata(null));

    /// <summary>
    ///     The caption above the page list. Defaults to the Russian «Страницы»; a plugin running on
    ///     a non-Russian Revit passes its localized caption.
    /// </summary>
    public static readonly DependencyProperty PagesHeaderProperty = DependencyProperty.Register(
        nameof(PagesHeader), typeof(string), typeof(PagesHost), new PropertyMetadata("Страницы"));

    public PagesHost()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateContent();
    }

    /// <summary>The page view models shown in the left list.</summary>
    public IEnumerable? Pages
    {
        get => (IEnumerable?)GetValue(PagesProperty);
        set => SetValue(PagesProperty, value);
    }

    /// <summary>The selected page view model.</summary>
    public object? SelectedPage
    {
        get => GetValue(SelectedPageProperty);
        set => SetValue(SelectedPageProperty, value);
    }

    /// <summary>Optional template for the selected page's content.</summary>
    public DataTemplate? PageContentTemplate
    {
        get => (DataTemplate?)GetValue(PageContentTemplateProperty);
        set => SetValue(PageContentTemplateProperty, value);
    }

    /// <summary>The caption above the page list.</summary>
    public string? PagesHeader
    {
        get => (string?)GetValue(PagesHeaderProperty);
        set => SetValue(PagesHeaderProperty, value);
    }

    private static void OnPagesChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        var host = (PagesHost)dependencyObject;
        if (host.SelectedPage is null && host.Pages is not null)
            host.SelectedPage = host.Pages.Cast<object>().FirstOrDefault();
    }

    private static void OnSelectedPageChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
        => ((PagesHost)dependencyObject).UpdateContent();

    private void UpdateContent()
    {
        foreach (var child in ContentHost.Children.OfType<FrameworkElement>())
            child.Visibility = System.Windows.Visibility.Collapsed;

        var page = SelectedPage;
        if (page is null) return;

        if (!_views.TryGetValue(page, out var view))
        {
            view = new ContentControl
            {
                Content = page,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch
            };

            if (PageContentTemplate is not null) view.ContentTemplate = PageContentTemplate;

            _views[page] = view;
            ContentHost.Children.Add(view);
        }

        view.Visibility = System.Windows.Visibility.Visible;
    }
}
