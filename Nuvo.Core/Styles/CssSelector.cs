namespace Nuvo.Core.Styles;

/// <summary>What a selector looks at in an element, in lower case.</summary>
/// <param name="Name">The tag's name.</param>
/// <param name="Id">Its id, or <see langword="null"/>.</param>
/// <param name="Classes">Its classes.</param>
/// <param name="IsLink">Whether it's an <c>a</c> with an <c>href</c>, which <c>:link</c> matches.</param>
public sealed record ElementFacts(string Name, string? Id, IReadOnlySet<string> Classes, bool IsLink);

/// <summary>
/// A selector Nuvo can match, as pgmk can (PageMake's <c>Selector</c>): compounds of type, class, id, <c>*</c>, and
/// <c>:link</c>, joined by descendant (space) and child (<c>&gt;</c>) combinators. Classes and ids match whatever their
/// case, as in the quirks mode older pages are drawn in.
/// </summary>
public sealed class CssSelector
{
    /// <summary>The most compounds a selector may have; longer ones are dropped, so matching can't take long.</summary>
    public const int MaximumCompounds = 32;

    // From right to left: the element matched first, then what it's inside; and how each joins the next.
    private readonly Compound[] compounds;
    private readonly bool[] childOf;

    private CssSelector(Compound[] compounds, bool[] childOf, int specificity)
    {
        this.compounds = compounds;
        this.childOf = childOf;
        Specificity = specificity;
    }

    /// <summary>Ids, then classes and pseudo-classes, then types, as one number: which of two rules wins.</summary>
    public int Specificity { get; }

    /// <summary>Reads one selector, or gives <see langword="null"/> for one that can't be matched.</summary>
    public static CssSelector? Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lower = text.ToLowerInvariant();
        List<Compound> compounds = [];
        List<bool> joins = [];
        bool? pendingChild = null;
        var (ids, classes, types) = (0, 0, 0);
        var at = 0;
        while (at < lower.Length)
        {
            var character = lower[at];
            if (CssRules.IsWhitespace(character))
            {
                if (compounds.Count > 0 && pendingChild is null)
                    pendingChild = false;
                at++;
                continue;
            }

            if (character == '>')
            {
                if (compounds.Count == 0)
                    return null;
                pendingChild = true;
                at++;
                continue;
            }

            // A sibling combinator, an attribute selector, or something that isn't a selector at all.
            if (!StartsCompound(character))
                return null;
            if (compounds.Count > 0)
            {
                if (pendingChild is not { } child)
                    return null;
                joins.Add(child);
            }

            pendingChild = null;
            var compound = new Compound();
            var first = true;
            while (at < lower.Length && StartsCompound(lower[at]))
            {
                var marker = lower[at];
                if (marker == '*' && first)
                {
                    at++;
                }
                else if (IsNameCharacter(marker) && first)
                {
                    compound.Tag = Name(lower, ref at);
                    types++;
                }
                else if (marker == '#')
                {
                    at++;
                    if (Name(lower, ref at) is not { } id)
                        return null;
                    compound.Id = id;
                    ids++;
                }
                else if (marker == '.')
                {
                    at++;
                    if (Name(lower, ref at) is not { } name)
                        return null;
                    compound.Classes.Add(name);
                    classes++;
                }
                else if (marker == ':')
                {
                    at++;
                    if (Name(lower, ref at) != "link")
                        return null;
                    compound.Link = true;
                    classes++;
                }
                else
                {
                    return null;
                }

                first = false;
            }

            compounds.Add(compound);
            if (compounds.Count > MaximumCompounds)
                return null;
        }

        // Nothing, or a > with nothing after it.
        if (compounds.Count == 0 || pendingChild == true)
            return null;
        compounds.Reverse();
        joins.Reverse();
        var specificity = (Math.Min(ids, 255) << 16) | (Math.Min(classes, 255) << 8) | Math.Min(types, 255);
        return new CssSelector([.. compounds], [.. joins], specificity);
    }

    /// <summary>Whether the last element in <paramref name="chain"/> matches; the chain is it and what it's in, outermost first.</summary>
    public bool Matches(IReadOnlyList<ElementFacts> chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        return chain.Count > 0 && compounds[0].Matches(chain[^1]) && Matches(1, chain.Count - 1, chain);
    }

    // Whether the compounds from index on match the elements above the one at place in the chain, trying further
    // ancestors for a descendant combinator when nearer ones lead nowhere. It recurses once per compound, at most
    // MaximumCompounds deep, never once per element.
    private bool Matches(int index, int place, IReadOnlyList<ElementFacts> chain)
    {
        if (index >= compounds.Length)
            return true;
        for (var above = place - 1; above >= 0; above--)
        {
            if (compounds[index].Matches(chain[above]) && Matches(index + 1, above, chain))
                return true;
            if (childOf[index - 1])
                return false;
        }

        return false;
    }

    private static bool StartsCompound(char character) => IsNameCharacter(character) || character is '*' or '#' or '.' or ':';

    private static bool IsNameCharacter(char character) =>
        character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' || character >= '\u0080';

    private static string? Name(string text, ref int at)
    {
        var start = at;
        while (at < text.Length && IsNameCharacter(text[at]))
            at++;
        return at > start ? text[start..at] : null;
    }

    private sealed class Compound
    {
        public string? Tag { get; set; }

        public string? Id { get; set; }

        public List<string> Classes { get; } = [];

        public bool Link { get; set; }

        public bool Matches(ElementFacts element) =>
            (Tag is null || Tag == element.Name)
            && (Id is null || Id == element.Id)
            && (!Link || element.IsLink)
            && Classes.All(element.Classes.Contains);
    }
}
