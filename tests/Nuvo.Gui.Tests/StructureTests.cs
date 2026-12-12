using Avalonia.Input;
using Avalonia.Interactivity;
using Nuvo.Core.Pages;
using Nuvo.Core.Structure;
using Nuvo.Gui.Logging;
using Nuvo.Gui.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>
/// The page's structure, read as it's edited: the element chosen with the caret, and the page's warnings, counted in
/// the status bar and logged as they first appear.
/// </summary>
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

    private static List<string> Names(MainWindow window) => [.. window.Structure.Elements.Select(element => element.Name)];

    // What's been logged about the window's page, which other tests' windows can't have logged.
    private static List<LogEntry> Warnings(MainWindow window) =>
        [.. NuvoLog.Buffer.Entries.Where(entry => entry.Place?.Page == window.ActiveTab)];

    private static void Press(Avalonia.Controls.Control control, Key key) =>
        control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    [Fact]
    public void ANewWindowsStructureIsThePagesOwn() => TestApp.Run(() =>
    {
        MainWindow window = new();
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal(["html", "head", "meta", "meta", "title", "body", "p"], Names(window));
    });

    [Fact]
    public void ChoosingAnElementSelectsItsText() => TestApp.Run(() =>
    {
        var window = Showing("<ul>\n<li>One\n<li>Two\n</ul>");

        window.Choose(2);

        Assert.Equal("<li>Two", window.Editor.SelectedText);
        Assert.Equal(2, window.Chosen);
    });

    [Fact]
    public void MovingTheCaretChoosesItsElement() => TestApp.Run(() =>
    {
        var window = Showing("<p>a <b>bold</b> c</p>");

        window.Editor.CaretOffset = 8;

        Assert.Equal(1, window.Chosen);

        window.Editor.CaretOffset = 1;

        Assert.Equal(0, window.Chosen);
    });

    [Fact]
    public void OutsideEveryElementNothingIsChosen() => TestApp.Run(() =>
    {
        var window = Showing("words <b>x</b>\n more words");
        window.Editor.CaretOffset = 8;
        Assert.Equal(0, window.Chosen);

        window.Editor.CaretOffset = window.Editor.Document.TextLength;

        Assert.Null(window.Chosen);
    });

    [Fact]
    public void TypingIsReadAfterAPause() => TestApp.Run(() =>
    {
        var window = Showing("<p>a</p>");

        window.Editor.Document.Insert(window.Editor.Document.TextLength, "<h2>b</h2>");

        Assert.False(window.StructureIsCurrent);
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        Assert.Equal(["p", "h2"], Names(window));
    });

    [Fact]
    public void TypingWaitsForThePauseBeforeItsRead() => TestApp.Run(() =>
    {
        var window = TestApp.WithTypingPause(() => Showing("<p>a</p>"));

        window.Editor.Document.Insert(window.Editor.Document.TextLength, "<h2>b</h2>");
        var until = DateTime.UtcNow.AddMilliseconds(150);
        TestApp.RunUntil(() => DateTime.UtcNow > until, Limit);

        Assert.False(window.StructureIsCurrent);
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        Assert.Equal(["p", "h2"], Names(window));
    });

    [Fact]
    public void TheStatusBarCountsTheWarnings() => TestApp.Run(() =>
    {
        var window = Showing("<p>fine</p>");
        Assert.False(window.WarningCount.IsVisible);

        window.Editor.Text = "<p>two</i></p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.True(window.WarningCount.IsVisible);
        Assert.Equal(Words.Get(TextKeys.WarningCountOne), window.WarningCount.Content);

        window.Editor.Text = "<p>two</i></b></u></p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal(Words.Get(TextKeys.WarningCount, "3"), window.WarningCount.Content);

        window.Editor.Text = "<p>two</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.False(window.WarningCount.IsVisible);
    });

    [Fact]
    public void TheWarningCountShowsTheLog() => TestApp.Run(() =>
    {
        var window = Showing("<p>two</i></p>");
        window.ShowsBottom = false;

        window.WarningCount.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));

        Assert.True(window.BottomSide.IsVisible);
        Assert.Same(window.LogPage, window.BottomTabs.SelectedItem);
    });

    [Fact]
    public void AWarningIsLoggedWithItsPageAndLine() => TestApp.Run(() =>
    {
        var window = Showing("<p>one</p>\n<p>two</i></p>");

        var logged = Assert.Single(Warnings(window));
        var described = MainWindow.Describe(new PageWarning(PageWarningKind.NoStartTag, 16, "</i>"), line: 2);
        Assert.EndsWith(Words.Get(TextKeys.LogPageWarning, MainWindow.NameOf(window.ActiveTab), described), logged.Text, StringComparison.Ordinal);
        Assert.Contains(" WARN ", logged.Text, StringComparison.Ordinal);
        Assert.Equal(2, logged.Place?.Line);
        // The Log tab shows it.
        TestApp.RunUntil(() => window.Log.LineOf(logged) is not null, Limit);
        Assert.Contains(logged.Text, window.Log.Text, StringComparison.Ordinal);
    });

    [Fact]
    public void AWarningIsLoggedOnceHoweverOftenThePageIsRead() => TestApp.Run(() =>
    {
        var window = Showing("<p>two</i></p>");

        // Edited, and read again, with the warning still there but moved.
        window.Editor.Document.Insert(0, "<h1>Title</h1>\n");
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        window.Editor.Document.Insert(0, "\n");
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Single(Warnings(window));

        // A second one alike is a new warning.
        window.Editor.Document.Insert(window.Editor.Document.TextLength, "\n<p>three</i></p>");
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal([1, 4], Warnings(window).Select(entry => entry.Place?.Line));
    });

    [Fact]
    public void AFixedWarningIsntLoggedAgain() => TestApp.Run(() =>
    {
        var window = Showing("<p>two</i></p>");

        window.Editor.Text = "<p>two</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        window.Editor.Text = "<p>two</i></p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Single(Warnings(window));
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(null)]
    public void AWarningInTheLogGoesToItsLine(Key? key) => TestApp.Run(() =>
    {
        var window = Showing("<p>one</p>\n<p>two</i></p>\n<p>three</p>");
        var logged = Assert.Single(Warnings(window));
        TestApp.RunUntil(() => window.Log.LineOf(logged) is not null, Limit);
        window.Editor.CaretOffset = 0;
        // Another test's window may have logged the same words; this is this window's line.
        window.Log.View.TextArea.Caret.Line = window.Log.LineOf(logged) ?? 0;

        if (key is { } pressed)
            Press(window.Log.View.TextArea, pressed);
        else
            window.Log.View.TextArea.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));

        Assert.Equal(window.Editor.Document.GetLineByNumber(2).Offset, window.Editor.CaretOffset);
    });

    [Fact]
    public void AWarningInAnotherPageShowsThatPage() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var broken = folder.File("broken.html", "<p>one</p>\n<p>two</i></p>");
        var fine = folder.File("fine.html", "<p>fine</p>");
        MainWindow window = new() { AskAboutChanges = _ => Task.FromResult(UnsavedChoice.Cancel) };
        await window.OpenAsync(broken);
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        var place = Assert.Single(Warnings(window)).Place ?? throw new InvalidOperationException("No place.");
        await window.OpenAsync(fine);

        window.GoToPlace(place);

        Assert.Equal(broken, window.Page.Path);
        Assert.Equal(window.Editor.Document.GetLineByNumber(2).Offset, window.Editor.CaretOffset);
    });

    [Fact]
    public void AWarningInAClosedPageSaysSo() => TestApp.Run(async () =>
    {
        var window = Showing("<p>two</i></p>");
        var tab = window.ActiveTab;
        var place = Assert.Single(Warnings(window)).Place ?? throw new InvalidOperationException("No place.");
        await window.NewPageAsync();
        window.ShowChosenTab(tab);
        window.AskAboutChanges = _ => Task.FromResult(UnsavedChoice.DontSave);
        Assert.True(await window.CloseTabAsync(tab));
        var shown = window.ActiveTab;

        window.GoToPlace(place);

        Assert.Equal(Words.Get(TextKeys.LogPageClosed, MainWindow.NameOf(tab)), window.StatusText);
        Assert.Same(shown, window.ActiveTab);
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
        window.StructureShown += read => shown.Add([.. read.Elements.Select(element => element.Name)]);

        window.Editor.Document.Insert(0, "<h1>x</h1>");
        TestApp.RunUntil(() => Volatile.Read(ref held) == 1, Limit);
        // Typed while that read is under way: when it lands, the text it was read from is gone.
        window.Editor.Document.Insert(0, "<h2>y</h2>");
        release.Set();
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal(["h2", "h1", "p"], Names(window));
        Assert.Equal(2, Volatile.Read(ref held));
        // The structure of the text in between, which was never there long enough to be read, wasn't shown.
        Assert.Equal([["h2", "h1", "p"]], shown);
    });

    [Fact]
    public void AChosenElementStaysChosenWhenThePageIsReadAgain() => TestApp.Run(() =>
    {
        // Choosing b selects its text, which leaves the caret at its end, inside p.
        var window = Showing("<p>a <b>bold</b> c</p>\n");
        window.Choose(1);

        // An edit elsewhere that leaves the selection, as an inspector edit or a change made by another tool does.
        window.Editor.Document.Insert(window.Editor.Document.TextLength, "<i>x</i>");
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal("<b>bold</b>", window.Editor.SelectedText);
        Assert.Equal(1, window.Chosen);
    });
}
