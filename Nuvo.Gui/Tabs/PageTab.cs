using AvaloniaEdit.Document;
using Nuvo.Core.Pages;

namespace Nuvo.Gui.Tabs;

/// <summary>
/// One page open in the window: its file and the text being edited, with that text's own undo history, and where its
/// caret is. The window shows one tab at a time in its one editor and design view, swapping the tab's text in.
/// </summary>
/// <remarks>Make and use it on Avalonia's thread: its text belongs to the thread that made it.</remarks>
internal sealed class PageTab
{
    public PageTab(PageDocument page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Page = page;
        Text = new TextDocument(page.SavedText);
        // A new page's caret is in its paragraph, ready for typing or the Insert buttons.
        Caret = page.IsUntitled && page.SavedText == PageDocument.BlankPage ? PageDocument.BlankPageCaret : 0;
    }

    /// <summary>The page's file, or an untitled page; Save As gives the tab another.</summary>
    public PageDocument Page { get; set; }

    /// <summary>The text being edited, which the editor shows while the tab is active, and its undo history.</summary>
    public TextDocument Text { get; }

    /// <summary>Where the caret goes when the tab's text is shown.</summary>
    public int Caret { get; set; }

    /// <summary>Whether the text differs from what's saved.</summary>
    public bool HasUnsavedChanges => Text.Text != Page.SavedText;
}
