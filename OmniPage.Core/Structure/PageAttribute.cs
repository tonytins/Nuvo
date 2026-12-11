namespace OmniPage.Core.Structure;

/// <summary>How an attribute's value is written.</summary>
public enum AttributeQuote
{
    /// <summary><c>name="value"</c></summary>
    Double,

    /// <summary><c>name='value'</c></summary>
    Single,

    /// <summary><c>name=value</c></summary>
    None,

    /// <summary><c>name</c>, with no value at all.</summary>
    NoValue,
}

/// <summary>
/// An attribute as it's written in the page's text: its name and value, and where each is. The value is the text
/// between the quotes, exactly as written, character references and all.
/// </summary>
/// <param name="Name">The name as written.</param>
/// <param name="Value">The value as written, or empty for <see cref="AttributeQuote.NoValue"/>.</param>
/// <param name="NameStart">Where the name starts in the text.</param>
/// <param name="ValueStart">Where the value starts, inside any quotes; for <see cref="AttributeQuote.NoValue"/>, just after the name.</param>
/// <param name="ValueLength">How long the value is.</param>
/// <param name="Quote">How the value is written.</param>
public sealed record PageAttribute(string Name, string Value, int NameStart, int ValueStart, int ValueLength, AttributeQuote Quote);
