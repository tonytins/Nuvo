using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>
/// Typing in the design view: each key one change to the text, so one Undo, made against the page as it was read
/// after the key before; and what's refused is said.
/// </summary>
public sealed class TypingTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static MainWindow Drawing(string text, ManualResetEventSlim? reading = null)
    {
        // A closed gate holds the page's reading back, as a long page does, so typing waits for it.
        Func<string, PageStructure> read = reading is null ? PageStructure.Read : page =>
        {
            reading.Wait(Limit);
            return PageStructure.Read(page);
        };
        MainWindow window = new(read, new FakeRenderer().RenderAsync) { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = text;
        WaitForDrawing(window);
        return window;
    }

    private static void WaitForDrawing(MainWindow window)
    {
        TestApp.RunUntil(() => window.StructureIsCurrent && window.Design.Drawn?.Tree.Structure == window.Structure, Limit);
        window.UpdateLayout();
    }

    // Clicks just after boundary index of the run that reads text, placing the caret there.
    private static void ClickAt(MainWindow window, string text, int index)
    {
        var drawn = window.Design.Drawn ?? throw new InvalidOperationException("Nothing is drawn.");
        var piece = drawn.Map.Pieces.First(piece => drawn.Tree.TextOf(piece.Node)?.Text == text);
        var inPage = new Point(piece.X + index * FakeRenderer.CharacterWidth + 2, piece.Y + piece.Height / 2 - window.Design.ScrollBar.Value);
        var point = window.Design.TranslatePoint(inPage, window) ?? throw new InvalidOperationException("The design view isn't in the window.");
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
    }

    // The text with the caret marked, once everything typed has been made and the page drawn again.
    private static string Settled(MainWindow window)
    {
        WaitForDrawing(window);
        return window.Text.Insert(window.Editor.CaretOffset, "|");
    }

    [Fact]
    public void TypedTextGoesInAtTheCaret() => TestApp.Run(() =>
    {
        using ManualResetEventSlim reading = new(initialState: true);
        var window = Drawing("<body><p>Some <b>bold</b> words</p></body>", reading);
        ClickAt(window, "bold", 2);

        // The second key comes before the page is read again after the first, and waits for it.
        reading.Reset();
        window.KeyTextInput("x");
        window.KeyTextInput("<");
        Assert.Equal("<body><p>Some <b>box|ld</b> words</p></body>", window.Text.Insert(window.Editor.CaretOffset, "|"));
        reading.Set();

        Assert.Equal("<body><p>Some <b>box&lt;|ld</b> words</p></body>", Settled(window));
        // Drawn with what was typed, and the caret shown again.
        Assert.Contains(window.Design.Drawn?.Tree.Nodes ?? [], node => node.Text == "box<ld");
        Assert.True(window.Design.CaretBox.IsVisible);
    });

    [Fact]
    public void EachKeyIsOneUndo() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some words</p></body>";
        var window = Drawing(page);
        ClickAt(window, "Some words", 4);

        window.KeyTextInput("a");
        window.KeyTextInput("b");
        Settled(window);
        Press(window, Key.Z, PhysicalKey.Z, RawInputModifiers.Control);

        Assert.Equal("<body><p>Somea words</p></body>", window.Text);
        Press(window, Key.Z, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(page, window.Text);
        Press(window, Key.Y, PhysicalKey.Y, RawInputModifiers.Control);
        Assert.Equal("<body><p>Somea words</p></body>", window.Text);
    });

    [Fact]
    public void BackspaceAndDeleteRemoveACharacter() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some &amp; words</p></body>");
        ClickAt(window, "Some & words", 6);

        Press(window, Key.Back, PhysicalKey.Backspace);
        Assert.Equal("<body><p>Some | words</p></body>", Settled(window));

        Press(window, Key.Delete, PhysicalKey.Delete);
        Assert.Equal("<body><p>Some |words</p></body>", Settled(window));
    });

    [Fact]
    public void BackspaceOverASelectionDeletesIt() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some <b>bold</b> words</p></body>");
        ClickAt(window, "Some ", 1);
        Press(window, Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Press(window, Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.Shift);

        Press(window, Key.Back, PhysicalKey.Backspace);

        Assert.Equal("<body><p>S|e <b>bold</b> words</p></body>", Settled(window));
    });

    [Fact]
    public void EnterSplitsTheParagraph() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some <b>bold</b> words</p></body>");
        ClickAt(window, "bold", 2);

        Press(window, Key.Enter, PhysicalKey.Enter);

        Assert.Equal("<body><p>Some <b>bo</b></p><p><b>|ld</b> words</p></body>", Settled(window));
        Assert.True(window.Design.CaretBox.IsVisible);

        Press(window, Key.Enter, PhysicalKey.Enter, RawInputModifiers.Shift);
        Assert.Equal("<body><p>Some <b>bo</b></p><p><b><br>|ld</b> words</p></body>", Settled(window));
    });

    [Fact]
    public void JoiningBlocksIsRefusedAndSaid() => TestApp.Run(() =>
    {
        const string page = "<body><p>One</p><p>Two</p></body>";
        var window = Drawing(page);
        ClickAt(window, "Two", 0);

        Press(window, Key.Back, PhysicalKey.Backspace);
        WaitForDrawing(window);

        Assert.Equal(page, window.Text);
        Assert.Equal(Words.Get(TextKeys.TypingCrossesBlock), window.StatusText);
        Assert.True(window.StatusIsProblem);
    });

    [Fact]
    public void BackspaceAtThePagesStartDoesNothingQuietly() => TestApp.Run(() =>
    {
        const string page = "<body>\n<p>One</p></body>";
        var window = Drawing(page);
        var status = window.StatusText;
        ClickAt(window, "One", 0);

        Press(window, Key.Back, PhysicalKey.Backspace);
        WaitForDrawing(window);

        Assert.Equal(page, window.Text);
        Assert.Equal(status, window.StatusText);
    });

    [Fact]
    public void TypingWaitingForTheReadingIsLetGoWhenTheCodeChanges() => TestApp.Run(() =>
    {
        using ManualResetEventSlim reading = new(initialState: true);
        var window = Drawing("<body><p>Some words</p></body>", reading);
        ClickAt(window, "Some words", 4);

        reading.Reset();
        window.KeyTextInput("a");
        window.KeyTextInput("b");
        // Before the page is read again, a change from elsewhere: "b" would land at a place worked out before it.
        window.Editor.Document.Insert(0, "<!-- x -->");
        reading.Set();

        Assert.Equal("<!-- x --><body><p>Somea words</p></body>", window.Text);
        WaitForDrawing(window);
        Assert.Equal("<!-- x --><body><p>Somea words</p></body>", window.Text);
    });
}
