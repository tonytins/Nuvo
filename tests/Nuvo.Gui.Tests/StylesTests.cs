using Avalonia.Styling;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>The Styles group: the rules that style the chosen element.</summary>
public sealed class StylesTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static MainWindow Showing(string text)
    {
        MainWindow window = new(PageStructure.Read, render: null);
        window.Editor.Text = text;
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        return window;
    }

    private static void Choose(MainWindow window, string name)
    {
        window.Choose(window.Structure.Elements.Select((element, index) => (element, index)).First(pair => pair.element.Name == name).index);
    }

    [Fact]
    public void ChoosingAnElementShowsTheRulesThatStyleIt() => TestApp.Run(() =>
    {
        var window = Showing("<style>p { color: red } .note { margin: 0 !important } h1 { color: blue }</style><p class=\"note\">Hi</p>");

        Choose(window, "p");
        TestApp.RunUntil(() => window.StyleRules.Lines.Contains(".note"), Limit);

        Assert.Equal(
            // Each rule's heading has where it's from, then its selector, then its declarations.
            [Words.Get(TextKeys.StylesInPage), ".note", Words.Get(TextKeys.StylesDeclarationImportant, "margin", "0"),
             Words.Get(TextKeys.StylesInPage), "p", Words.Get(TextKeys.StylesDeclaration, "color", "red")],
            window.StyleRules.Lines);
    });

    [Fact]
    public void TheRulesFollowNuvosLook() => TestApp.Run(() =>
    {
        var window = Showing("<style>@media (prefers-color-scheme: dark) { .note { color: white } } p { color: black }</style><p class=\"note\">Hi</p>");
        window.RequestedThemeVariant = ThemeVariant.Light;
        Choose(window, "p");
        TestApp.RunUntil(() => window.StyleRules.Lines.Contains("p") && !window.StyleRules.Lines.Contains(".note"), Limit);
        Assert.DoesNotContain(".note", window.StyleRules.Lines);

        window.RequestedThemeVariant = ThemeVariant.Dark;
        TestApp.RunUntil(() => window.StyleRules.Lines.Contains(".note"), Limit);
        Assert.Contains(".note", window.StyleRules.Lines);

        window.RequestedThemeVariant = ThemeVariant.Light;
        TestApp.RunUntil(() => !window.StyleRules.Lines.Contains(".note"), Limit);
        Assert.DoesNotContain(".note", window.StyleRules.Lines);
        Assert.Contains("p", window.StyleRules.Lines);
    });

    [Fact]
    public void WithNothingChosenItSaysHowToChoose() => TestApp.Run(() =>
    {
        var window = Showing("words");

        Assert.Equal([Words.Get(TextKeys.StylesHint)], window.StyleRules.Lines);
    });

    [Fact]
    public void AnElementNoRuleStylesSaysSo() => TestApp.Run(() =>
    {
        var window = Showing("<style>h1 { color: blue }</style><p>Hi</p>");

        Choose(window, "p");
        TestApp.RunUntil(() => window.StyleRules.Lines.Contains(Words.Get(TextKeys.StylesNone)), Limit);

        Assert.Equal([Words.Get(TextKeys.StylesNone)], window.StyleRules.Lines);
    });

    [Fact]
    public void AStylesheetOnTheWebIsNamedAsNotRead() => TestApp.Run(() =>
    {
        var window = Showing("<link rel=\"stylesheet\" href=\"https://example.com/a.css\"><p>Hi</p>");

        Choose(window, "p");
        var unread = Words.Get(TextKeys.StylesUnread, "https://example.com/a.css");
        TestApp.RunUntil(() => window.StyleRules.Lines.Contains(unread), Limit);

        Assert.Equal(unread, window.StyleRules.Lines[0]);
    });
}
