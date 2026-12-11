using Avalonia.Controls;
using Avalonia.Input;
using OmniPage.Gui.Properties;

namespace OmniPage.Gui.Tests;

/// <summary>The Properties panel: Format and Link for the chosen element, each change one edit Undo takes back.</summary>
public sealed class PropertiesTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A window showing text, read, with the element at outline row index chosen.
    private static MainWindow Choosing(string text, int index)
    {
        MainWindow window = new();
        window.Editor.Text = text;
        WaitForRead(window);
        window.Outline.SelectedIndex = index;
        return window;
    }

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
    public void WithNothingChosenItSaysHowToChoose() => TestApp.Run(() =>
    {
        var window = Choosing("<p>x</p>", -1);

        Assert.True(window.Properties.Hint.IsVisible);
        Assert.False(window.Properties.ShowsFormat);
        Assert.False(window.Properties.ShowsLink);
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
        Assert.False(window.Properties.Hint.IsVisible);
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
    public void AnythingElseSaysThereIsNothingHereYet() => TestApp.Run(() =>
    {
        var window = Choosing("<table><tr><td>x</td></tr></table>", 0);

        Assert.True(window.Properties.NothingHere.IsVisible);
        Assert.Equal(Words.Get(TextKeys.PropertiesNothingHere, "table"), window.Properties.NothingHere.Text);
        Assert.False(window.Properties.ShowsFormat);
        Assert.False(window.Properties.ShowsLink);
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
        Assert.Equal(1, window.Outline.SelectedIndex);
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
        Assert.Equal(Words.Get(TextKeys.TagNoEndTag, "p"), window.StatusText);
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
}
