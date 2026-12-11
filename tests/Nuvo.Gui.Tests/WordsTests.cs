using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Nuvo.Gui.Tests;

/// <summary>
/// Nuvo's words: that the code's keys are in the table, and that the window shows words rather than keys. These
/// check the code against the table, never what the table says, so the words can change without breaking a test.
/// </summary>
public sealed partial class WordsTests
{
    private static readonly string[] Keys =
    [
        .. typeof(TextKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => field.GetRawConstantValue())
            .OfType<string>(),
    ];

    [Fact]
    public void TheTableIsBesideTheApp()
    {
        Assert.NotNull(Words.Read());
    }

    [Fact]
    public void EveryKeyIsInTheTable()
    {
        var entries = Words.Read()?.Entries.Select(entry => entry.Key).ToHashSet() ?? [];

        Assert.NotEmpty(Keys);
        Assert.Equal([], Keys.Where(key => !entries.Contains(key)));
    }

    // Nuvo.Core names its snippets by key, since it has no table of its own; each name and its tooltip must be in
    // TextKeys, and so in the table.
    [Fact]
    public void EverySnippetsNameAndTipHaveKeys()
    {
        var snippetKeys = Nuvo.Core.Editing.Pieces.Snippets.SelectMany(snippet => (string[])[snippet.Key, snippet.Key + " tip"]).ToList();

        Assert.Equal([], snippetKeys.Where(key => !Keys.Contains(key)));
    }

    // Only a warning: the table may get words ahead of the code that uses them, and an entry nothing asks for
    // harms nothing. It's still worth knowing about, since it may be a key that was renamed in one place only.
    [Fact]
    public void AnEntryNoKeyNamesIsOnlyAWarning()
    {
        var unused = (Words.Read()?.Entries ?? []).Select(entry => entry.Key).Where(key => key is null || !Keys.Contains(key)).ToList();

        if (unused.Count > 0)
            TestContext.Current.AddWarning($"The table has entries no key in TextKeys names: {string.Join(", ", unused)}");
    }

    [Fact]
    public void TheWindowsXamlNamesOnlyKeysTheTableHas()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceFolder(), "Nuvo.Gui", "MainWindow.axaml"));
        var named = WordsInXaml().Matches(xaml).Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(named);
        Assert.Equal([], named.Where(key => !Keys.Contains(key)));
    }

    [Fact]
    public void AKeyTheTableLacksShowsItself()
    {
        Assert.Equal("no such words", Words.Get("no such words"));
    }

    [Fact]
    public void TheWindowShowsWordsNotKeys() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.Show();

        var shown = window.GetVisualDescendants().SelectMany(Said).Where(text => !string.IsNullOrEmpty(text)).ToList();
        shown.Add(window.Title ?? "");

        Assert.Contains(Words.Get(TextKeys.ViewDesign), shown);
        Assert.Equal([], shown.Where(Keys.Contains));
        window.Close();
    });

    private static IEnumerable<string?> Said(Visual visual)
    {
        if (visual is TextBlock block)
            yield return block.Text;
        if (visual is ContentControl { Content: string content })
            yield return content;
        if (visual is Control control && ToolTip.GetTip(control) is string tip)
            yield return tip;
    }

    // The repository's root, found from this file's own path, so the test reads the XAML as written.
    private static string SourceFolder([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here) ?? ".", "..", ".."));

    [GeneratedRegex(@"\{local:Words '([^']+)'\}")]
    private static partial Regex WordsInXaml();
}
