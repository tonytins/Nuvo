using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Nuvo.Gui.Tests;

/// <summary>The inspector: the chosen element's attributes, each change one edit to the text that Undo takes back.</summary>
public sealed class InspectorTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A window showing text, read, with the element at outline row index chosen.
    private static MainWindow Choosing(string text, int index)
    {
        MainWindow window = new();
        window.Editor.Text = text;
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        window.Outline.SelectedIndex = index;
        return window;
    }

    private static void WaitForRead(MainWindow window) => TestApp.RunUntil(() => window.StructureIsCurrent, Limit);

    private static void Press(Control control, Key key) =>
        control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void SetFirstValue(MainWindow window, string value)
    {
        var box = window.Inspector.ValueBoxes[0];
        box.Text = value;
        Press(box, Key.Enter);
    }

    [Fact]
    public void ChoosingAnElementShowsItsAttributes() => TestApp.Run(() =>
    {
        var window = Choosing("<p><a href=\"a.html\" title='Hi'>x</a></p>", 1);

        Assert.Equal("a", window.Inspector.Element?.Name);
        Assert.Equal(["a.html", "Hi"], window.Inspector.ValueBoxes.Select(box => box.Text));
        Assert.False(window.Inspector.Hint.IsVisible);
        // Its tag is in the group's title row, as the early mock had it.
        Assert.Equal(Words.Get(TextKeys.InspectorElement, "a"), window.InspectorGroup.Detail);
    });

    [Fact]
    public void WithNothingChosenItSaysHowToChoose() => TestApp.Run(() =>
    {
        var window = Choosing("words <b>x</b>", -1);

        Assert.Null(window.Inspector.Element);
        Assert.True(window.Inspector.Hint.IsVisible);
        Assert.Empty(window.Inspector.ValueBoxes);
        Assert.Equal("", window.InspectorGroup.Detail);
    });

    [Fact]
    public void SettingAValueChangesOnlyItAndOneUndoTakesItBack() => TestApp.Run(() =>
    {
        const string text = "<body>\n<p  class=x>one <a title='t' href=\"a.html\">two</a></p>\n</body>";
        var window = Choosing(text, 2);

        window.Inspector.ValueBoxes[0].Text = "Two words";
        Press(window.Inspector.ValueBoxes[0], Key.Enter);

        Assert.Equal(text.Replace("'t'", "'Two words'", StringComparison.Ordinal), window.Text);
        window.Editor.Undo();
        Assert.Equal(text, window.Text);
    });

    [Fact]
    public void TheChangedElementStaysChosenWithTheSameBoxes() => TestApp.Run(() =>
    {
        // The caret is at the start, in body, so following it would choose body instead.
        var window = Choosing("<body><p id=a class=b>x</p></body>", 1);
        var boxes = window.Inspector.ValueBoxes;

        SetFirstValue(window, "c");
        WaitForRead(window);

        Assert.Equal(1, window.Outline.SelectedIndex);
        Assert.Equal("c", window.Inspector.Element?.Attributes[0].Value);
        // The same boxes, so the one being typed in keeps its focus.
        Assert.Equal(boxes, window.Inspector.ValueBoxes);
    });

    [Fact]
    public void EscapePutsTheValueBack() => TestApp.Run(() =>
    {
        const string text = "<p title=old>x</p>";
        var window = Choosing(text, 0);
        var box = window.Inspector.ValueBoxes[0];

        box.Text = "new";
        Press(box, Key.Escape);

        Assert.Equal("old", box.Text);
        Assert.Equal(text, window.Text);
    });

    [Fact]
    public void AddingPutsTheAttributeInTheTagAndClearsTheBoxes() => TestApp.Run(() =>
    {
        var window = Choosing("<p id=a>x</p>", 0);

        window.Inspector.AddNameBox.Text = "title";
        window.Inspector.AddValueBox.Text = "Hi";
        Click(window.Inspector.AddButton);

        Assert.Equal("<p id=a title=\"Hi\">x</p>", window.Text);
        Assert.Equal("", window.Inspector.AddNameBox.Text);
        WaitForRead(window);
        Assert.Equal(["a", "Hi"], window.Inspector.ValueBoxes.Select(box => box.Text));
    });

    [Fact]
    public void RemovingTakesTheAttributeOut() => TestApp.Run(() =>
    {
        var window = Choosing("<p id=a class=\"b\">x</p>", 0);

        Click(window.Inspector.RemoveButtons[1]);

        Assert.Equal("<p id=a>x</p>", window.Text);
        window.Editor.Undo();
        Assert.Equal("<p id=a class=\"b\">x</p>", window.Text);
    });

    [Fact]
    public void ARefusedNameIsReportedAndTheTextIsKept() => TestApp.Run(() =>
    {
        const string text = "<p id=a>x</p>";
        var window = Choosing(text, 0);

        window.Inspector.AddNameBox.Text = "two words";
        Press(window.Inspector.AddNameBox, Key.Enter);

        Assert.Equal(text, window.Text);
        Assert.True(window.StatusIsProblem);
        Assert.Equal(Words.Get(TextKeys.AttributeInvalidName, "two words"), window.StatusText);
        Assert.Equal("two words", window.Inspector.AddNameBox.Text);
    });

    [Fact]
    public void ADuplicateNameIsReported() => TestApp.Run(() =>
    {
        var window = Choosing("<p ID=a>x</p>", 0);

        window.Inspector.AddNameBox.Text = "id";
        Click(window.Inspector.AddButton);

        Assert.Equal("<p ID=a>x</p>", window.Text);
        Assert.Equal(Words.Get(TextKeys.AttributeAlreadyThere, "p", "id"), window.StatusText);
    });

    [Fact]
    public void AnEditWaitsForThePageToBeReadAgain() => TestApp.Run(() =>
    {
        var window = Choosing("<p title=old>x</p>", 0);
        window.Editor.Document.Insert(window.Editor.Document.TextLength, "\n");
        var typed = window.Text;

        SetFirstValue(window, "new");

        Assert.Equal(typed, window.Text);
        Assert.Equal(Words.Get(TextKeys.AttributeBehind), window.StatusText);
        WaitForRead(window);
    });

    [Fact]
    public void ADescribedRefusalNamesTheElement() => TestApp.Run(() =>
    {
        var refusal = new Core.Editing.AttributeEditException(Core.Editing.AttributeEditProblem.TagNotFound, "div", "id");

        Assert.Equal(Words.Get(TextKeys.AttributeTagNotFound, "div"), MainWindow.Describe(refusal));
    });
}
