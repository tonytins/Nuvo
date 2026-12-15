using Avalonia.Styling;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;
using Nuvo.Core.Styles;
using Nuvo.Gui.Logging;

namespace Nuvo.Gui.Tests;

/// <summary>
/// Design warnings: low contrast and small text, found in what's drawn, counted while the design shows, and logged
/// once each, as the page's other warnings are.
/// </summary>
public sealed class DesignWarningsTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A window showing text, read and drawn by the stand-in, which takes each run's color and size from its parent's style.
    private static MainWindow Drawing(string text)
    {
        MainWindow window = new(PageStructure.Read, new FakeRenderer().RenderAsync) { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = text;
        WaitForDrawing(window);
        return window;
    }

    private static void WaitForDrawing(MainWindow window) =>
        TestApp.RunUntil(() => window.StructureIsCurrent && window.Design.Drawn?.Tree.Structure == window.Structure, Limit);

    // What's been logged about the window's page.
    private static List<LogEntry> Logged(MainWindow window) =>
        [.. NuvoLog.Buffer.Entries.Where(entry => entry.Place?.Page == window.ActiveTab)];

    [Fact]
    public void DimTextIsCountedAndLoggedAtItsLine() => TestApp.Run(() =>
    {
        var window = Drawing("<p>Fine</p>\n<p style=\"color: #999999\">Dim</p>");

        Assert.True(window.WarningCount.IsVisible);
        Assert.Equal(Words.Get(TextKeys.WarningCountOne), window.WarningCount.Content);
        var logged = Assert.Single(Logged(window));
        Assert.Equal(2, logged.Place?.Line);
        var ratio = DesignChecks.Contrast((153, 153, 153), (255, 255, 255));
        var described = MainWindow.Describe(new PageWarning(PageWarningKind.LowContrast, 0, "<p>", ratio), line: 2);
        Assert.EndsWith(Words.Get(TextKeys.LogPageWarning, MainWindow.NameOf(window.ActiveTab), described), logged.Text, StringComparison.Ordinal);
        window.Close();
    });

    [Fact]
    public void SmallTextIsCounted() => TestApp.Run(() =>
    {
        var window = Drawing("<p style=\"font-size: 9px\">Fine print</p>");

        Assert.Equal(Words.Get(TextKeys.WarningCountOne), window.WarningCount.Content);
        Assert.Equal(PageWarningKind.SmallText, Assert.Single(window.ActiveTab.DesignWarnings.Warnings).Kind);
        window.Close();
    });

    [Fact]
    public void TheyCountWithTheMarkupsWarnings() => TestApp.Run(() =>
    {
        var window = Drawing("<p style=\"color: #999999\">Dim</i></p>");

        Assert.Equal(Words.Get(TextKeys.WarningCount, "2"), window.WarningCount.Content);
        window.Close();
    });

    [Fact]
    public void CodeViewDoesntCountThem() => TestApp.Run(() =>
    {
        var window = Drawing("<p style=\"color: #999999\">Dim</p>");

        window.View = PageView.Code;
        Assert.False(window.WarningCount.IsVisible);

        window.View = PageView.Split;
        Assert.True(window.WarningCount.IsVisible);
        window.Close();
    });

    [Fact]
    public void AWarningIsLoggedOnceHoweverOftenThePageIsDrawn() => TestApp.Run(() =>
    {
        var window = Drawing("<p style=\"color: #999999\">Dim</p>");

        window.Editor.Document.Insert(window.Editor.Document.TextLength, "\n<p>More</p>");
        WaitForDrawing(window);
        window.Editor.Document.Insert(window.Editor.Document.TextLength, "\n<p>Again</p>");
        WaitForDrawing(window);

        Assert.Single(Logged(window));
        window.Close();
    });

    [Fact]
    public void FixingItTakesItOffTheCount() => TestApp.Run(() =>
    {
        var window = Drawing("<p style=\"color: #999999\">Dim</p>");

        var at = window.Editor.Text.IndexOf("#999999", StringComparison.Ordinal);
        window.Editor.Document.Replace(at, 7, "#333333");
        WaitForDrawing(window);

        Assert.False(window.WarningCount.IsVisible);
        Assert.Empty(window.ActiveTab.DesignWarnings.Warnings);
        window.Close();
    });

    [Fact]
    public void LooksAreAskedForUntilTheStructureIsChecked() => TestApp.Run(() =>
    {
        FakeRenderer renderer = new();
        MainWindow window = new(PageStructure.Read, renderer.RenderAsync) { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = "<p style=\"color: #999999\">Dim</p>";
        WaitForDrawing(window);
        TestApp.RunUntil(() => window.ActiveTab.DesignWarnings.Structure == window.Structure, Limit);
        Assert.Contains(renderer.Requests, request => request.Looks == true);

        // Drawn again at another size, the page is the same, so its looks aren't asked for again.
        var asked = renderer.Requests.Count;
        window.Width = 900;
        TestApp.RunUntil(() => renderer.Requests.Count > asked, Limit);

        Assert.True(renderer.Requests.Count > asked);
        Assert.All(renderer.Requests.Skip(asked), request => Assert.Null(request.Looks));
        Assert.Single(window.ActiveTab.DesignWarnings.Warnings);
        Assert.True(window.WarningCount.IsVisible);
        window.Close();
    });

    [Fact]
    public void ThePageIsDrawnAndCheckedAgainWhenTheLookChanges() => TestApp.Run(() =>
    {
        // The text is dim only in the dark.
        FakeRenderer renderer = new();
        List<Action> held = [];
        var hold = false;
        async Task<RenderReply> Render(RenderRequest request)
        {
            var dim = request.ColorScheme == ColorScheme.Dark;
            if (hold)
            {
                TaskCompletionSource waiting = new();
                held.Add(waiting.SetResult);
                await waiting.Task;
            }

            var reply = await renderer.RenderAsync(request);
            return reply.Map is not { Looks: { } looks } map ? reply
                : reply with { Map = map with { Looks = [.. looks.Select(look => look with { Color = dim ? "#eeeeee" : "#000000" })] } };
        }

        MainWindow window = new(PageStructure.Read, Render) { Width = 1100, Height = 720, RequestedThemeVariant = ThemeVariant.Light };
        window.Show();
        window.Editor.Text = "<p>Hi</p>";
        WaitForDrawing(window);
        Assert.Equal(ColorScheme.Light, renderer.Requests[^1].ColorScheme);
        Assert.False(window.WarningCount.IsVisible);

        window.RequestedThemeVariant = ThemeVariant.Dark;
        TestApp.RunUntil(() => window.WarningCount.IsVisible, Limit);
        Assert.Equal((ColorScheme.Dark, true), (renderer.Requests[^1].ColorScheme, renderer.Requests[^1].Looks));
        Assert.Single(window.ActiveTab.DesignWarnings.Warnings);

        // Back to light, and to dark again before the light drawing comes: the light one isn't checked as the page's.
        hold = true;
        window.RequestedThemeVariant = ThemeVariant.Light;
        TestApp.RunUntil(() => held.Count == 1, Limit);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        held[0]();
        TestApp.RunUntil(() => held.Count == 2, Limit);
        Assert.Equal(ColorScheme.Dark, window.ActiveTab.DesignWarnings.ColorScheme);
        Assert.Single(window.ActiveTab.DesignWarnings.Warnings);

        hold = false;
        held[1]();
        window.RequestedThemeVariant = ThemeVariant.Light;
        TestApp.RunUntil(() => !window.WarningCount.IsVisible, Limit);
        Assert.False(window.WarningCount.IsVisible);
        Assert.Empty(window.ActiveTab.DesignWarnings.Warnings);
        window.Close();
    });

    [Fact]
    public void ReadableTextHasNone() => TestApp.Run(() =>
    {
        var window = Drawing("<h1>Title</h1>\n<p style=\"color: #333333\">Body</p>");

        Assert.False(window.WarningCount.IsVisible);
        Assert.Empty(Logged(window));
        window.Close();
    });

    [Fact]
    public void ARatioJustShortOfTheMarkIsntRoundedUpToIt() => TestApp.Run(() =>
    {
        var described = MainWindow.Describe(new PageWarning(PageWarningKind.LowContrast, 0, "<p>", 4.48), line: 3);

        Assert.Equal(Words.Get(TextKeys.WarningLowContrast, 3, "<p>", 4.4.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)), described);
    });
}
