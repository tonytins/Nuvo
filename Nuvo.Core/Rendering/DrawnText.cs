using System.Globalization;
using HtmlAgilityPack;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Rendering;

/// <summary>
/// A run of the page's text as it's drawn, with its character references worked out (<c>&amp;eacute;</c> becomes
/// <c>é</c>), and where each of its characters came from in the page, so a place in the drawing leads back to a place
/// in the text.
/// </summary>
/// <remarks>
/// Whitespace isn't collapsed here; that depends on styles, which are the renderer's. A reference the reader doesn't
/// know, or one without its <c>;</c>, stays as it's written, as it's drawn too.
/// </remarks>
public sealed class DrawnText
{
    // Where each character starts in the page, and one more for the run's end; null when every character is one
    // character of the page, as in a run with no references.
    private readonly int[]? sources;
    private readonly int start;

    private DrawnText(string text, int start, int end, int[]? sources)
    {
        Text = text;
        this.start = start;
        End = end;
        this.sources = sources;
    }

    /// <summary>The run as it's drawn.</summary>
    public string Text { get; }

    /// <summary>Where the run begins in the page.</summary>
    public int Start => start;

    /// <summary>Just past where the run ends in the page.</summary>
    public int End { get; }

    /// <summary>
    /// Where the character at <paramref name="index"/> in <see cref="Text"/> begins in the page; <see cref="Text"/>'s
    /// length gives the run's end. Both halves of a surrogate pair come from the same place. An index outside the run
    /// is held to it.
    /// </summary>
    public int SourceOf(int index)
    {
        index = Math.Clamp(index, 0, Text.Length);
        return sources is null ? start + index : sources[index];
    }

    /// <summary>
    /// The first index in <see cref="Text"/> that comes from <paramref name="place"/> in the page or after it, so a
    /// place inside a character reference leads to the character after it; <see cref="Text"/>'s length past the run's
    /// end, and 0 before its start.
    /// </summary>
    public int IndexOf(int place)
    {
        if (sources is null)
            return Math.Clamp(place - start, 0, Text.Length);
        var index = Array.BinarySearch(sources, place);
        if (index < 0)
            return Math.Min(~index, Text.Length);
        // Both halves of a surrogate pair, and each character a reference writes, share a place; take the first.
        while (index > 0 && sources[index - 1] == place)
            index--;
        return index;
    }

    /// <summary>Reads <paramref name="run"/> of <paramref name="page"/>, working out its character references unless it's <paramref name="raw"/>.</summary>
    /// <param name="raw">Whether the run is taken as written, as the text of a <c>script</c> or <c>style</c> is.</param>
    public static DrawnText Read(string page, PageText run, bool raw = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(run);
        var start = Math.Clamp(run.Start, 0, page.Length);
        var end = Math.Clamp(run.End, start, page.Length);
        var written = page.AsSpan(start, end - start);
        if (raw || written.IndexOf('&') < 0)
            return new DrawnText(written.ToString(), start, end, null);

        var text = new System.Text.StringBuilder(written.Length);
        var sources = new List<int>(written.Length + 1);
        var at = 0;
        while (at < written.Length)
        {
            if (written[at] == '&' && Reference(written[at..]) is { Length: > 0 } reference)
            {
                foreach (var character in reference.Text)
                {
                    text.Append(character);
                    sources.Add(start + at);
                }

                at += reference.Length;
                continue;
            }

            text.Append(written[at]);
            sources.Add(start + at);
            at++;
        }

        sources.Add(end);
        return new DrawnText(text.ToString(), start, end, [.. sources]);
    }

    // The character reference at the start of written, and how long it's written, or none when it isn't one.
    private static (string Text, int Length)? Reference(ReadOnlySpan<char> written)
    {
        var semicolon = written.IndexOf(';');
        // The longest reference written out is well under this; looking further only finds ones that aren't.
        if (semicolon < 2 || semicolon > 32)
            return null;
        var name = written[1..semicolon];
        int code;
        if (name[0] == '#')
        {
            var hex = name.Length > 1 && name[1] is 'x' or 'X';
            var digits = name[(hex ? 2 : 1)..];
            if (digits.IsEmpty || !int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out code))
                return null;
        }
        else if (!HtmlEntity.EntityValue.TryGetValue(name.ToString(), out code))
        {
            return null;
        }

        // As browsers do, nothing, a surrogate, or beyond Unicode draws as the replacement character.
        var text = code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(code) : "�";
        return (text, semicolon + 1);
    }
}
