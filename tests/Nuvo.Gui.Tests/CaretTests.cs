using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>
/// The caret in the design view, which is the editor's: placed by a click, a drag, or a key, and drawn where the
/// stand-in renderer put the text; and the tag selector, which shows where it is.
/// </summary>
public sealed class CaretTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static MainWindow Drawing(string text, Func<RenderRequest, Task<RenderReply>>? render = null)
    {
        MainWindow window = new(PageStructure.Read, render ?? new FakeRenderer().RenderAsync) { Width = 1100, Height = 720 };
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

    // The run of text that reads exactly so, and where it is in the page's text.
    private static (MapPiece Piece, int Start) Run(MainWindow window, string text)
    {
        var drawn = window.Design.Drawn ?? throw new InvalidOperationException("Nothing is drawn.");
        var piece = drawn.Map.Pieces.First(piece => drawn.Tree.TextOf(piece.Node)?.Text == text);
        return (piece, drawn.Tree.TextOf(piece.Node)?.Start ?? -1);
    }

    // A point in the window just after the character before boundary `index` of the run that reads `text`: short of
    // the next character's middle, so a click there places the caret at that boundary.
    private static Point At(MainWindow window, string text, int index)
    {
        var (piece, _) = Run(window, text);
        var inPage = new Point(piece.X + index * FakeRenderer.CharacterWidth + 2, piece.Y + piece.Height / 2 - window.Design.ScrollBar.Value);
        return window.Design.TranslatePoint(inPage, window) ?? throw new InvalidOperationException("The design view isn't in the window.");
    }

    private static void Click(MainWindow window, Point point, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.MouseDown(point, MouseButton.Left, modifiers);
        window.MouseUp(point, MouseButton.Left, modifiers);
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        window.UpdateLayout();
    }

    private static string[] Tags(MainWindow window) => [.. window.TagPath.Children.OfType<Button>().Select(tag => tag.Content as string ?? "")];

    private static string? ChosenTag(MainWindow window) =>
        window.TagPath.Children.OfType<Button>().SingleOrDefault(tag => tag.Classes.Contains("chosen"))?.Content as string;

    [Fact]
    public void ClickingTextPlacesTheCaretThere() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some <b>bold</b> words</p></body>";
        var window = Drawing(page);

        Click(window, At(window, "bold", 2));
        window.UpdateLayout();

        Assert.Equal(page.IndexOf("bold", StringComparison.Ordinal) + 2, window.Editor.CaretOffset);
        Assert.Equal(0, window.Editor.SelectionLength);
        Assert.Equal("b", window.Inspector.Element?.Name);
        // The caret is drawn at the boundary, while the view has the keyboard.
        var caret = window.Design.CaretBox;
        Assert.True(window.Design.IsFocused);
        Assert.True(caret.IsVisible);
        var (piece, _) = Run(window, "bold");
        Assert.Equal(piece.X + 2 * FakeRenderer.CharacterWidth, Canvas.GetLeft(caret) + caret.Width / 2, 0.01);
        Assert.Equal(page, window.Text);
    });

    [Fact]
    public void TheCaretFollowsTheEditor() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some <b>bold</b> words</p></body>";
        var window = Drawing(page);
        Click(window, At(window, "bold", 0));

        window.Editor.CaretOffset = page.IndexOf("Some", StringComparison.Ordinal) + 3;
        window.UpdateLayout();

        var (piece, _) = Run(window, "Some ");
        Assert.Equal(piece.X + 3 * FakeRenderer.CharacterWidth, Canvas.GetLeft(window.Design.CaretBox) + window.Design.CaretBox.Width / 2, 0.01);
        Assert.Equal("p", window.Inspector.Element?.Name);
    });

    [Fact]
    public void DraggingSelectsAcrossTags() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some <b>bold</b> words</p></body>";
        var window = Drawing(page);

        var from = At(window, "Some ", 1);
        var to = At(window, " words", 3);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(At(window, "bold", 2));
        window.MouseMove(to);
        window.MouseUp(to, MouseButton.Left);
        window.UpdateLayout();

        Assert.Equal("ome <b>bold</b> wo", window.Editor.SelectedText);
        // The caret is where the drag ended.
        Assert.Equal(page.IndexOf(" words", StringComparison.Ordinal) + 3, window.Editor.CaretOffset);
        // A rectangle on each of the three lines the stand-in draws.
        Assert.Equal(3, window.Design.SelectionRectangles.Count());
        Assert.Equal(page, window.Text);
    });

    [Fact]
    public void ShiftClickingExtendsTheSelection() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some <b>bold</b> words</p></body>");

        Click(window, At(window, "Some ", 0));
        Click(window, At(window, "bold", 4), RawInputModifiers.Shift);

        Assert.Equal("Some <b>bold", window.Editor.SelectedText);
        // The element that holds the whole selection is chosen, not the one the caret is in.
        Assert.Equal("p", window.Inspector.Element?.Name);
    });

    [Fact]
    public void ArrowsHomeAndEndMoveTheCaret() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some <b>bold</b> words</p></body>";
        var window = Drawing(page);
        var bold = page.IndexOf("bold", StringComparison.Ordinal);
        Click(window, At(window, "bold", 1));

        Press(window, Key.Right, PhysicalKey.ArrowRight);
        Assert.Equal(bold + 2, window.Editor.CaretOffset);

        Press(window, Key.Left, PhysicalKey.ArrowLeft);
        Press(window, Key.Left, PhysicalKey.ArrowLeft);
        Assert.Equal(bold, window.Editor.CaretOffset);
        // Past <b>, to the end of the text before it.
        Press(window, Key.Left, PhysicalKey.ArrowLeft);
        Assert.Equal(page.IndexOf("<b>", StringComparison.Ordinal), window.Editor.CaretOffset);

        Press(window, Key.End, PhysicalKey.End);
        Assert.Equal(page.IndexOf("<b>", StringComparison.Ordinal), window.Editor.CaretOffset);
        Press(window, Key.Home, PhysicalKey.Home);
        Assert.Equal(page.IndexOf("Some", StringComparison.Ordinal), window.Editor.CaretOffset);

        // Each run is a line of the stand-in's own; Down keeps the column.
        Press(window, Key.Right, PhysicalKey.ArrowRight);
        Press(window, Key.Down, PhysicalKey.ArrowDown);
        Assert.Equal(bold + 1, window.Editor.CaretOffset);
        Press(window, Key.Up, PhysicalKey.ArrowUp);
        Assert.Equal(page.IndexOf("Some", StringComparison.Ordinal) + 1, window.Editor.CaretOffset);
        Assert.Equal(page, window.Text);
    });

    [Fact]
    public void ShiftWithAnArrowSelectsAndAnArrowAloneEndsTheSelection() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some <b>bold</b> words</p></body>";
        var window = Drawing(page);
        Click(window, At(window, "bold", 0));

        Press(window, Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Press(window, Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Assert.Equal("bo", window.Editor.SelectedText);

        Press(window, Key.Left, PhysicalKey.ArrowLeft);
        Assert.Equal(0, window.Editor.SelectionLength);
        Assert.Equal(page.IndexOf("bold", StringComparison.Ordinal), window.Editor.CaretOffset);
    });

    [Fact]
    public void DownToALineOutOfSightScrollsToIt() => TestApp.Run(() =>
    {
        const string page = "<body><p>top</p><div style=\"height:3000px\"></div><p>far down</p></body>";
        var window = Drawing(page);
        Click(window, At(window, "top", 1));

        Press(window, Key.Down, PhysicalKey.ArrowDown);
        TestApp.RunUntil(() => window.Editor.CaretOffset != page.IndexOf("top", StringComparison.Ordinal) + 1, Limit);
        window.UpdateLayout();

        Assert.Equal(page.IndexOf("far down", StringComparison.Ordinal) + 1, window.Editor.CaretOffset);
        Assert.True(window.Design.ScrollBar.Value > 0);
        Assert.True(window.Design.CaretBox.IsVisible);
    });

    [Fact]
    public void AClickOnAnOlderDrawingPlacesNothing() => TestApp.Run(() =>
    {
        var window = TestApp.WithTypingPause(() => Drawing("<body><p>Some <b>bold</b> words</p></body>"));
        var point = At(window, "bold", 2);

        // Typed, and not read again yet: the drawing's places are the old text's.
        window.Editor.Document.Insert(0, "<!-- x -->");
        var before = window.Editor.CaretOffset;
        Click(window, point);

        Assert.Equal(before, window.Editor.CaretOffset);
        Assert.False(window.Design.CaretBox.IsVisible);
    });

    [Fact]
    public void AClickOnAnImageChoosesIt() => TestApp.Run(() =>
    {
        // The image is drawn over the text's line, as an inline image is in the line it's in.
        FakeRenderer renderer = new();
        async Task<RenderReply> WithImageOverText(RenderRequest request)
        {
            var reply = await renderer.RenderAsync(request);
            if (reply.Map is not { } map)
                return reply;
            var image = request.Nodes.Select((node, index) => (node, index)).First(pair => pair.node.Name == "img").index;
            var line = map.Pieces[0];
            return reply with { Map = map with { Boxes = [.. map.Boxes, new MapBox(image, line.X, line.Y, 16, line.Height)] } };
        }

        var window = Drawing("<body><p>Some <img src=\"a.png\"> words</p></body>", WithImageOverText);

        Click(window, At(window, "Some ", 1));

        Assert.Equal("img", window.Inspector.Element?.Name);
        Assert.Equal("<img src=\"a.png\">", window.Editor.SelectedText);
    });

    [Fact]
    public void TheTagSelectorShowsWhereTheCaretIs() => TestApp.Run(() =>
    {
        var window = Drawing("<body><div id=\"main\"><p class=\"note wide\">Some <b>bold</b></p></div></body>");

        Click(window, At(window, "bold", 1));

        Assert.Equal(["<body>", "<div#main>", "<p.note.wide>", "<b>"], Tags(window));
        Assert.Equal("<b>", ChosenTag(window));

        Click(window, At(window, "Some ", 1));

        Assert.Equal(["<body>", "<div#main>", "<p.note.wide>"], Tags(window));
    });

    [Fact]
    public void ATagChoosesItsElementAndKeepsTheTagsInsideIt() => TestApp.Run(() =>
    {
        const string page = "<body><p>Some <b>bold</b></p></body>";
        var window = Drawing(page);
        Click(window, At(window, "bold", 1));

        var paragraph = window.TagPath.Children.OfType<Button>().First(tag => tag.Content as string == "<p>");
        paragraph.Command?.Execute(null);
        paragraph.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();

        Assert.Equal("p", window.Inspector.Element?.Name);
        Assert.Equal("<p>Some <b>bold</b></p>", window.Editor.SelectedText);
        Assert.Equal(["<body>", "<p>", "<b>"], Tags(window));
        Assert.Equal("<p>", ChosenTag(window));
        // The chosen element's text is shown selected in the design.
        Assert.Equal(2, window.Design.SelectionRectangles.Count());
        Assert.Equal(page, window.Text);
    });

    [Fact]
    public void NothingChosenShowsNoTags() => TestApp.Run(() =>
    {
        var window = Drawing("<body><p>Some</p></body>");
        Click(window, At(window, "Some", 1));

        window.Choose(null);

        Assert.Empty(Tags(window));
    });

    [Fact]
    public void ShowingTheCodeScrollsToTheCaret() => TestApp.Run(() =>
    {
        var lines = string.Concat(Enumerable.Range(0, 300).Select(line => $"<p>Line {line}</p>\n"));
        var window = Drawing($"<body>\n{lines}</body>");

        // Moved while the code is hidden, as a click or typing in the design moves it.
        window.Editor.CaretOffset = window.Text.IndexOf("Line 280", StringComparison.Ordinal);
        window.View = PageView.Split;
        TestApp.RunUntil(() => window.Editor.TextArea.TextView.VerticalOffset > 0, Limit);

        var view = window.Editor.TextArea.TextView;
        var line = window.Editor.Document.GetLineByOffset(window.Editor.CaretOffset).LineNumber;
        Assert.InRange((line - 1) * view.DefaultLineHeight, view.VerticalOffset, view.VerticalOffset + view.Bounds.Height);
    });

    [Fact]
    public void ATagIsLabelledWithItsIdAndClasses()
    {
        static string Label(string html) => MainWindow.TagLabel(PageStructure.Read(html).Elements[0]);

        Assert.Equal("<div#main.a.b>", Label("<div id=\"main\" class=\" a  b \">"));
        Assert.Equal("<p>", Label("<p id=\"\" class=\"\">"));
        // An id with a space in it isn't one CSS could select.
        Assert.Equal("<p>", Label("<p id=\"two words\">"));
    }
}
