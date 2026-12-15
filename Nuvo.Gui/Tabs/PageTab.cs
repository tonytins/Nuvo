using AvaloniaEdit.Document;
using Nuvo.Core.Pages;
using Nuvo.Core.Structure;
using Nuvo.Core.Styles;

namespace Nuvo.Gui.Tabs;

/// <summary>
/// One page open in the window: its file and the text being edited, with that text's own undo history, and where its
/// caret is. The window shows one tab at a time in its one editor and design view, swapping the tab's text in.
/// </summary>
/// <remarks>Make and use it on Avalonia's thread: its text belongs to the thread that made it.</remarks>
internal sealed class PageTab
{
    /// <summary>
    /// The Start tab: the start page in place of a page. It holds an empty, untitled page that's never saved or
    /// changed, so it has nothing unsaved, and a page being opened takes its place.
    /// </summary>
    public static PageTab Start() => new(PageDocument.Untitled("")) { IsStart = true };

    public PageTab(PageDocument page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Page = page;
        Text = new TextDocument(page.SavedText);
        // A new page's caret is in its paragraph, ready for typing or the Insert buttons.
        Caret = page.IsUntitled && page.SavedText == PageDocument.BlankPage ? PageDocument.BlankPageCaret : 0;
        Anchor = Caret;
    }

    /// <summary>The page's file, or an untitled page; Save As gives the tab another.</summary>
    public PageDocument Page { get; set; }

    /// <summary>The text being edited, which the editor shows while the tab is active, and its undo history.</summary>
    public TextDocument Text { get; }

    /// <summary>Where the caret goes when the tab's text is shown.</summary>
    public int Caret { get; set; }

    /// <summary>Where the selection began when the tab was last shown; the caret's place when nothing was selected.</summary>
    public int Anchor { get; set; }

    /// <summary>How far the code was scrolled when the tab was last shown.</summary>
    public double VerticalOffset { get; set; }

    /// <inheritdoc cref="VerticalOffset"/>
    public double HorizontalOffset { get; set; }

    /// <summary>
    /// Which Untitled page this is, while it has no file: the first is "Untitled", the next "Untitled 2", and so on.
    /// </summary>
    public int UntitledNumber { get; init; } = 1;

    /// <summary>
    /// The warnings logged for this page, by kind and markup, and how many of each, so each is logged once, as it
    /// first appears, however often the page is read.
    /// </summary>
    public Dictionary<(PageWarningKind Kind, string Source), int> LoggedWarnings { get; } = [];

    /// <summary>
    /// The design warnings from the page's last drawing, and the structure and look it was drawn from. They stand until
    /// it's drawn again, so the count doesn't fall and rise between a reading and the drawing that follows it.
    /// </summary>
    public (IReadOnlyList<PageWarning> Warnings, PageStructure? Structure, ColorScheme ColorScheme) DesignWarnings { get; set; } =
        ([], null, ColorScheme.Light);

    /// <summary>Whether it's the Start tab, showing the start page rather than a page.</summary>
    public bool IsStart { get; private init; }

    /// <summary>Whether the text differs from what's saved.</summary>
    public bool HasUnsavedChanges => Text.Text != Page.SavedText;

    /// <summary>
    /// Whether it's an Untitled page nobody has changed, or the Start tab, which a page being opened may take the
    /// place of.
    /// </summary>
    public bool IsUntouched => Page.IsUntitled && !HasUnsavedChanges;
}
