using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nuvo.Gui.Properties;

namespace Nuvo.Gui.Tests;

/// <summary>
/// The Properties panel: Format, Strong, Emphasis, alignment, Link, lists, and Target for the text the caret is in, each
/// change one edit Undo takes back.
/// </summary>
public sealed class PropertiesTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A window showing text, read, with the element at index chosen, or none.
    private static MainWindow Choosing(string text, int? index)
    {
        MainWindow window = new();
        window.Editor.Text = text;
        WaitForRead(window);
        window.Choose(index);
        return window;
    }

    // A window showing text, read, with the caret where | is.
    private static MainWindow Caret(string marked)
    {
        var caret = marked.IndexOf('|', StringComparison.Ordinal);
        MainWindow window = new();
        window.Editor.Text = marked.Remove(caret, 1);
        WaitForRead(window);
        window.Editor.CaretOffset = caret;
        return window;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void WaitForRead(MainWindow window) => TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

    private static void Press(Control control, Key key) =>
        control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    private static int Format(string tag)
    {
        for (var i = 0; i < PropertiesPane.Formats.Count; i++)
        {
            if (PropertiesPane.Formats[i].Tag == tag)
                return i;
        }

        throw new InvalidOperationException($"Format has no {tag}.");
    }

    [Fact]
    public void WithNothingChosenTheControlsAreStillThere() => TestApp.Run(() =>
    {
        var window = Choosing("<p>x</p>", null);

        Assert.True(window.Properties.FormatBox.IsEffectivelyVisible);
        Assert.True(window.Properties.StrongButton.IsEffectivelyVisible);
        Assert.True(window.Properties.StrongButton.IsEnabled);
        Assert.True(window.Properties.LinkBox.IsEffectivelyVisible);
    });

    [Fact]
    public void InNoTextOnlyStrongAndEmphasisAreOn() => TestApp.Run(() =>
    {
        // Before the doctype, the caret is in no text.
        var window = Caret("|<!DOCTYPE html>\n<p>x</p>");

        Assert.True(window.Properties.StrongButton.IsEnabled);
        Assert.True(window.Properties.EmphasisButton.IsEnabled);
        Assert.False(window.Properties.ShowsFormat);
        Assert.False(window.Properties.ShowsLink);
        Assert.False(window.Properties.AlignButton("left").IsEnabled);
        Assert.False(window.Properties.BulletedButton.IsEnabled);
    });

    [Theory]
    [InlineData("<p>x</p>", "p")]
    [InlineData("<h3>x</h3>", "h3")]
    [InlineData("<pre>x</pre>", "pre")]
    public void ABlockShowsItsFormat(string text, string tag) => TestApp.Run(() =>
    {
        var window = Choosing(text, 0);

        Assert.True(window.Properties.ShowsFormat);
        Assert.False(window.Properties.ShowsLink);
        Assert.Equal(Format(tag), window.Properties.FormatBox.SelectedIndex);
    });

    [Fact]
    public void ALinkShowsItsHref() => TestApp.Run(() =>
    {
        var window = Choosing("<a href=\"trains.html\">Trains</a>", 0);

        Assert.True(window.Properties.ShowsLink);
        Assert.False(window.Properties.ShowsFormat);
        Assert.Equal("trains.html", window.Properties.LinkBox.Text);
    });

    [Fact]
    public void ATableCellHasNoFormatOrLinkButCanBeAligned() => TestApp.Run(() =>
    {
        var window = Choosing("<table><tr><td>x</td></tr></table>", 2);

        Assert.False(window.Properties.ShowsFormat);
        Assert.False(window.Properties.ShowsLink);
        Assert.True(window.Properties.AlignButton("center").IsEnabled);
        Assert.False(window.Properties.BulletedButton.IsEnabled);
    });

    [Fact]
    public void ChoosingAFormatRenamesTheTagAndOneUndoTakesItBack() => TestApp.Run(() =>
    {
        const string text = "<body>\n<P class=x>one <b>two</b></P>\n</body>";
        var window = Choosing(text, 1);

        window.Properties.FormatBox.SelectedIndex = Format("h2");
        WaitForRead(window);

        Assert.Equal("<body>\n<H2 class=x>one <b>two</b></H2>\n</body>", window.Text);
        // The element stays chosen under its new name.
        Assert.Equal(1, window.Chosen);
        Assert.Equal("h2", window.Properties.Element?.Name);
        Assert.Equal(Format("h2"), window.Properties.FormatBox.SelectedIndex);

        window.Editor.Undo();

        Assert.Equal(text, window.Text);
    });

    [Fact]
    public void AFormatForABlockWithoutItsEndTagIsRefusedAndSaysWhy() => TestApp.Run(() =>
    {
        const string text = "<p>one<p>two</p>";
        var window = Choosing(text, 0);

        window.Properties.FormatBox.SelectedIndex = Format("h1");

        Assert.Equal(text, window.Text);
        Assert.True(window.StatusIsProblem);
        Assert.Equal(Words.Get(TextKeys.TagNotChanged, "p"), window.StatusText);
        // The list goes back to what the page says.
        Assert.Equal(Format("p"), window.Properties.FormatBox.SelectedIndex);
    });

    [Fact]
    public void SettingTheLinkChangesItsHrefAndOneUndoTakesItBack() => TestApp.Run(() =>
    {
        const string text = "<p><a href='old.html' title=t>x</a></p>";
        var window = Choosing(text, 1);

        window.Properties.LinkBox.Text = "new.html";
        Press(window.Properties.LinkBox, Key.Enter);
        WaitForRead(window);

        Assert.Equal("<p><a href='new.html' title=t>x</a></p>", window.Text);
        Assert.Equal("new.html", window.Properties.LinkBox.Text);

        window.Editor.Undo();

        Assert.Equal(text, window.Text);
    });

    [Fact]
    public void ALinkWithoutAnHrefGetsOne() => TestApp.Run(() =>
    {
        var window = Choosing("<a name=top>x</a>", 0);
        Assert.Equal("", window.Properties.LinkBox.Text);

        window.Properties.LinkBox.Text = "index.html";
        Press(window.Properties.LinkBox, Key.Enter);
        WaitForRead(window);

        Assert.Equal("<a name=top href=\"index.html\">x</a>", window.Text);
    });

    [Fact]
    public void EscapePutsTheLinkBack() => TestApp.Run(() =>
    {
        const string text = "<a href=a.html>x</a>";
        var window = Choosing(text, 0);

        window.Properties.LinkBox.Text = "typed";
        Press(window.Properties.LinkBox, Key.Escape);

        Assert.Equal("a.html", window.Properties.LinkBox.Text);
        Assert.Equal(text, window.Text);
    });

    [Fact]
    public void ALinkLeftAsItWasChangesNothing() => TestApp.Run(() =>
    {
        const string text = "<a href=a.html>x</a>";
        var window = Choosing(text, 0);

        Press(window.Properties.LinkBox, Key.Enter);

        Assert.Equal(text, window.Text);
        Assert.False(window.Editor.CanUndo);
    });

    [Fact]
    public void ThePanelFollowsTheTextTheCaretIsIn() => TestApp.Run(() =>
    {
        var window = Caret("<h2 align=right><a href=x.html target=_top><em>o|ne</em></a></h2>");

        Assert.Equal("em", window.Properties.Element?.Name);
        Assert.Equal(Format("h2"), window.Properties.FormatBox.SelectedIndex);
        Assert.True(window.Properties.EmphasisButton.IsChecked);
        Assert.False(window.Properties.StrongButton.IsChecked);
        Assert.True(window.Properties.AlignButton("right").IsChecked);
        Assert.False(window.Properties.AlignButton("left").IsChecked);
        Assert.Equal("x.html", window.Properties.LinkBox.Text);
        Assert.Equal("_top", window.Properties.TargetBox.SelectedItem);
        Assert.False(window.Properties.BulletedButton.IsChecked);
    });

    [Fact]
    public void FormatRenamesTheParagraphTheCaretIsIn() => TestApp.Run(() =>
    {
        const string text = "<p>one <b>two</b></p>";
        var window = Caret("<p>one <b>t|wo</b></p>");

        window.Properties.FormatBox.SelectedIndex = Format("h3");
        WaitForRead(window);

        Assert.Equal("<h3>one <b>two</b></h3>", window.Text);
        // The caret stays in the same text.
        Assert.Equal("<h3>one <b>t".Length, window.Editor.CaretOffset);
        Assert.Equal("b", window.Properties.Element?.Name);

        window.Editor.Undo();

        Assert.Equal(text, window.Text);
    });

    [Fact]
    public void AnAlignmentButtonAlignsTheParagraphAndAgainTakesItAway() => TestApp.Run(() =>
    {
        const string text = "<p>o|ne</p>";
        var window = Caret(text);

        Click(window.Properties.AlignButton("center"));
        WaitForRead(window);

        Assert.Equal("<p style=\"text-align: center\">one</p>", window.Text);
        Assert.True(window.Properties.AlignButton("center").IsChecked);

        Click(window.Properties.AlignButton("center"));
        WaitForRead(window);

        Assert.Equal("<p>one</p>", window.Text);
        Assert.False(window.Properties.AlignButton("center").IsChecked);
        window.Editor.Undo();
        window.Editor.Undo();
        Assert.Equal(text.Replace("|", "", StringComparison.Ordinal), window.Text);
    });

    [Fact]
    public void TheListButtonsMakeChangeAndTakeAwayAList() => TestApp.Run(() =>
    {
        var window = Caret("<p>o|ne</p>");

        Click(window.Properties.BulletedButton);
        WaitForRead(window);
        Assert.Equal("<ul><li>one</li></ul>", window.Text);
        Assert.True(window.Properties.BulletedButton.IsChecked);

        Click(window.Properties.NumberedButton);
        WaitForRead(window);
        Assert.Equal("<ol><li>one</li></ol>", window.Text);
        Assert.True(window.Properties.NumberedButton.IsChecked);

        Click(window.Properties.NumberedButton);
        WaitForRead(window);
        Assert.Equal("<p>one</p>", window.Text);
        Assert.False(window.Properties.NumberedButton.IsChecked);
    });

    [Fact]
    public void AListWhereThereIsNoBlockIsRefusedAndSaysWhy() => TestApp.Run(() =>
    {
        const string text = "<table><tr><td>o|ne</td></tr></table>";
        var window = Caret(text);

        window.Properties.List?.Invoke("ul");

        Assert.Equal(text.Replace("|", "", StringComparison.Ordinal), window.Text);
        Assert.True(window.StatusIsProblem);
        Assert.Equal(Words.Get(TextKeys.FormatNoBlock), window.StatusText);
    });

    [Fact]
    public void TheStrongButtonMakesTheSelectionStrong() => TestApp.Run(() =>
    {
        var window = Caret("<p>|one two</p>");
        window.Editor.Select(3, 3);

        Click(window.Properties.StrongButton);
        WaitForRead(window);

        Assert.Equal("<p><strong>one</strong> two</p>", window.Text);
        Assert.True(window.Properties.StrongButton.IsChecked);
    });

    [Fact]
    public void TargetSetsTheLinksTargetAndNoneTakesItAway() => TestApp.Run(() =>
    {
        var window = Caret("<p><a href=x.html>o|ne</a></p>");

        window.Properties.TargetBox.SelectedItem = "_blank";
        WaitForRead(window);
        Assert.Equal("<p><a href=x.html target=\"_blank\">one</a></p>", window.Text);
        Assert.Equal("_blank", window.Properties.TargetBox.SelectedItem);

        window.Properties.TargetBox.SelectedIndex = 0;
        WaitForRead(window);
        Assert.Equal("<p><a href=x.html>one</a></p>", window.Text);
    });

    [Fact]
    public void TheLinkInsideOtherTextIsTheOneSet() => TestApp.Run(() =>
    {
        var window = Caret("<p><a href=old.html><b>o|ne</b></a></p>");

        window.Properties.LinkBox.Text = "new.html";
        Press(window.Properties.LinkBox, Key.Enter);
        WaitForRead(window);

        Assert.Equal("<p><a href=new.html><b>one</b></a></p>", window.Text);
        Assert.Equal("b", window.Properties.Element?.Name);
    });

    [Fact]
    public void TheArrowHidesAndShowsTheSecondRow() => TestApp.Run(() =>
    {
        var window = Caret("<p>o|ne</p>");
        window.Show();

        Assert.True(window.Properties.BulletedButton.IsEffectivelyVisible);

        Click(window.Properties.MoreButton);

        Assert.False(window.Properties.ShowsMore);
        Assert.False(window.Properties.BulletedButton.IsEffectivelyVisible);
        Assert.True(window.Properties.StrongButton.IsEffectivelyVisible);

        Click(window.Properties.MoreButton);

        Assert.True(window.Properties.BulletedButton.IsEffectivelyVisible);
    });
}
