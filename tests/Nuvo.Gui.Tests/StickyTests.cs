using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>A header that sticks to the top of the design, below the tabs, and what's under it.</summary>
public sealed class StickyTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private const float HeaderHeight = 40;

    private static readonly string Page =
        "<header>Menu</header>" + string.Concat(Enumerable.Range(0, 100).Select(line => $"\n<p>Line {line:00}</p>"));

    private static (MainWindow Window, FakeRenderer Renderer) Drawing()
    {
        FakeRenderer renderer = new();
        MainWindow window = new(PageStructure.Read, async request => Stick(request, await renderer.RenderAsync(request))) { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = Page;
        TestApp.RunUntil(() => window.StructureIsCurrent && window.Design.Drawn?.Tree.Structure == window.Structure, Limit);
        window.UpdateLayout();
        return (window, renderer);
    }

    // The stand-in's answer with the header drawn last, where pgmk would stick it.
    private static RenderReply Stick(RenderRequest request, RenderReply reply)
    {
        if (reply.Map is not { } map || map.Pieces.Count < 2)
            return reply;
        var header = request.Nodes.ToList().FindIndex(node => node.Name == "header");
        var box = map.Boxes.First(box => box.Node == header);
        var piece = map.Pieces.First(piece => request.Nodes[piece.Node].Parent == header);
        var y = Math.Max(box.Y, request.Top + request.CoveredTop);
        // The stand-in leaves out what's out of the picture; a stuck header's text never is.
        var stuck = piece with { Y = y, Advances = [.. Enumerable.Repeat(FakeRenderer.CharacterWidth, piece.End)] };
        return new RenderReply(map with
        {
            Boxes = [.. map.Boxes.Where(other => other != box), box with { Y = y, Height = HeaderHeight }],
            Pieces = [.. map.Pieces.Where(other => other != piece), stuck],
            Layers =
            [
                new MapLayer([0, map.Boxes.Count - 1], [0, map.Pieces.Count - 1]),
                new MapLayer([map.Boxes.Count - 1, map.Boxes.Count], [map.Pieces.Count - 1, map.Pieces.Count], new MapSticky(box.Y, 0)),
            ],
        }, null);
    }

    private static void ScrollTo(MainWindow window, FakeRenderer renderer, double value)
    {
        window.Design.ScrollBar.Value = value;
        TestApp.RunUntil(() => renderer.Requests[^1].Top == (float)Math.Max(0, value), Limit);
        window.UpdateLayout();
    }

    private static void Click(MainWindow window, double x, double y)
    {
        var point = window.Design.TranslatePoint(new Point(x, y), window) ?? throw new InvalidOperationException("The design view isn't in the window.");
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    // How far below the tabs the line the caret is on is drawn.
    private static double BelowTheTabs(MainWindow window) =>
        (window.Design.Drawn?.CaretAt(window.Editor.CaretOffset)?.Y ?? -1) - window.Design.ScrollBar.Value - Tokens.TabInset;

    [Fact]
    public void TheRequestSaysHowMuchTheTabsCover() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing();
        // The page starts scrolled clear of them.
        Assert.Equal((0f, 0f), (renderer.Requests[^1].Top, renderer.Requests[^1].CoveredTop));

        window.Design.ScrollBar.Value = -20;
        TestApp.RunUntil(() => renderer.Requests[^1].CoveredTop > 0, Limit);
        Assert.Equal((0f, (float)Tokens.TabInset - 20), (renderer.Requests[^1].Top, renderer.Requests[^1].CoveredTop));

        ScrollTo(window, renderer, 300);
        Assert.Equal((float)Tokens.TabInset, renderer.Requests[^1].CoveredTop);
        window.Close();
    });

    [Fact]
    public void AClickOnTheStuckHeaderGoesToItNotTheTextUnderIt() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing();
        ScrollTo(window, renderer, 300);

        Click(window, 20, Tokens.TabInset + 10);
        Assert.InRange(window.Editor.CaretOffset, Page.IndexOf("Menu", StringComparison.Ordinal), Page.IndexOf("</header>", StringComparison.Ordinal));

        // Its lower half has no text, so it's the header that's chosen.
        Click(window, 500, Tokens.TabInset + HeaderHeight - 5);
        Assert.Equal("header", window.Design.Chosen is { } chosen ? window.Structure.Elements[chosen].Name : null);
        window.Close();
    });

    [Fact]
    public void UpGoesToTheLineUnderTheHeaderAndScrollsItClear() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing();
        ScrollTo(window, renderer, 300);
        // The first line wholly below the header, then past it to ones under it.
        Click(window, 12, Tokens.TabInset + HeaderHeight + 35);
        var before = window.Editor.Document.GetLineByOffset(window.Editor.CaretOffset).LineNumber;

        for (var press = 1; press <= 5; press++)
        {
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            window.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            TestApp.RunUntil(() => window.Editor.Document.GetLineByOffset(window.Editor.CaretOffset).LineNumber == before - press
                && window.Design.CaretBox.IsVisible, Limit);
            Assert.Equal(before - press, window.Editor.Document.GetLineByOffset(window.Editor.CaretOffset).LineNumber);
            Assert.True(BelowTheTabs(window) >= HeaderHeight);
        }

        window.Close();
    });

    [Fact]
    public void AChosenElementIsScrolledClearOfTheHeader() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing();
        ScrollTo(window, renderer, 2000);

        var index = window.Structure.Elements.Select((element, index) => (element, index)).Where(pair => pair.element.Name == "p").ElementAt(20).index;
        window.Choose(index);
        TestApp.RunUntil(() => window.Design.ScrollBar.Value < 2000, Limit);

        var top = (window.Design.Drawn?.AreaOf(index)?.Y ?? -1) - window.Design.ScrollBar.Value - Tokens.TabInset;
        Assert.InRange(top, HeaderHeight, HeaderHeight + 40);
        window.Close();
    });

    [Fact]
    public void ACaretUnderTheHeaderIsntDrawnOverIt() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing();
        ScrollTo(window, renderer, 300);
        Click(window, 12, Tokens.TabInset + HeaderHeight + 35);
        Assert.True(window.Design.CaretBox.IsVisible);

        ScrollTo(window, renderer, 350);
        TestApp.RunUntil(() => !window.Design.CaretBox.IsVisible, Limit);
        Assert.False(window.Design.CaretBox.IsVisible);
        window.Close();
    });
}
