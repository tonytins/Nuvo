using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Nuvo.Core.Editing;

namespace Nuvo.Gui.Insert;

/// <summary>
/// The Snippets group, after Dreamweaver's: ready-made blocks, each put in after the block the caret is in by a
/// double-click, Enter, or the Insert button. The pane only asks; the window makes each insertion through
/// <see cref="Insert"/>.
/// </summary>
public sealed class SnippetsPane : DockPanel
{
    public SnippetsPane()
    {
        InsertButton = new Button
        {
            Content = Words.Get(TextKeys.SnippetsInsert),
            Margin = new Thickness(10, 4, 10, 10),
            HorizontalAlignment = HorizontalAlignment.Left,
            IsEnabled = false,
        };
        InsertButton.Click += (_, _) => InsertChosen();
        SetDock(InsertButton, Dock.Bottom);
        Children.Add(InsertButton);

        List = new ListBox
        {
            Classes = { "compact" },
            Background = Avalonia.Media.Brushes.Transparent,
            ItemsSource = Pieces.Snippets,
            ItemTemplate = new FuncDataTemplate<Snippet>((snippet, _) =>
            {
                TextBlock name = new() { Text = snippet is null ? "" : Words.Get(snippet.Key) };
                if (snippet is not null)
                    ToolTip.SetTip(name, Words.Get(snippet.Key + " tip"));
                return name;
            }),
        };
        List.SelectionChanged += (_, _) => InsertButton.IsEnabled = List.SelectedItem is Snippet;
        List.DoubleTapped += (_, _) => InsertChosen();
        List.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            InsertChosen();
        };
        Children.Add(List);
    }

    /// <summary>Puts a snippet in the page.</summary>
    public Action<Snippet>? Insert { get; set; }

    internal ListBox List { get; }

    internal Button InsertButton { get; }

    private void InsertChosen()
    {
        if (List.SelectedItem is Snippet snippet)
            Insert?.Invoke(snippet);
    }
}
