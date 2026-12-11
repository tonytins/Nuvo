using System.Globalization;

namespace OmniPage.Core.Pages;

/// <summary>A page's encoding has no way to write one of its characters, so it wasn't saved.</summary>
public sealed class UnencodableTextException : Exception
{
    public UnencodableTextException(PageEncoding encoding, int character, Exception inner)
        : base($"{encoding} can't write U+{character:X4}.", inner)
    {
        Encoding = encoding;
        Character = character;
    }

    /// <summary>The encoding the page is written in.</summary>
    public PageEncoding Encoding { get; }

    /// <summary>The character it can't write, as a Unicode code point.</summary>
    public int Character { get; }

    /// <summary>The character as text, or a placeholder for one that can't stand alone, such as a lone surrogate.</summary>
    public string CharacterText => Character is >= 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF)
        ? char.ConvertFromUtf32(Character)
        : "�";

    /// <summary>The HTML character reference that writes the character in any encoding, such as <c>&amp;#x2014;</c>.</summary>
    public string CharacterReference => $"&#x{Character.ToString("X", CultureInfo.InvariantCulture)};";
}
