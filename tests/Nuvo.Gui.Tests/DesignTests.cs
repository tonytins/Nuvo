using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>
/// The design view: the page drawn by pgmk, here a stand-in, clicked to choose an element, and a renderer
/// that's missing or fails said so without losing the window.
/// </summary>
public sealed class DesignTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A shown window, in Design view, once the page is read and drawn, with its own stand-in renderer.
    private static (MainWindow Window, FakeRenderer Renderer) Drawing(string text)
    {
        FakeRenderer renderer = new();
        MainWindow window = new(PageStructure.Read, renderer.RenderAsync) { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = text;
        WaitForDrawing(window);
        return (window, renderer);
    }

    private static void WaitForDrawing(MainWindow window)
    {
        TestApp.RunUntil(() => window.StructureIsCurrent && window.Design.Shown == window.Structure
            && (window.Design.Drawn?.Tree.Structure == window.Structure || window.Design.Message is not null), Limit);
        window.UpdateLayout();
    }

    private static int IndexOf(MainWindow window, string name) =>
        window.Structure.Elements.Select((element, index) => (element, index)).First(pair => pair.element.Name == name).index;

    // Where an element is drawn, in the window's coordinates.
    private static Rect Drawn(MainWindow window, string name)
    {
        var design = window.Design;
        var inDesign = design.DrawnRectangle(IndexOf(window, name)) ?? throw new InvalidOperationException($"<{name}> isn't drawn.");
        var origin = design.TranslatePoint(default, window) ?? throw new InvalidOperationException("The design view isn't in the window.");
        return inDesign.Translate(origin);
    }

    private static void Click(MainWindow window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    [Fact]
    public void ThePageIsDrawnFromItsTree() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing("<body><h1>Hi</h1><p>Some <b>bold</b> words</p></body>");

        Assert.NotNull(window.Design.Picture.Source);
        Assert.Null(window.Design.Message);
        var request = renderer.Requests[^1];
        Assert.Same(window.Design.Drawn?.Tree.Nodes, request.Nodes);
        // As wide and tall as the view, from its top.
        Assert.Equal(Math.Floor(window.Design.Bounds.Width - window.Design.ScrollBar.Bounds.Width), request.Width);
        Assert.Equal(0, request.Top);
        Assert.Equal("<body><h1>Hi</h1><p>Some <b>bold</b> words</p></body>", window.Text);
    });

    [Fact]
    public void ClickingAnElementChoosesIt() => TestApp.Run(() =>
    {
        var (window, _) = Drawing("<body><h1>Hi</h1><p>Some <b>bold words</b> here, and <a href=\"x.html\">a link</a>.</p></body>");

        Click(window, Drawn(window, "b").Center);

        Assert.Equal(IndexOf(window, "b"), window.Chosen);
        Assert.Equal("<b>bold words</b>", window.Editor.SelectedText);
        Assert.Equal("b", window.Inspector.Element?.Name);

        Click(window, Drawn(window, "a").Center);

        Assert.Equal("a", window.Inspector.Element?.Name);
        Assert.Equal("<body><h1>Hi</h1><p>Some <b>bold words</b> here, and <a href=\"x.html\">a link</a>.</p></body>", window.Text);
    });

    [Fact]
    public void ScrollingAsksForThePartThatShowsAndClicksFollowIt() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing("<body><div style=\"height:3000px\">tall</div><p>Far <b>down</b></p></body>");
        var bar = window.Design.ScrollBar;

        Assert.True(bar.IsEnabled);
        bar.Value = bar.Maximum;
        window.UpdateLayout();

        Assert.Equal((float)bar.Maximum, renderer.Requests[^1].Top);
        Click(window, Drawn(window, "b").Center);
        Assert.Equal("b", window.Inspector.Element?.Name);
    });

    [Fact]
    public void TheWheelScrollsThePage() => TestApp.Run(() =>
    {
        var (window, _) = Drawing("<body><div style=\"height:3000px\">tall</div></body>");
        var inside = window.Design.TranslatePoint(new Point(100, 100), window) ?? default;

        window.MouseWheel(inside, new Vector(0, -1));

        Assert.True(window.Design.ScrollBar.Value > 0);
    });

    [Fact]
    public void ThePageStartsClearOfTheTabsThatFloatOverIt() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing("<body><p>first</p><div style=\"height:3000px\"></div></body>");
        var track = window.PageTabs.Child!;
        var tabsEnd = track.TranslatePoint(new Point(0, track.Bounds.Height), window)!.Value.Y;

        Assert.True(Drawn(window, "p").Top >= tabsEnd);
        // pgmk isn't asked for what's above the page.
        Assert.All(renderer.Requests, request => Assert.True(request.Top >= 0));

        // Scrolled, the page goes on under them, up to the bar.
        window.Design.ScrollBar.Value = 10;
        Assert.True(Drawn(window, "p").Top < tabsEnd);
        Assert.Equal(window.TitleBar.Bounds.Height, window.Design.TranslatePoint(default, window)!.Value.Y);

        // Chosen from elsewhere, an element under the tabs is brought clear of them.
        window.Design.Choose(IndexOf(window, "p"), window.Structure, bringIntoView: true);
        Assert.True(Drawn(window, "p").Top >= tabsEnd);
    });

    [Fact]
    public void AClickBesideTheTabsReachesThePage() => TestApp.Run(() =>
    {
        var (window, _) = Drawing("<body><img alt=\"\" style=\"height:3000px\"></body>");
        window.Design.ScrollBar.Value = 100;
        var track = window.PageTabs.Child!;
        var beside = track.TranslatePoint(new Point(track.Bounds.Width + 20, track.Bounds.Height / 2), window)!.Value;

        Click(window, beside);

        Assert.Equal("img", window.Inspector.Element?.Name);
    });

    [Fact]
    public void AloneTheCodeStartsBelowTheTabs() => TestApp.Run(() =>
    {
        var (window, _) = Drawing("<body><p>first</p></body>");
        window.View = PageView.Code;
        Assert.Equal(Tokens.TabInset, window.Editor.Margin.Top);
        // In Split the design is the one under them.
        window.View = PageView.Split;
        Assert.Equal(0, window.Editor.Margin.Top);
    });

    [Fact]
    public void TheChosenElementIsOutlined() => TestApp.Run(() =>
    {
        var (window, _) = Drawing("<body><h1>Hi</h1><p>Some <b>bold</b> words</p></body>");

        window.Choose(IndexOf(window, "h1"));
        window.UpdateLayout();

        var box = window.Design.ChosenBox;
        Assert.True(box.IsVisible);
        var outlined = new Rect(box.TranslatePoint(default, window) ?? default, box.Bounds.Size);
        Assert.True(outlined.Contains(Drawn(window, "h1")));

        window.Choose(null);

        Assert.False(box.IsVisible);
    });

    [Fact]
    public void ChoosingAnElementOutOfSightScrollsToIt() => TestApp.Run(() =>
    {
        var (window, _) = Drawing("<body><div style=\"height:3000px\">tall</div><p>Far <b>down</b></p></body>");

        window.Choose(IndexOf(window, "b"));
        window.UpdateLayout();

        var drawn = Drawn(window, "b");
        var view = new Rect(window.Design.TranslatePoint(default, window) ?? default, window.Design.Bounds.Size);
        Assert.True(view.Contains(drawn.Center));
    });

    [Fact]
    public void TheCodeViewDoesntDrawUntilTheDesignIsShown() => TestApp.Run(() =>
    {
        FakeRenderer renderer = new();
        MainWindow window = new(PageStructure.Read, renderer.RenderAsync) { View = PageView.Code };
        window.Show();
        window.Editor.Text = "<p>x</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.NotEqual(window.Structure, window.Design.Shown);
        Assert.Empty(renderer.Requests);

        window.View = PageView.Split;
        WaitForDrawing(window);

        Assert.Equal(window.Structure, window.Design.Drawn?.Tree.Structure);
    });

    [Fact]
    public void StylesheetsAndImagesBesideThePageAreSent() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        folder.File("site.css", "#box { height: 321px; }");
        var image = folder.File("picture.png", [1, 2, 3]);
        var page = folder.File("page.html",
            "<html><head><link rel=\"stylesheet\" href=\"site.css\"></head><body><img src=\"picture.png\"></body></html>");
        FakeRenderer renderer = new();
        MainWindow window = new(PageStructure.Read, renderer.RenderAsync) { Width = 1100, Height = 720 };
        window.Show();

        Assert.True(await window.OpenAsync(page));
        WaitForDrawing(window);

        var request = renderer.Requests[^1];
        Assert.Equal(["#box { height: 321px; }"], request.Stylesheets?.Values ?? []);
        Assert.Equal([image], request.Images?.Values ?? []);
    });

    [Fact]
    public void NothingIsSentFromTheWeb() => TestApp.Run(() =>
    {
        var (_, renderer) = Drawing("<html><head><link rel=\"stylesheet\" href=\"http://example.com/a.css\"></head>" +
            "<body><img src=\"https://example.com/a.png\"><iframe src=\"http://example.com/frame\"></iframe></body></html>");

        Assert.Null(renderer.Requests[^1].Stylesheets);
        Assert.Null(renderer.Requests[^1].Images);
    });

    [Fact]
    public void WithoutARendererTheViewSaysWhereToPutIt() => TestApp.Run(() =>
    {
        MainWindow window = new(PageStructure.Read, render: null) { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = "<p>x</p>";
        WaitForDrawing(window);

        Assert.Equal(Words.Get(TextKeys.DesignNoRenderer, RendererLocation.Variable), window.Design.Message);
        Assert.Null(window.Design.Drawn);
    });

    [Fact]
    public void ARendererThatCantStartSaysWhy() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing("<p>one</p>");

        renderer.FailNext = new RendererException(RendererProblem.CantStart, "it isn't a program");
        window.Editor.Text = "<p>two</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent && renderer.FailNext is null, Limit);

        Assert.Equal(Words.Get(TextKeys.DesignCantStart, "it isn't a program"), window.Design.Message);
        Assert.Null(window.Design.Drawn);
    });

    [Fact]
    public void ARendererThatStopsIsReportedAndDrawsTheNextChange() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing("<p>one</p>");
        var before = window.Design.Drawn;

        renderer.FailNext = new RendererException(RendererProblem.Lost) { Said = "Segmentation fault\nlayout ran out" };
        window.Editor.Text = "<p>two</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent && renderer.FailNext is null, Limit);

        Assert.Equal(Words.Get(TextKeys.StatusRendererStoppedSaying, "layout ran out"), window.StatusText);
        // The last picture stays until there's a new one.
        Assert.Same(before, window.Design.Drawn);

        window.Editor.Text = "<p>three</p>";
        WaitForDrawing(window);

        Assert.Equal(window.Structure, window.Design.Drawn?.Tree.Structure);
    });

    [Fact]
    public void ARendererThatTakesTooLongIsReported() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing("<p>one</p>");

        renderer.FailNext = new RendererException(RendererProblem.TimedOut);
        window.Editor.Text = "<p>two</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent && renderer.FailNext is null, Limit);

        Assert.Equal(Words.Get(TextKeys.StatusRendererTimedOut, Renderer.Timeout.TotalSeconds), window.StatusText);
    });

    [Fact]
    public void APageTheRendererRefusesIsReported() => TestApp.Run(() =>
    {
        var (window, renderer) = Drawing("<p>one</p>");

        renderer.RefuseNext = "it has too many nodes";
        window.Editor.Text = "<p>two</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent && renderer.RefuseNext is null, Limit);

        Assert.Equal(Words.Get(TextKeys.StatusDesignFailed, "it has too many nodes"), window.StatusText);
    });
}
