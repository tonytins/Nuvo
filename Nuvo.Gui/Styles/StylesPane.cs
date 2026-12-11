using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Nuvo.Core.Styles;

namespace Nuvo.Gui.Styles;

/// <summary>
/// The Styles group, after Dreamweaver's CSS Styles panel: the rules that style the chosen element, as the design view
/// applies them, most important first, each with where it's from. It only shows; rules are changed in their files.
/// Stylesheets that weren't read, such as ones on the web, are named, since the design view draws without them.
/// </summary>
public sealed class StylesPane : Border
{
    private readonly StackPanel content = new() { Margin = new Thickness(10, 4, 10, 10), Spacing = 8 };

    public StylesPane()
    {
        Child = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Show(PageStyles.Empty, null);
    }

    /// <summary>What's shown, as text, top to bottom, for tests.</summary>
    internal IReadOnlyList<string> Lines => [.. content.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text ?? "")];

    /// <summary>Shows the rules for the element at <paramref name="element"/> in <paramref name="styles"/>, or a hint for none.</summary>
    public void Show(PageStyles styles, int? element)
    {
        ArgumentNullException.ThrowIfNull(styles);
        content.Children.Clear();
        foreach (var unread in styles.Sources.Where(source => source.Rules is null))
            content.Children.Add(Note(Words.Get(TextKeys.StylesUnread, unread.Name ?? ""), problem: true));
        if (element is not { } chosen)
        {
            content.Children.Add(Note(Words.Get(TextKeys.StylesHint), problem: false));
            return;
        }

        var applied = styles.For(chosen);
        if (applied.Count == 0)
        {
            content.Children.Add(Note(Words.Get(TextKeys.StylesNone), problem: false));
            return;
        }

        foreach (var rule in applied)
            content.Children.Add(Rule(rule));
    }

    // A rule: its selector, where it's from, and a line for each declaration.
    private static StackPanel Rule(AppliedRule rule)
    {
        var panel = new StackPanel { Spacing = 1 };
        var heading = new DockPanel();
        var from = rule.Source switch
        {
            null => Words.Get(TextKeys.StylesAttribute),
            { Name: null } => Words.Get(TextKeys.StylesInPage),
            { Name: var name } => Path.GetFileName(name.Split('?', '#')[0]) is { Length: > 0 } file ? file : name,
        };
        var source = new TextBlock { Text = from, Classes = { "secondary" }, FontSize = 11, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(source, Dock.Right);
        heading.Children.Add(source);
        heading.Children.Add(new TextBlock
        {
            Text = rule.Selector.Length > 0 ? rule.Selector : Words.Get(TextKeys.StylesAttributeSelector),
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(heading);
        foreach (var declaration in rule.Declarations)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Words.Get(declaration.Important ? TextKeys.StylesDeclarationImportant : TextKeys.StylesDeclaration, declaration.Property, declaration.Value),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(10, 0, 0, 0),
            });
        }

        return panel;
    }

    private static TextBlock Note(string words, bool problem) => new()
    {
        Text = words,
        Classes = { problem ? "problem" : "secondary" },
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
    };
}
