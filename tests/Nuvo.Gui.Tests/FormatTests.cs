using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Nuvo.Core.Structure;
using Nuvo.Gui.Menus;

namespace Nuvo.Gui.Tests;

/// <summary>
/// The Format menu, and its keys, on a selection made in the design view: strong, emphasis, and links, each one change
/// to the text, and what's refused said.
/// </summary>
public sealed class FormatTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static MainWindow Drawing(string text)
    {
        MainWindow window = new(PageStructure.Read, new FakeRenderer().RenderAsync) { Width = 1100, Height = 720 };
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

    private static Point At(MainWindow window, string text, int index)
    {
        var drawn = window.Design.Drawn ?? throw new InvalidOperationException("Nothing is drawn.");
        var piece = drawn.Map.Pieces.First(piece => drawn.Tree.TextOf(piece.Node)?.Text == text);
        var inPage = new Point(piece.X + index * FakeRenderer.CharacterWidth + 2, piece.Y + piece.Height / 2 - window.Design.ScrollBar.Value);
        return window.Design.TranslatePoint(inPage, window) ?? throw new InvalidOperationException("The design view isn't in the window.");
    }

    // Selects from boundary `from` to boundary `to` of the run that reads text, by Shift-clicking.
    private static void Select(MainWindow window, string text, int from, int to)
    {
        var start = At(window, text, from);
        var end = At(window, text, to);
        window.MouseDown(start, MouseButton.Left);
        window.MouseUp(start, MouseButton.Left);
        window.MouseDown(end, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.Shift);
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.Control, physical, null);
        window.KeyRelease(key, RawInputModifiers.Control, physical, null);
    }

    private static void Run(MainWindow window, string item) =>
        (AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuFormat), Words.Get(item)) ?? throw new InvalidOperationException($"No {item}.")).Run();

    [Fact]
    public void ControlBMakesTheSelectionStrongAndTakesItAway() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some words</p></body>";
        var window = Drawing(page);
        Select(window, "Some words", 5, 10);

        Press(window, Key.B, PhysicalKey.B);
        WaitForDrawing(window);

        Assert.Equal("<body><p>Some <strong>words</strong></p></body>", window.Text);
        // The same text stays selected, inside the new element.
        Assert.Equal("words", window.Editor.SelectedText);
        Assert.Equal("strong", window.Inspector.Element?.Name);

        Press(window, Key.B, PhysicalKey.B);
        WaitForDrawing(window);

        Assert.Equal(page, window.Text);
        Assert.Equal("words", window.Editor.SelectedText);
    });

    [Fact]
    public void EmphasisIsInTheFormatMenu() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some words</p></body>");
        Select(window, "Some words", 0, 4);

        Run(window, TextKeys.ItemEmphasis);
        WaitForDrawing(window);

        Assert.Equal("<body><p><em>Some</em> words</p></body>", window.Text);
        window.Editor.Undo();
        Assert.Equal("<body><p>Some words</p></body>", window.Text);
    });

    [Fact]
    public void WithNothingSelectedItSays() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some words</p></body>";
        var window = Drawing(page);
        var point = At(window, "Some words", 2);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);

        Press(window, Key.B, PhysicalKey.B);

        Assert.Equal(page, window.Text);
        Assert.Equal(Words.Get(TextKeys.FormatNothingSelected), window.StatusText);
    });

    [Fact]
    public void MakeLinkAsksForTheAddressInProperties() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some words</p></body>");
        Select(window, "Some words", 5, 10);

        Press(window, Key.L, PhysicalKey.L);
        WaitForDrawing(window);

        Assert.Equal("<body><p>Some <a href=\"\">words</a></p></body>", window.Text);
        Assert.Equal("a", window.Properties.Element?.Name);
        Assert.True(window.Properties.LinkBox.IsFocused);

        window.KeyTextInput("next.html");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal("<body><p>Some <a href=\"next.html\">words</a></p></body>", window.Text);
    });

    [Fact]
    public void RemoveLinkTakesTheLinkAway() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some <a href=\"x.html\">words</a></p></body>");
        var point = At(window, "words", 2);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);

        Run(window, TextKeys.ItemRemoveLink);
        WaitForDrawing(window);

        Assert.Equal("<body><p>Some words</p></body>", window.Text);

        Run(window, TextKeys.ItemRemoveLink);

        Assert.Equal(Words.Get(TextKeys.FormatNoLink), window.StatusText);
    });

    [Fact]
    public void FormattingWorksOnTheCodesSelectionToo() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some words</p></body>";
        var window = Drawing(page);
        window.View = PageView.Code;
        window.Editor.Select(page.IndexOf("words", StringComparison.Ordinal), 5);

        Run(window, TextKeys.ItemStrong);
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.Equal("<body><p>Some <strong>words</strong></p></body>", window.Text);
    });
}
