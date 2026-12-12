using Nuvo.Core.Pages;
using Nuvo.Core.Structure;
using Nuvo.Gui.Tabs;

namespace Nuvo.Gui.Tests;

/// <summary><see cref="PageTab"/>: a page open in the window, and how the window swaps one in.</summary>
public sealed class PageTabTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    [Fact]
    public void ANewPagesCaretIsInItsParagraph() => TestApp.Run(() =>
    {
        PageTab tab = new(PageDocument.Untitled());

        Assert.Equal(PageDocument.BlankPageCaret, tab.Caret);
        Assert.Equal(0, new PageTab(PageDocument.Untitled("<p>mine</p>")).Caret);
    });

    [Fact]
    public void UnsavedChangesFollowTheTabsOwnText() => TestApp.Run(() =>
    {
        PageTab tab = new(PageDocument.Untitled());
        Assert.False(tab.HasUnsavedChanges);

        tab.Text.Insert(0, "x");
        Assert.True(tab.HasUnsavedChanges);
        Assert.True(tab.Text.UndoStack.CanUndo);

        tab.Text.UndoStack.Undo();
        Assert.False(tab.HasUnsavedChanges);
    });

    [Fact]
    public void ANewPageHasNothingToUndoFromTheLast() => TestApp.Run(async () =>
    {
        MainWindow window = new() { AskAboutChanges = _ => Task.FromResult(UnsavedChoice.DontSave) };
        window.Editor.Document.Insert(0, "<p>work</p>");
        Assert.True(window.Editor.CanUndo);

        Assert.True(await window.NewPageAsync());

        Assert.False(window.Editor.CanUndo);
        Assert.Equal(PageDocument.BlankPage, window.Text);
    });

    [Fact]
    public void AReadingOfThePageShownBeforeIsntTakenForTheNewOne() => TestApp.Run(async () =>
    {
        // Both readings wait for the test, so it can look between the old page's arriving and the new one's.
        using ManualResetEventSlim oldGate = new(false), newGate = new(false);
        bool oldStarted = false, newStarted = false, holdNew = false;
        MainWindow window = new(text =>
        {
            if (text.Contains("old page", StringComparison.Ordinal))
            {
                Volatile.Write(ref oldStarted, true);
                oldGate.Wait(Limit);
            }
            else if (Volatile.Read(ref holdNew) && text == PageDocument.BlankPage)
            {
                Volatile.Write(ref newStarted, true);
                newGate.Wait(Limit);
            }

            return PageStructure.Read(text);
        })
        { AskAboutChanges = _ => Task.FromResult(UnsavedChoice.DontSave) };
        try
        {
            TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
            window.Editor.Document.Insert(0, "<p>old page</p>");
            // The old page's reading starts after the pause in typing, and waits.
            TestApp.RunUntil(() => Volatile.Read(ref oldStarted), Limit);

            Volatile.Write(ref holdNew, true);
            Assert.True(await window.NewPageAsync());
            oldGate.Set();
            // The old reading has been answered once the new one has begun.
            TestApp.RunUntil(() => Volatile.Read(ref newStarted), Limit);

            Assert.DoesNotContain("old page", window.Structure.Text, StringComparison.Ordinal);
            Assert.False(window.StructureIsCurrent);
        }
        finally
        {
            oldGate.Set();
            newGate.Set();
        }

        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        Assert.Equal(PageDocument.BlankPage, window.Structure.Text);
    });
}
