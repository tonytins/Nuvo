using System.Text;

namespace OmniPage.Core.Pages;

/// <summary>
/// How a page's text is written as bytes, and whether a byte-order mark comes first. OmniPage saves a page the way it
/// found it, so a page it opens and saves without changes comes out byte for byte the same.
/// </summary>
public sealed class PageEncoding
{
    // Each encoding throws rather than substituting '?' or U+FFFD, so nothing changes without OmniPage knowing.
    static PageEncoding()
    {
        // Windows-1252 isn't built into .NET; this provider, which ships with it, adds it. It must come first.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        Utf8 = new("UTF-8", utf8, []);
        Utf8WithByteOrderMark = new("UTF-8", utf8, [0xEF, 0xBB, 0xBF]);
        Utf16LittleEndian = new("UTF-16", new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true), [0xFF, 0xFE]);
        Utf16BigEndian = new("UTF-16", new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true), [0xFE, 0xFF]);
        Windows1252 = new("Windows-1252", Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback), []);
        Latin1 = new("Latin-1", Encoding.GetEncoding("iso-8859-1", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback), []);
    }

    private PageEncoding(string name, Encoding encoding, byte[] byteOrderMark)
    {
        Name = name;
        Encoding = encoding;
        ByteOrderMark = byteOrderMark;
    }

    /// <summary>UTF-8 without a byte-order mark: what the web uses, and what new pages are written in.</summary>
    public static PageEncoding Utf8 { get; }

    /// <summary>UTF-8 that starts with a byte-order mark, which saving keeps.</summary>
    public static PageEncoding Utf8WithByteOrderMark { get; }

    /// <summary>UTF-16, low byte first, after its byte-order mark.</summary>
    public static PageEncoding Utf16LittleEndian { get; }

    /// <summary>UTF-16, high byte first, after its byte-order mark.</summary>
    public static PageEncoding Utf16BigEndian { get; }

    /// <summary>Windows-1252, which browsers read pages in when nothing says otherwise.</summary>
    public static PageEncoding Windows1252 { get; }

    /// <summary>Latin-1, the last resort: every byte is a character, so any file round-trips exactly.</summary>
    public static PageEncoding Latin1 { get; }

    /// <summary>The encoding's name, for people to read.</summary>
    public string Name { get; }

    /// <summary>The bytes written before the text, or none.</summary>
    public IReadOnlyList<byte> ByteOrderMark { get; }

    /// <summary>Whether this is UTF-8, with or without a byte-order mark.</summary>
    public bool IsUtf8 => this == Utf8 || this == Utf8WithByteOrderMark;

    private Encoding Encoding { get; }

    /// <summary>
    /// Reads a file's bytes as text, in the first of these that fits: the encoding its byte-order mark names, UTF-8,
    /// Windows-1252, or Latin-1. Windows-1252 is taken only when writing the text back gives the same bytes, so the
    /// choice never changes what's saved.
    /// </summary>
    /// <returns>The text and its encoding, or <see langword="null"/> when the bytes aren't text: they hold a zero byte
    /// outside UTF-16.</returns>
    public static (string Text, PageEncoding Encoding)? Detect(ReadOnlySpan<byte> bytes)
    {
        foreach (var marked in (ReadOnlySpan<PageEncoding>)[Utf8WithByteOrderMark, Utf16LittleEndian, Utf16BigEndian])
        {
            if (bytes.StartsWith([.. marked.ByteOrderMark]) && marked.TryDecode(bytes[marked.ByteOrderMark.Count..], out var text))
                return (text, marked);
        }

        // A zero byte means a binary file, or UTF-16 without its mark, which OmniPage doesn't guess at.
        if (bytes.Contains((byte)0))
            return null;

        foreach (var unmarked in (ReadOnlySpan<PageEncoding>)[Utf8, Windows1252, Latin1])
        {
            if (unmarked.TryDecode(bytes, out var text) && unmarked.RoundTrips(text, bytes))
                return (text, unmarked);
        }

        // Latin-1 reads every byte, so this isn't reached.
        return null;
    }

    /// <summary>The bytes for <paramref name="text"/>: the byte-order mark, if any, then the text.</summary>
    /// <exception cref="UnencodableTextException">The encoding has no way to write one of the text's characters.</exception>
    public byte[] Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return [.. ByteOrderMark, .. Encoding.GetBytes(text)];
        }
        catch (EncoderFallbackException exception)
        {
            var unknown = exception.CharUnknownHigh != '\0'
                ? char.ConvertToUtf32(exception.CharUnknownHigh, exception.CharUnknownLow)
                : exception.CharUnknown;
            throw new UnencodableTextException(this, unknown, exception);
        }
    }

    public override string ToString() => ByteOrderMark.Count > 0 && IsUtf8 ? $"{Name} with a byte-order mark" : Name;

    private bool TryDecode(ReadOnlySpan<byte> bytes, out string text)
    {
        try
        {
            text = Encoding.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = "";
            return false;
        }
    }

    private bool RoundTrips(string text, ReadOnlySpan<byte> bytes)
    {
        try
        {
            return Encoding.GetBytes(text).AsSpan().SequenceEqual(bytes);
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }
}
