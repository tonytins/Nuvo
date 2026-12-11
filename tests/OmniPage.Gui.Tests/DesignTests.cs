using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using OmniPage.Core.Design;
using OmniPage.Core.Structure;
using OmniPage.Gui.Design;

namespace OmniPage.Gui.Tests;

/// <summary>The design view: the page drawn, clicked to choose an element, and never anything it can't draw safely.</summary>
public sealed class DesignTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A shown window, in Design view, once the page is read and drawn.
    private static MainWindow Drawing(string text)
    {
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = text;
        WaitForDrawing(window);
        return window;
    }

    private static void WaitForDrawing(MainWindow window)
    {
        TestApp.RunUntil(() => window.StructureIsCurrent && window.Design.Shown == window.Structure
            && (window.Design.Copy?.Structure == window.Structure || window.Design.Message is not null), Limit);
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
    public void ThePageIsDrawnFromItsCopy() => TestApp.Run(() =>
    {
        var window = Drawing("<body><h1>Hi</h1><p>Some <b>bold</b> words</p></body>");

        Assert.NotNull(window.Design.Copy);
        Assert.Equal(window.Design.Copy.Html, window.Design.Html.Text);
        Assert.Null(window.Design.Message);
        // The copy is only drawn; the page's text is as it was.
        Assert.DoesNotContain(DesignCopy.IdPrefix, window.Text, StringComparison.Ordinal);
    });

    [Fact]
    public void ClickingAnElementChoosesIt() => TestApp.Run(() =>
    {
        var window = Drawing("<body><h1>Hi</h1><p>Some <b>bold words</b> here, and <a href=\"x.html\">a link</a>.</p></body>");

        Click(window, Drawn(window, "b").Center);

        Assert.Equal(IndexOf(window, "b"), window.Outline.SelectedIndex);
        Assert.Equal("<b>bold words</b>", window.Editor.SelectedText);
        Assert.Equal("b", window.Inspector.Element?.Name);

        Click(window, Drawn(window, "a").Center);

        Assert.Equal("a", window.Inspector.Element?.Name);
        Assert.Equal("<body><h1>Hi</h1><p>Some <b>bold words</b> here, and <a href=\"x.html\">a link</a>.</p></body>", window.Text);
    });

    [Fact]
    public void ClickingWorksOnAScrolledPage() => TestApp.Run(() =>
    {
        var window = Drawing("<body><div style=\"height:3000px\">tall</div><p>Far <b>down</b></p></body>");
        var bar = window.Design.Html.GetVisualChildren().OfType<ScrollBar>().First(found => found.Orientation == Avalonia.Layout.Orientation.Vertical);

        bar.Value = bar.Maximum;
        window.UpdateLayout();
        Click(window, Drawn(window, "b").Center);

        Assert.True(bar.Value > 0);
        Assert.Equal("b", window.Inspector.Element?.Name);
    });

    [Fact]
    public void TheChosenElementIsOutlined() => TestApp.Run(() =>
    {
        var window = Drawing("<body><h1>Hi</h1><p>Some <b>bold</b> words</p></body>");

        window.Outline.SelectedIndex = IndexOf(window, "h1");
        window.UpdateLayout();

        var box = window.Design.ChosenBox;
        Assert.True(box.IsVisible);
        var outlined = new Rect(box.TranslatePoint(default, window) ?? default, box.Bounds.Size);
        Assert.True(outlined.Contains(Drawn(window, "h1")));

        window.Outline.SelectedIndex = -1;

        Assert.False(box.IsVisible);
    });

    [Fact]
    public void ChoosingAnElementOutOfSightScrollsToIt() => TestApp.Run(() =>
    {
        var window = Drawing("<body><div style=\"height:3000px\">tall</div><p>Far <b>down</b></p></body>");

        window.Outline.SelectedIndex = IndexOf(window, "b");
        window.UpdateLayout();

        var drawn = Drawn(window, "b");
        var view = new Rect(window.Design.TranslatePoint(default, window) ?? default, window.Design.Bounds.Size);
        Assert.True(view.Contains(drawn.Center));
    });

    [Fact]
    public void APageTooDeepToDrawSaysSo() => TestApp.Run(() =>
    {
        var depth = DesignView.MaximumNesting + 10;
        var window = Drawing(string.Concat(Enumerable.Repeat("<div>x", depth)));

        Assert.Null(window.Design.Copy);
        Assert.Equal(Words.Get(TextKeys.DesignTooDeep, depth, DesignView.MaximumNesting), window.Design.Message);
        Assert.False(window.Design.Html.IsVisible);
    });

    [Fact]
    public void APageTooLongToDrawSaysSo() => TestApp.Run(() =>
    {
        var window = Drawing("<p>" + new string('x', DesignView.MaximumLength) + "</p>");

        Assert.Null(window.Design.Copy);
        Assert.Equal(Words.Get(TextKeys.DesignTooLarge, DesignView.MaximumLength.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)), window.Design.Message);
    });

    [Fact]
    public void APageThatShrinksIsDrawnAgain() => TestApp.Run(() =>
    {
        var window = Drawing(string.Concat(Enumerable.Repeat("<div>x", DesignView.MaximumNesting + 10)));

        window.Editor.Text = "<p>fine</p>";
        WaitForDrawing(window);

        Assert.Null(window.Design.Message);
        Assert.NotNull(window.Design.Copy);
        Assert.True(window.Design.Html.IsVisible);
    });

    [Fact]
    public void TheCodeViewDoesntDrawUntilTheDesignIsShown() => TestApp.Run(() =>
    {
        MainWindow window = new() { View = PageView.Code };
        window.Show();
        window.Editor.Text = "<p>x</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Assert.NotEqual(window.Structure, window.Design.Shown);

        window.View = PageView.Split;
        WaitForDrawing(window);

        Assert.Equal(window.Structure, window.Design.Copy?.Structure);
    });

    [Fact]
    public void AStylesheetBesideThePageIsUsed() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "site.css"), "#box { height: 321px; }");
        var page = Path.Combine(folder.Path, "page.html");
        await File.WriteAllTextAsync(page, "<html><head><link rel=\"stylesheet\" href=\"site.css\"></head><body><div id=\"box\">x</div></body></html>");
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();

        Assert.True(await window.OpenAsync(page));
        WaitForDrawing(window);

        Assert.Equal(321, Drawn(window, "div").Height, precision: 0);
    });

    [Fact]
    public void AnImageBesideThePageIsDrawn() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        using (var image = new WriteableBitmap(new PixelSize(37, 23), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
            image.Save(Path.Combine(folder.Path, "picture.png"), new PngBitmapEncoderOptions());
        var page = Path.Combine(folder.Path, "page.html");
        await File.WriteAllTextAsync(page, "<body><img src=\"picture.png\"></body>");
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();

        Assert.True(await window.OpenAsync(page));
        WaitForDrawing(window);
        TestApp.RunUntil(() =>
        {
            window.UpdateLayout();
            return Math.Abs(Drawn(window, "img").Width - 37) < 0.5;
        }, Limit);

        Assert.Equal(23, Drawn(window, "img").Height, precision: 0);
    });

    [Fact]
    public void NothingIsFetchedFromTheWeb() => TestApp.Run(() =>
    {
        // A server on this computer stands in for the web: the page asks it for a frame, an image, a stylesheet,
        // and a background, and it should hear nothing.
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var web = $"http://127.0.0.1:{((System.Net.IPEndPoint)listener.LocalEndpoint).Port}";
            Drawing($"<html><head><link rel=\"stylesheet\" href=\"{web}/a.css\"></head><body>" +
                $"<iframe src=\"{web}/frame\" width=200 height=100></iframe><img src=\"{web}/a.png\">" +
                $"<div style=\"background-image: url({web}/b.png); height: 20px\">x</div></body></html>");
            Assert.Throws<TimeoutException>(() => TestApp.RunUntil(listener.Pending, TimeSpan.FromSeconds(2)));

            Assert.False(listener.Pending());
        }
        finally
        {
            listener.Stop();
        }
    });

    [Fact]
    public void TheHitTestFindsTheInnermostElement() => TestApp.Run(() =>
    {
        // html(0) > head(1), body(2) > div(3) > b(4); body > p(5), drawn over the div.
        var structure = PageStructure.Read("<html><head></head><body><div><b>x</b></div><p>y</p></body></html>");
        Rect?[] rectangles =
        [
            new Rect(0, 0, 100, 100), null, new Rect(0, 0, 100, 100),
            new Rect(0, 0, 100, 50), new Rect(10, 10, 20, 10), new Rect(0, 40, 100, 20),
        ];
        Rect? RectangleOf(int index) => rectangles[index];

        Assert.Equal(4, DesignHitTest.Find(structure, RectangleOf, new Point(15, 15)));
        Assert.Equal(3, DesignHitTest.Find(structure, RectangleOf, new Point(80, 20)));
        Assert.Equal(5, DesignHitTest.Find(structure, RectangleOf, new Point(80, 45)));
        Assert.Equal(2, DesignHitTest.Find(structure, RectangleOf, new Point(80, 80)));
        Assert.Null(DesignHitTest.Find(structure, RectangleOf, new Point(500, 500)));
    });

    [Fact]
    public void TheHitTestLooksThroughWhatIsntDrawn() => TestApp.Run(() =>
    {
        // A div that isn't drawn, such as one whose id is shared, still has a drawn child.
        var structure = PageStructure.Read("<body><div><span>x</span></div></body>");
        Rect?[] rectangles = [new Rect(0, 0, 100, 100), null, new Rect(5, 5, 10, 10)];

        Assert.Equal(2, DesignHitTest.Find(structure, index => rectangles[index], new Point(8, 8)));
    });
}
