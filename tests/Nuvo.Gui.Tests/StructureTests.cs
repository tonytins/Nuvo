using Avalonia.Threading;
using Nuvo.Core.Structure;
using Nuvo.Gui.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>The outline and warnings, and how they and the code follow one another.</summary>
public sealed class StructureTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A window showing text, once its structure has been read.
    private static MainWindow Showing(string text)
    {
        MainWindow window = new();
        window.Editor.Text = text;
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        return window;
    }

    private static List<string> Labels(MainWindow window) =>
        [.. (window.Outline.ItemsSource as IEnumerable<OutlineRow> ?? []).Select(row => row.Label)];

    [Fact]
    public void TheOutlineListsTheElementsWithTheirIdsAndClasses() => TestApp.Run(() =>
    {
        var window = Showing("<body><div id=\"main\" class=\"wide  dark\"><p>Hi</p></div></body>");

        Assert.Equal(["body", "div#main.wide.dark", "p"], Labels(window));
        Assert.False(window.OutlineEmpty.IsVisible);
    });

    [Fact]
    public void ANewWindowsOutlineIsThePagesOwn() => TestApp.Run(() =>
    {
        MainWindow window = new();
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal(["html", "head", "meta", "meta", "title", "body", "p"], Labels(window));
    });

    [Fact]
    public void APageWithoutElementsSaysSo() => TestApp.Run(() =>
    {
        var window = Showing("just words");

        Assert.Empty(Labels(window));
        Assert.True(window.OutlineEmpty.IsVisible);
    });

    [Fact]
    public void ChoosingInTheOutlineSelectsTheElementsText() => TestApp.Run(() =>
    {
        var window = Showing("<ul>\n<li>One\n<li>Two\n</ul>");

        window.Outline.SelectedIndex = 2;

        Assert.Equal("<li>Two", window.Editor.SelectedText);
    });

    [Fact]
    public void MovingTheCaretChoosesItsElementInTheOutline() => TestApp.Run(() =>
    {
        var window = Showing("<p>a <b>bold</b> c</p>");

        window.Editor.CaretOffset = 8;

        Assert.Equal(1, window.Outline.SelectedIndex);

        window.Editor.CaretOffset = 1;

        Assert.Equal(0, window.Outline.SelectedIndex);
    });

    [Fact]
    public void OutsideEveryElementNothingIsChosen() => TestApp.Run(() =>
    {
        var window = Showing("words <b>x</b>\n more words");
        window.Editor.CaretOffset = 8;
        Assert.Equal(0, window.Outline.SelectedIndex);

        window.Editor.CaretOffset = window.Editor.Document.TextLength;

        Assert.Equal(-1, window.Outline.SelectedIndex);
    });

    [Fact]
    public void TypingUpdatesTheOutlineAfterAPause() => TestApp.Run(() =>
    {
        var window = Showing("<p>a</p>");

        window.Editor.Document.Insert(window.Editor.Document.TextLength, "<h2>b</h2>");

        Assert.False(window.StructureIsCurrent);
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        Assert.Equal(["p", "h2"], Labels(window));
    });

    [Fact]
    public void WarningsAreListedWithTheirLineAndGoThere() => TestApp.Run(() =>
    {
        var window = Showing("<p>one</p>\n<p>two</i></p>");

        var row = Assert.Single(window.WarningList.ItemsSource as IEnumerable<WarningRow> ?? []);
        Assert.Equal(MainWindow.Describe(new PageWarning(PageWarningKind.NoStartTag, 16, "</i>"), line: 2), row.Text);
        Assert.True(window.WarningsGroup.IsOpen);
        Assert.False(window.WarningsNone.IsVisible);
        Assert.Equal(Words.Get(TextKeys.PaneWarnings), window.WarningsGroup.Title);
        Assert.Equal("1", window.WarningsGroup.Detail);

        window.WarningList.SelectedIndex = 0;

        Assert.Equal(row.Offset, window.Editor.CaretOffset);
    });

    [Fact]
    public void WithoutWarningsTheGroupStaysAndSaysSo() => TestApp.Run(() =>
    {
        var window = Showing("<p>fine</p>");

        Assert.Contains(window.WarningsGroup, window.Sidebar.Groups);
        Assert.Equal(Words.Get(TextKeys.PaneWarnings), window.WarningsGroup.Title);
        Assert.Equal("0", window.WarningsGroup.Detail);
        Assert.True(window.WarningsNone.IsVisible);
        Assert.Empty(window.WarningList.ItemsSource as IEnumerable<WarningRow> ?? []);
    });

    [Fact]
    public void WarningsThatGoAwayLeaveTheGroupSayingSo() => TestApp.Run(() =>
    {
        var window = Showing("<p>two</i></p>");
        Assert.False(window.WarningsNone.IsVisible);

        window.Editor.Text = "<p>two</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal(Words.Get(TextKeys.PaneWarnings), window.WarningsGroup.Title);
        Assert.Equal("0", window.WarningsGroup.Detail);
        Assert.True(window.WarningsNone.IsVisible);
    });

    [Fact]
    public void TheOutlineHasMostOfTheSide() => TestApp.Run(() =>
    {
        MainWindow window = new();

        Assert.Equal([window.OutlineGroup, window.WarningsGroup, window.FilesGroup], window.Sidebar.Groups);
        Assert.True(window.OutlineGroup.Weight > window.WarningsGroup.Weight);
        Assert.True(window.OutlineGroup.Weight > window.FilesGroup.Weight);
        Assert.Equal(Words.Get(TextKeys.PaneOutline), window.OutlineGroup.Title);
        // Before the page is first read.
        Assert.Equal(Words.Get(TextKeys.PaneWarnings), window.WarningsGroup.Title);
        Assert.Equal("0", window.WarningsGroup.Detail);
    });

    [Theory]
    [InlineData(PageWarningKind.NoStartTag)]
    [InlineData(PageWarningKind.NotClosed)]
    [InlineData(PageWarningKind.EndTagNotNeeded)]
    [InlineData(PageWarningKind.EndTagNotAllowed)]
    [InlineData(PageWarningKind.Other)]
    public void EveryWarningIsPutInWords(PageWarningKind kind)
    {
        var said = MainWindow.Describe(new PageWarning(kind, 0, "</q>"), line: 7);

        Assert.DoesNotContain(said, typeof(TextKeys).GetFields().Select(field => field.GetRawConstantValue()).OfType<string>());
        Assert.Contains("</q>", said, StringComparison.Ordinal);
        Assert.Contains("7", said, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowShowsItsTagIdAndFirstClasses()
    {
        var element = new PageElement("div", 2, 0, 1, 1, false,
        [
            new PageAttribute("class", "a b c d", 0, 0, 0, AttributeQuote.Double),
            new PageAttribute("ID", "top", 0, 0, 0, AttributeQuote.Double),
        ]);

        var row = OutlineRow.For(element);

        Assert.Equal("div#top.a.b.c…", row.Label);
        Assert.Equal(2 * OutlineRow.IndentPerLevel, row.Indent.Left);
    }

    [Fact]
    public void TheQueueReadsOnlyTheNewestTextWaiting() => TestApp.Run(() =>
    {
        // The first read is held until the test lets it go, while two more are asked for.
        using ManualResetEventSlim release = new();
        List<string> readTexts = [];
        List<int> heard = [];
        StructureQueue queue = new(text =>
        {
            lock (readTexts)
                readTexts.Add(text);
            if (text == "first")
                release.Wait(Limit);
            return PageStructure.Read(text);
        });
        queue.Read += (_, version) => heard.Add(version);

        queue.Request("first", 1);
        TestApp.RunUntil(() => { lock (readTexts) return readTexts.Count == 1; }, Limit);
        queue.Request("second", 2);
        queue.Request("third", 3);
        release.Set();
        TestApp.RunUntil(() => !queue.IsBusy, Limit);

        Assert.Equal(["first", "third"], readTexts);
        Assert.Equal([1, 3], heard);
    });

    [Fact]
    public void AFailedReadIsReportedAndTheQueueGoesOn() => TestApp.Run(() =>
    {
        List<string> failures = [];
        List<int> heard = [];
        StructureQueue queue = new(text => text == "bad" ? throw new InvalidOperationException("broken") : PageStructure.Read(text));
        queue.Failed += exception => failures.Add(exception.Message);
        queue.Read += (_, version) => heard.Add(version);

        queue.Request("bad", 1);
        TestApp.RunUntil(() => !queue.IsBusy, Limit);
        queue.Request("<p>good</p>", 2);
        TestApp.RunUntil(() => !queue.IsBusy, Limit);

        Assert.Equal(["broken"], failures);
        Assert.Equal([2], heard);
    });

    [Fact]
    public void AResultForOldTextIsntShown() => TestApp.Run(() =>
    {
        // Reads of text with "<h1>" in it are held until the test lets them go.
        using ManualResetEventSlim release = new();
        var held = 0;
        MainWindow window = new(text =>
        {
            if (text.Contains("<h1>", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref held);
                release.Wait(Limit);
            }

            return PageStructure.Read(text);
        });
        window.Editor.Text = "<p>a</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        List<List<string>> shown = [];
        window.Outline.PropertyChanged += (_, change) =>
        {
            if (change.Property == Avalonia.Controls.ItemsControl.ItemsSourceProperty)
                shown.Add(Labels(window));
        };

        window.Editor.Document.Insert(0, "<h1>x</h1>");
        TestApp.RunUntil(() => Volatile.Read(ref held) == 1, Limit);
        // Typed while that read is under way: when it lands, the text it was read from is gone.
        window.Editor.Document.Insert(0, "<h2>y</h2>");
        release.Set();
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal(["h2", "h1", "p"], Labels(window));
        Assert.Equal(2, Volatile.Read(ref held));
        // The outline of the text in between, which was never there long enough to be read, wasn't shown.
        Assert.Equal([["h2", "h1", "p"]], shown);
    });

    [Fact]
    public void AChosenElementStaysChosenWhenThePageIsReadAgain() => TestApp.Run(() =>
    {
        // Choosing b selects its text, which leaves the caret at its end, inside p.
        var window = Showing("<p>a <b>bold</b> c</p>\n");
        window.Outline.SelectedIndex = 1;

        // An edit elsewhere that leaves the selection, as an inspector edit or a change made by another tool does.
        window.Editor.Document.Insert(window.Editor.Document.TextLength, "<i>x</i>");
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal("<b>bold</b>", window.Editor.SelectedText);
        Assert.Equal(1, window.Outline.SelectedIndex);
    });
}
