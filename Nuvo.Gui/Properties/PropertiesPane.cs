using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Properties;

/// <summary>
/// The chosen element's properties, after Dreamweaver's Properties panel: the controls that suit the element, side by
/// side. A paragraph, heading, or preformatted block gets Format, which changes its tag; a link gets Link, its href.
/// The pane only asks; the window makes each change to the page's text, through <see cref="Rename"/> and
/// <see cref="SetLink"/>, and shows the element again once the page has been read.
/// </summary>
/// <remarks>
/// Formatting text inside an element, such as bold or a list, needs a selection in the design view, which there isn't
/// yet; until then this works on whole elements.
/// </remarks>
public sealed class PropertiesPane : Border
{
    /// <summary>The tags Format offers, in the order it lists them, with the words for each.</summary>
    public static readonly IReadOnlyList<(string Tag, string Words)> Formats =
    [
        ("p", Words.Get(TextKeys.FormatParagraph)),
        ("h1", Words.Get(TextKeys.FormatHeading, 1)),
        ("h2", Words.Get(TextKeys.FormatHeading, 2)),
        ("h3", Words.Get(TextKeys.FormatHeading, 3)),
        ("h4", Words.Get(TextKeys.FormatHeading, 4)),
        ("h5", Words.Get(TextKeys.FormatHeading, 5)),
        ("h6", Words.Get(TextKeys.FormatHeading, 6)),
        ("pre", Words.Get(TextKeys.FormatPreformatted)),
    ];

    private readonly TextBlock hint = Note(Words.Get(TextKeys.PropertiesHint));
    private readonly TextBlock nothingHere = Note("");
    private readonly TextBlock elementName = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
    private readonly StackPanel formatField;
    private readonly StackPanel linkField;
    private readonly WrapPanel fields;
    // Set while the pane shows an element, so the controls it fills in don't read as someone's choice.
    private bool showing;
    // The link last handed over, so a box that loses focus before the page is read again doesn't set it twice.
    private string? committedLink;

    public PropertiesPane()
    {
        FormatBox = new ComboBox { Width = 160, ItemsSource = Formats.Select(format => format.Words).ToList() };
        FormatBox.SelectionChanged += (_, _) => ChooseFormat();
        formatField = Field(Words.Get(TextKeys.PropertiesFormat), FormatBox);

        LinkBox = new TextBox { Width = 260 };
        ToolTip.SetTip(LinkBox, Words.Get(TextKeys.PropertiesLinkTip));
        LinkBox.KeyDown += OnLinkKey;
        LinkBox.LostFocus += (_, _) => CommitLink();
        linkField = Field(Words.Get(TextKeys.PropertiesLink), LinkBox);

        fields = new WrapPanel { Margin = new Thickness(10, 6, 10, 6), Children = { elementName, formatField, linkField } };
        Child = new ScrollViewer
        {
            Content = new StackPanel { Children = { hint, fields, nothingHere } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        Show(null);
    }

    /// <summary>Changes the element's tag to the one given; gives whether it was changed, or refused and reported.</summary>
    public Func<string, bool>? Rename { get; set; }

    /// <summary>Sets the link's href, adding it when there's none; gives whether it was set, or refused and reported.</summary>
    public Func<string, bool>? SetLink { get; set; }

    /// <summary>The element shown, or <see langword="null"/> when none is chosen.</summary>
    public PageElement? Element { get; private set; }

    internal ComboBox FormatBox { get; }

    internal TextBox LinkBox { get; }

    internal bool ShowsFormat => formatField.IsVisible;

    internal bool ShowsLink => linkField.IsVisible;

    internal TextBlock Hint => hint;

    internal TextBlock NothingHere => nothingHere;

    /// <summary>Puts the keyboard in the Link box, with its text selected, when it's shown, as after Make Link.</summary>
    public void FocusLink()
    {
        if (!ShowsLink || !IsEffectivelyVisible)
            return;
        LinkBox.Focus();
        LinkBox.SelectAll();
    }

    /// <summary>Shows the controls that suit <paramref name="element"/>, or a hint when it's <see langword="null"/>.</summary>
    public void Show(PageElement? element)
    {
        var same = Element is { } before && element is not null && before.Start == element.Start && before.Name == element.Name;
        Element = element;
        showing = true;
        try
        {
            var format = element is null ? -1 : IndexOfFormat(element.Name);
            var link = element?.Name == "a";
            hint.IsVisible = element is null;
            fields.IsVisible = element is not null;
            formatField.IsVisible = format >= 0;
            linkField.IsVisible = link;
            nothingHere.IsVisible = element is not null && format < 0 && !link;
            if (element is null)
                return;

            elementName.Text = Words.Get(TextKeys.InspectorElement, element.Name);
            nothingHere.Text = Words.Get(TextKeys.PropertiesNothingHere, element.Name);
            FormatBox.SelectedIndex = format;
            var href = element.Attribute("href") ?? "";
            committedLink = null;
            // What's being typed stays; a box that isn't being typed in shows what the page now says.
            if (!same || !LinkBox.IsFocused || LinkBox.Text == href)
                LinkBox.Text = href;
        }
        finally
        {
            showing = false;
        }
    }

    private static int IndexOfFormat(string tag)
    {
        for (var i = 0; i < Formats.Count; i++)
        {
            if (Formats[i].Tag == tag)
                return i;
        }

        return -1;
    }

    private void ChooseFormat()
    {
        var index = FormatBox.SelectedIndex;
        if (showing || Element is not { } element || index < 0 || index >= Formats.Count)
            return;
        var tag = Formats[index].Tag;
        if (tag == element.Name)
            return;
        if (Rename is null || !Rename(tag))
        {
            // Refused: the list goes back to what the page says.
            showing = true;
            try
            {
                FormatBox.SelectedIndex = IndexOfFormat(element.Name);
            }
            finally
            {
                showing = false;
            }
        }
    }

    private void OnLinkKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                CommitLink();
                break;
            case Key.Escape:
                e.Handled = true;
                LinkBox.Text = committedLink ?? Element?.Attribute("href") ?? "";
                break;
        }
    }

    private void CommitLink()
    {
        if (Element is not { Name: "a" } element || SetLink is null)
            return;
        var value = LinkBox.Text ?? "";
        if (value == (committedLink ?? element.Attribute("href") ?? ""))
            return;
        if (SetLink(value))
            committedLink = value;
    }

    // A label and its control, side by side, as Dreamweaver lays out Properties.
    private static StackPanel Field(string label, Control control) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 6,
        Margin = new Thickness(0, 0, 16, 4),
        Children =
        {
            new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
            control,
        },
    };

    private static TextBlock Note(string text) => new()
    {
        Classes = { "secondary" },
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12,
        Margin = new Thickness(10, 6, 10, 6),
    };
}
