using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using FluentIcons.Avalonia;
using FluentIcons.Common;

namespace Nuvo.Gui.Tabs;

/// <summary>
/// The tabs over the page, after Dreamweaver's and FrontPage's document tabs: one for each page open, named by its
/// file, with a dot while it has unsaved changes and × to close it. A click shows a tab; a middle click closes it.
/// The bar only asks; the window shows and closes tabs through <see cref="Choose"/> and <see cref="CloseTab"/>.
/// Too many to fit scroll sideways. Nothing in it takes the keyboard, so typing goes on in the page.
/// </summary>
public sealed class TabBar : Border
{
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly ScrollViewer scroller;
    private readonly Dictionary<PageTab, Border> shown = [];

    public TabBar()
    {
        Classes.Add("tabBar");
        scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = row,
        };
        // A wheel over the bar scrolls it sideways, since it has nothing to scroll up and down.
        scroller.PointerWheelChanged += (_, e) =>
        {
            scroller.Offset = scroller.Offset.WithX(scroller.Offset.X - (e.Delta.Y * 40));
            e.Handled = true;
        };
        Child = scroller;
    }

    /// <summary>Shows a tab, as a click on it asks.</summary>
    internal Action<PageTab>? Choose { get; set; }

    /// <summary>Closes a tab, as its × or a middle click asks.</summary>
    internal Action<PageTab>? CloseTab { get; set; }

    /// <summary>The names the tabs show, in order.</summary>
    internal IReadOnlyList<string> Names => [.. row.Children.OfType<Border>().Select(item => item.Tag as string ?? "")];

    /// <summary>Whether the tab for <paramref name="tab"/> shows the unsaved-changes dot.</summary>
    internal bool ShowsUnsaved(PageTab tab) =>
        shown.TryGetValue(tab, out var item) && item.Classes.Contains("unsaved");

    /// <summary>The × that closes <paramref name="tab"/>, or <see langword="null"/> when it isn't shown.</summary>
    internal Button? CloseButtonFor(PageTab tab) =>
        shown.TryGetValue(tab, out var item) && item.Child is DockPanel { Children: [Button close, ..] } ? close : null;

    /// <summary>
    /// Shows <paramref name="tabs"/>, in order, with <paramref name="active"/> standing out, each named by
    /// <paramref name="name"/> and with <paramref name="tip"/> as its tooltip.
    /// </summary>
    internal void Show(IReadOnlyList<PageTab> tabs, PageTab active, Func<PageTab, string> name, Func<PageTab, string> tip)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(tip);
        row.Children.Clear();
        shown.Clear();
        foreach (var tab in tabs)
        {
            var item = Item(tab, name(tab), tip(tab));
            item.Classes.Set("active", tab == active);
            shown[tab] = item;
            row.Children.Add(item);
        }

        if (shown.TryGetValue(active, out var current))
            current.BringIntoView();
    }

    private Border Item(PageTab tab, string name, string tip)
    {
        var closeWords = Words.Get(TextKeys.TabClose);
        Button close = new()
        {
            Classes = { "tabClose" },
            Content = new SymbolIcon { Symbol = Symbol.Dismiss, FontSize = 11 },
            Focusable = false,
        };
        ToolTip.SetTip(close, closeWords);
        AutomationProperties.SetName(close, closeWords);
        close.Click += (_, e) =>
        {
            e.Handled = true;
            CloseTab?.Invoke(tab);
        };
        DockPanel.SetDock(close, Dock.Right);

        // The dot stands for unsaved changes, as an edited document's does on macOS; the name says so to a reader.
        Border dot = new() { Classes = { "tabDot" } };
        var unsaved = tab.HasUnsavedChanges;
        Border item = new()
        {
            Classes = { "pageTab" },
            Tag = name,
            Child = new DockPanel
            {
                Children =
                {
                    close,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { dot, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center } },
                    },
                },
            },
        };
        item.Classes.Set("unsaved", unsaved);
        dot.IsVisible = unsaved;
        ToolTip.SetTip(item, tip);
        AutomationProperties.SetName(item, unsaved ? Words.Get(TextKeys.TitlePageEdited, name) : name);
        item.PointerPressed += (_, e) =>
        {
            var point = e.GetCurrentPoint(item).Properties;
            if (point.IsLeftButtonPressed)
                Choose?.Invoke(tab);
            else if (point.IsMiddleButtonPressed)
                CloseTab?.Invoke(tab);
            else
                return;
            e.Handled = true;
        };
        return item;
    }
}
