using Nuvo.Core.Design;
using Nuvo.Core.Editing;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Styles;

/// <summary>A stylesheet of a page's: a linked file, or a <c>&lt;style&gt;</c> element.</summary>
/// <param name="Element">The <c>&lt;link&gt;</c> or <c>&lt;style&gt;</c>, by its index in the structure.</param>
/// <param name="Name">The file's name as the page writes it, or <see langword="null"/> for a <c>&lt;style&gt;</c>.</param>
/// <param name="Rules">Its rules, or <see langword="null"/> when the file couldn't be read: not beside the page,
/// missing, too large, or not text.</param>
public sealed record StyleSource(int Element, string? Name, IReadOnlyList<CssRule>? Rules);

/// <summary>A rule that applies to an element, where it's from, and its declarations.</summary>
/// <param name="Source">The stylesheet, or <see langword="null"/> for the element's own <c>style</c> attribute.</param>
/// <param name="Selector">The rule's selectors as written; empty for the <c>style</c> attribute.</param>
public sealed record AppliedRule(StyleSource? Source, string Selector, IReadOnlyList<CssDeclaration> Declarations);

/// <summary>
/// A page's stylesheets, for the Styles group: the rules that apply to an element, as the design view applies them.
/// Like the design view, it reads only files beside the page, never the web, and skips stylesheets whose
/// <c>media</c> isn't for screens in the page's look.
/// </summary>
public sealed class PageStyles
{
    private PageStyles(PageStructure structure, IReadOnlyList<StyleSource> sources)
    {
        Structure = structure;
        Sources = sources;
    }

    /// <summary>A page with no stylesheets.</summary>
    public static PageStyles Empty { get; } = new(PageStructure.Empty, []);

    /// <summary>The structure the stylesheets were found in.</summary>
    public PageStructure Structure { get; }

    /// <summary>The stylesheets, in the order the page has them, which is the order they apply in.</summary>
    public IReadOnlyList<StyleSource> Sources { get; }

    /// <summary>
    /// Finds <paramref name="structure"/>'s stylesheets and reads the linked ones in <paramref name="folder"/>, the
    /// page's folder, or none for an untitled page, for a page in <paramref name="colorScheme"/>. It reads files, so call it off the window's thread.
    /// </summary>
    public static async Task<PageStyles> ReadAsync(PageStructure structure, string? folder, ColorScheme colorScheme,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(structure);
        List<StyleSource> sources = [];
        for (var index = 0; index < structure.Elements.Count; index++)
        {
            var element = structure.Elements[index];
            if (element.Attribute("media") is { } media && !CssRules.IsForScreens(media, colorScheme))
                continue;
            if (element.Name.Equals("style", StringComparison.OrdinalIgnoreCase))
            {
                var end = Math.Min(Markup.ContentEnd(structure.Text, element), structure.Text.Length);
                var css = end > element.StartTagEnd ? structure.Text[element.StartTagEnd..end] : "";
                sources.Add(new StyleSource(index, null, CssRules.Read(css, colorScheme)));
            }
            else if (element.Name.Equals("link", StringComparison.OrdinalIgnoreCase) && IsStylesheet(element)
                     && element.Attribute("href") is { } href)
            {
                var path = PageResources.Find(folder, href);
                var css = path is null ? null : await PageResources.ReadStylesheetAsync(path, cancellation).ConfigureAwait(false);
                sources.Add(new StyleSource(index, href, css is null ? null : CssRules.Read(css, colorScheme)));
            }
        }

        return new PageStyles(structure, sources);
    }

    /// <summary>
    /// The rules that apply to the element at <paramref name="index"/>, most important first, as browsers' tools list
    /// them: its <c>style</c> attribute, then the stylesheets' rules by specificity, a later one first when two are
    /// level. A rule's <c>!important</c> declarations aren't moved up; they're marked.
    /// </summary>
    public IReadOnlyList<AppliedRule> For(int index)
    {
        if (index < 0 || index >= Structure.Elements.Count)
            return [];
        var chain = Structure.AncestorsOf(index).Select(at => Facts(Structure.Elements[at])).ToList();
        List<(int Specificity, int Order, AppliedRule Rule)> found = [];
        var order = 0;
        foreach (var source in Sources)
        {
            foreach (var rule in source.Rules ?? [])
            {
                order++;
                var best = -1;
                foreach (var selector in rule.Selectors)
                {
                    if (selector.Specificity > best && selector.Matches(chain))
                        best = selector.Specificity;
                }

                if (best >= 0)
                    found.Add((best, order, new AppliedRule(source, rule.SelectorText, rule.Declarations)));
            }
        }

        List<AppliedRule> applied = [];
        if (Structure.Elements[index].Attribute("style") is { } style && CssRules.Declarations(style) is { Count: > 0 } own)
            applied.Add(new AppliedRule(null, "", own));
        applied.AddRange(found.OrderByDescending(rule => rule.Specificity).ThenByDescending(rule => rule.Order).Select(rule => rule.Rule));
        return applied;
    }

    private static ElementFacts Facts(PageElement element)
    {
        var name = element.Name.ToLowerInvariant();
        var classes = (element.Attribute("class") ?? "").ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        return new ElementFacts(name, element.Attribute("id")?.ToLowerInvariant(), classes, name == "a" && element.Attribute("href") is not null);
    }

    private static bool IsStylesheet(PageElement element) =>
        element.Attribute("rel") is { } rel
        && rel.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("stylesheet", StringComparer.OrdinalIgnoreCase);
}
