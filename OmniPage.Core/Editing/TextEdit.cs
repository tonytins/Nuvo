namespace OmniPage.Core.Editing;

/// <summary>A change to a page's text: <see cref="Length"/> characters at <see cref="Offset"/> become <see cref="Text"/>.</summary>
/// <param name="Offset">Where the change starts.</param>
/// <param name="Length">How many characters it replaces; none for an insertion.</param>
/// <param name="Text">What goes in their place; empty for a removal.</param>
public sealed record TextEdit(int Offset, int Length, string Text)
{
    /// <summary>Whether it changes nothing.</summary>
    public bool IsEmpty => Length == 0 && Text.Length == 0;

    /// <summary>The text with this change made, for tests and for checking an edit before it's made.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The change doesn't fit in <paramref name="text"/>.</exception>
    public string ApplyTo(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(Offset);
        ArgumentOutOfRangeException.ThrowIfNegative(Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Offset + Length, text.Length);
        return string.Concat(text.AsSpan(0, Offset), Text, text.AsSpan(Offset + Length));
    }
}
