using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nuvo.Gui;

/// <summary>What to do with changes that haven't been saved.</summary>
public enum UnsavedChoice
{
    /// <summary>Keep the page open, as if nothing was asked.</summary>
    Cancel,

    /// <summary>Save, then go on.</summary>
    Save,

    /// <summary>Let the changes go.</summary>
    DontSave,
}

/// <summary>
/// Asks whether to save a page's changes before it's closed, or, as the window closes, every page's that has some.
/// From Depot.
/// </summary>
public sealed class UnsavedDialog : Window
{
    public UnsavedDialog() : this(Words.Get(TextKeys.PageUntitled)) { }

    /// <summary>Asks about one page's changes.</summary>
    public UnsavedDialog(string name) : this(Words.Get(TextKeys.UnsavedQuestion, name), [], Words.Get(TextKeys.UnsavedSave)) { }

    /// <summary>Asks about several pages' changes at once, listing them; Save All saves each.</summary>
    public UnsavedDialog(IReadOnlyList<string> names)
        : this(Words.Get(TextKeys.UnsavedQuestionMany, names.Count), names, Words.Get(TextKeys.UnsavedSaveAll)) { }

    private UnsavedDialog(string question, IReadOnlyList<string> names, string saveWords)
    {
        Title = Words.Get(TextKeys.UnsavedTitle);
        Width = 420;
        Classes.Add("dialog");
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Button save = new() { Classes = { "accent" }, Content = saveWords, IsDefault = true };
        Button dontSave = new() { Content = Words.Get(TextKeys.UnsavedDontSave) };
        Button cancel = new() { Content = Words.Get(TextKeys.UnsavedCancel), IsCancel = true };
        save.Click += (_, _) => Close(UnsavedChoice.Save);
        dontSave.Click += (_, _) => Close(UnsavedChoice.DontSave);
        cancel.Click += (_, _) => Close(UnsavedChoice.Cancel);

        StackPanel content = new() { Margin = new(24), Spacing = 12 };
        content.Children.Add(new TextBlock { Text = question, FontSize = Tokens.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (names.Count > 0)
        {
            // A long list scrolls rather than pushing the buttons off the screen.
            content.Children.Add(new ScrollViewer
            {
                MaxHeight = 160,
                Content = new TextBlock { Text = string.Join("\n", names), TextWrapping = TextWrapping.Wrap },
            });
        }

        content.Children.Add(new TextBlock { Text = Words.Get(TextKeys.UnsavedNote), Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new(0, 12, 0, 0),
            Children = { dontSave, cancel, save },
        });
        Content = content;
    }
}
