using System.Text;
using Nuvo.Core.Pages;

namespace Nuvo.Core.Tests;

/// <summary><see cref="PageEncoding"/>: reading a file's bytes as text, and writing them back the same.</summary>
public sealed class PageEncodingTests
{
    public static TheoryData<string, byte[], string> Encoded => new()
    {
        { "UTF-8", "<p>Café — naïve</p>"u8.ToArray(), "<p>Café — naïve</p>" },
        { "UTF-8 with a mark", [0xEF, 0xBB, 0xBF, .. "<p>é</p>"u8], "<p>é</p>" },
        { "UTF-16, low byte first", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("<p>é</p>")], "<p>é</p>" },
        { "UTF-16, high byte first", [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("<p>é</p>")], "<p>é</p>" },
        { "empty", [], "" },
    };

    [Theory]
    [MemberData(nameof(Encoded))]
    public void TextIsReadInTheEncodingItsIn(string name, byte[] bytes, string text)
    {
        var detected = PageEncoding.Detect(bytes);

        Assert.NotNull(detected);
        Assert.Equal(text, detected.Value.Text);
        Assert.True(name.Length > 0);
    }

    [Theory]
    [MemberData(nameof(Encoded))]
    public void TextWrittenBackIsTheSameBytes(string name, byte[] bytes, string text)
    {
        var detected = PageEncoding.Detect(bytes);

        Assert.NotNull(detected);
        Assert.Equal(bytes, detected.Value.Encoding.Encode(detected.Value.Text));
        Assert.True(name.Length + text.Length >= 0);
    }

    [Fact]
    public void PlainUtf8IsUtf8WithoutAMark()
    {
        Assert.Same(PageEncoding.Utf8, PageEncoding.Detect("<p>hi</p>"u8)?.Encoding);
    }

    [Fact]
    public void BytesThatArentUtf8AreReadAsWindows1252()
    {
        // "Café “quoted”" in Windows-1252: é is E9, and the curly quotes are 93 and 94.
        byte[] bytes = [.. "Caf"u8, 0xE9, 0x20, 0x93, .. "quoted"u8, 0x94];

        var detected = PageEncoding.Detect(bytes);

        Assert.NotNull(detected);
        Assert.Same(PageEncoding.Windows1252, detected.Value.Encoding);
        Assert.Equal("Café “quoted”", detected.Value.Text);
        Assert.Equal(bytes, detected.Value.Encoding.Encode(detected.Value.Text));
    }

    [Fact]
    public void AnyByteRoundTripsExactly()
    {
        // Every byte but zero, which marks a file as binary, in a file that isn't UTF-8.
        byte[] bytes = [.. Enumerable.Range(1, 255).Select(value => (byte)value)];

        var detected = PageEncoding.Detect(bytes);

        Assert.NotNull(detected);
        Assert.Equal(bytes, detected.Value.Encoding.Encode(detected.Value.Text));
    }

    [Fact]
    public void AZeroByteMeansItIsntText()
    {
        Assert.Null(PageEncoding.Detect([0x89, .. "PNG"u8, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00]));
    }

    [Fact]
    public void AMarkFollowedByWhatTheMarkDoesntFitIsntTrusted()
    {
        // A UTF-8 mark, then a byte UTF-8 can't start with: read as a whole, in an encoding that keeps every byte.
        byte[] bytes = [0xEF, 0xBB, 0xBF, 0xFF, .. "<p>"u8];

        var detected = PageEncoding.Detect(bytes);

        Assert.NotNull(detected);
        Assert.False(detected.Value.Encoding.IsUtf8);
        Assert.Equal(bytes, detected.Value.Encoding.Encode(detected.Value.Text));
    }

    [Fact]
    public void BothUtf8sAreUtf8AndNothingElseIs()
    {
        Assert.True(PageEncoding.Utf8.IsUtf8);
        Assert.True(PageEncoding.Utf8WithByteOrderMark.IsUtf8);
        Assert.False(PageEncoding.Utf16LittleEndian.IsUtf8);
        Assert.False(PageEncoding.Windows1252.IsUtf8);
    }

    [Fact]
    public void OnlyUtf8SaysItHasAMark()
    {
        // UTF-16 always has one, so saying so adds nothing.
        Assert.Equal("UTF-8", PageEncoding.Utf8.ToString());
        Assert.Equal("UTF-8 with a byte-order mark", PageEncoding.Utf8WithByteOrderMark.ToString());
        Assert.Equal("UTF-16", PageEncoding.Utf16BigEndian.ToString());
    }

    public static TheoryData<string, byte[]> BrokenUtf16 => new()
    {
        // A first half of a surrogate pair with no second half, then "A": UTF-16 can't read it, and reading it as
        // U+FFFD would write back different bytes.
        { "low byte first", [0xFF, 0xFE, 0x00, 0xD8, 0x41, 0x00] },
        { "high byte first", [0xFE, 0xFF, 0xD8, 0x00, 0x00, 0x41] },
    };

    [Theory]
    [MemberData(nameof(BrokenUtf16))]
    public void AUtf16MarkFollowedByWhatUtf16CantReadIsntText(string name, byte[] bytes)
    {
        Assert.Null(PageEncoding.Detect(bytes));
        Assert.True(name.Length > 0);
    }

    [Fact]
    public void ACharacterTheEncodingCantWriteIsReportedNotReplaced()
    {
        var exception = Assert.Throws<UnencodableTextException>(() => PageEncoding.Windows1252.Encode("<p>日本</p>"));

        Assert.Equal(0x65E5, exception.Character);
        Assert.Equal("日", exception.CharacterText);
        Assert.Equal("&#x65E5;", exception.CharacterReference);
    }

    [Fact]
    public void ACharacterPastTheFirstPlaneIsReportedWhole()
    {
        var exception = Assert.Throws<UnencodableTextException>(() => PageEncoding.Latin1.Encode("<p>🙂</p>"));

        Assert.Equal(0x1F642, exception.Character);
        Assert.Equal("🙂", exception.CharacterText);
    }

    [Fact]
    public void UnicodeWritesAnyCharacter()
    {
        Assert.Equal("<p>日本 🙂</p>"u8.ToArray(), PageEncoding.Utf8.Encode("<p>日本 🙂</p>"));
    }
}
