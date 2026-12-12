using Avalonia.Controls;
using Avalonia.Interactivity;
using Nuvo.Core.Editing;
using Nuvo.Core.Structure;
using Nuvo.Gui.Insert;

namespace Nuvo.Gui.Tests;

/// <summary>The Insert buttons in the title bar, and the Snippets group: markup put in at the caret.</summary>
public sealed class InsertTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static MainWindow Drawing(string text)
    {
        MainWindow window = new(PageStructure.Read, new FakeRenderer().RenderAsync) { Width = 1100, Height = 720 };
        window.Show();
        window.Editor.Text = text;
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        return window;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // Clicks an Insert button with the caret before `before`, and waits for the page to change and be read.
    private static void Insert(MainWindow window, CommonPiece piece, string before)
    {
        var text = window.Text;
        window.Editor.CaretOffset = text.IndexOf(before, StringComparison.Ordinal);
        Click(window.Common.ButtonFor(piece));
        TestApp.RunUntil(() => window.Text != text && window.StructureIsCurrent, Limit);
    }

    private static string Selected(MainWindow window) => window.Editor.SelectedText;

    [Fact]
    public void TheInsertButtonsAreInTheTitleBarInEveryView() => TestApp.Run(() =>
    {
        var window = Drawing("<p>a</p>");

        Assert.Contains(window.Common, window.TitleBar.Start);
        foreach (var view in (PageView[])[PageView.Design, PageView.Code, PageView.Split])
        {
            window.View = view;
            Assert.True(window.Common.IsEffectivelyVisible);
        }
    });

    [Fact]
    public void InCodeViewARuleGoesAfterTheParagraphWithTheCaret() => TestApp.Run(() =>
    {
        var window = Drawing("<body>\n  <p>one two</p>\n</body>");
        window.View = PageView.Code;

        Insert(window, CommonPiece.Rule, "two");

        Assert.Equal("<body>\n  <p>one two</p>\n  <hr>\n</body>", window.Text);
    });

    [Fact]
    public void ATableGoesAfterTheParagraphWithTheCaretInItsFirstCell() => TestApp.Run(() =>
    {
        var window = Drawing("<body>\n  <p>one two</p>\n</body>");

        Insert(window, CommonPiece.Table, "two");

        Assert.StartsWith("<body>\n  <p>one two</p>\n  <table>\n    <tr>\n      <td>&nbsp;</td>", window.Text, StringComparison.Ordinal);
        Assert.Equal("&nbsp;", Selected(window));
        Assert.Equal("td", window.Inspector.Element?.Name);
    });

    [Fact]
    public void ANewPageTakesATableWithoutAClickFirst() => TestApp.Run(() =>
    {
        MainWindow window = new(PageStructure.Read, new FakeRenderer().RenderAsync) { Width = 1100, Height = 720 };
        window.Show();
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        var text = window.Text;

        Click(window.Common.ButtonFor(CommonPiece.Table));
        TestApp.RunUntil(() => window.Text != text && window.StructureIsCurrent, Limit);

        Assert.Contains("<p>&nbsp;</p>\n  <table>", window.Text, StringComparison.Ordinal);
        Assert.Equal("&nbsp;", Selected(window));
        Assert.Equal("td", window.Inspector.Element?.Name);
    });

    [Fact]
    public void ALineBreakGoesAtTheCaretAndOneUndoTakesItBack() => TestApp.Run(() =>
    {
        var window = Drawing("<p>one two</p>");

        Insert(window, CommonPiece.LineBreak, "two");

        Assert.Equal("<p>one <br>two</p>", window.Text);
        window.Editor.Undo();
        Assert.Equal("<p>one two</p>", window.Text);
    });

    [Fact]
    public void ALinkAtTheCaretPutsInWordsToTypeOver() => TestApp.Run(() =>
    {
        var window = Drawing("<p>go </p>");

        Insert(window, CommonPiece.Link, "</p>");

        var words = Words.Get(TextKeys.CommonLinkWords);
        Assert.Equal($"<p>go <a href=\"\">{words}</a></p>", window.Text);
        Assert.Equal(words, Selected(window));
        TestApp.RunUntil(() => window.Properties.LinkBox.IsFocused, Limit);
        Assert.True(window.Properties.LinkBox.IsFocused);
    });

    [Fact]
    public void ALinkOverASelectionMakesItALink() => TestApp.Run(() =>
    {
        var window = Drawing("<p>go home</p>");
        var start = window.Text.IndexOf("home", StringComparison.Ordinal);
        window.Editor.Select(start, 4);

        Click(window.Common.ButtonFor(CommonPiece.Link));
        TestApp.RunUntil(() => window.Text.Contains("<a", StringComparison.Ordinal) && window.StructureIsCurrent, Limit);

        Assert.Equal("<p>go <a href=\"\">home</a></p>", window.Text);
    });

    [Fact]
    public void AnImageIsAskedForAndNamedBesideThePage() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var page = site.File("index.html", "<p>logo here</p>");
        Directory.CreateDirectory(Path.Combine(site.Path, "img"));
        var image = site.File("img/my logo.png", "");
        MainWindow window = new(PageStructure.Read, new FakeRenderer().RenderAsync) { AskForImage = () => Task.FromResult<string?>(image) };
        window.Show();
        await window.OpenAsync(page);
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

        Insert(window, CommonPiece.Image, " here");

        Assert.Equal("<p>logo<img src=\"img/my%20logo.png\" alt=\"\"> here</p>", window.Text);
    });

    [Fact]
    public void NotChoosingAnImageChangesNothing() => TestApp.Run(() =>
    {
        var window = Drawing("<p>a</p>");
        window.AskForImage = () => Task.FromResult<string?>(null);
        window.Editor.CaretOffset = 4;

        Click(window.Common.ButtonFor(CommonPiece.Image));
        // Long enough for an insertion to have been made, had one been asked for.
        var until = DateTime.UtcNow.AddMilliseconds(300);
        TestApp.RunUntil(() => DateTime.UtcNow > until, Limit);

        Assert.Equal("<p>a</p>", window.Text);
        Assert.False(window.StatusIsProblem);
    });

    [Fact]
    public void APieceWhereTheresNoTextIsRefusedAndSaid() => TestApp.Run(() =>
    {
        var window = Drawing("<p>a</p><style>p {}</style>");
        var text = window.Text;
        window.Editor.CaretOffset = text.IndexOf("p {", StringComparison.Ordinal);

        Click(window.Common.ButtonFor(CommonPiece.LineBreak));
        TestApp.RunUntil(() => window.StatusIsProblem, Limit);

        Assert.Equal(Words.Get(TextKeys.TypingNotInText), window.StatusText);
        Assert.Equal(text, window.Text);
    });

    [Fact]
    public void ASnippetFromTheGroupGoesAfterTheParagraph() => TestApp.Run(() =>
    {
        var window = Drawing("<p>one</p>");
        window.Editor.CaretOffset = 4;
        var quotation = Pieces.Snippets.First(snippet => snippet.Key == TextKeys.SnippetQuotation);
        Assert.False(window.Snippets.InsertButton.IsEnabled);

        window.Snippets.List.SelectedItem = quotation;
        Click(window.Snippets.InsertButton);
        TestApp.RunUntil(() => window.Text != "<p>one</p>" && window.StructureIsCurrent, Limit);

        Assert.Equal("<p>one</p>\n<blockquote>\n  <p>&nbsp;</p>\n</blockquote>", window.Text);
        Assert.Equal("&nbsp;", Selected(window));
        Assert.True(window.Design.IsFocused);
    });

    [Fact]
    public void SnippetsSitUnderTheInspectorAndStyles() => TestApp.Run(() =>
    {
        MainWindow window = new();

        // As the early mock had them: Inspector, Styles, then Snippets.
        Assert.Equal([window.InspectorGroup, window.StylesGroup, window.SnippetsGroup], window.RightStack.Groups);
        Assert.Equal(Pieces.Snippets, window.Snippets.List.ItemsSource);
    });
}
