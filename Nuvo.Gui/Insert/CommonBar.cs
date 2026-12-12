using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using FluentIcons.Avalonia;
using FluentIcons.Common;

namespace Nuvo.Gui.Insert;

/// <summary>What the Insert buttons put in the page.</summary>
public enum CommonPiece
{
    Link,
    Image,
    Table,
    Rule,
    LineBreak,
    Division,
}

/// <summary>
/// The Insert buttons in the title bar, after the Common category of Dreamweaver's Insert bar: a button for each piece
/// of markup used most, put in at the caret, in any view. They only ask; the window makes each insertion through
/// <see cref="Insert"/>. They don't take the keyboard, so typing goes on in the page.
/// </summary>
public sealed class CommonBar : StackPanel
{
    private readonly Dictionary<CommonPiece, Button> buttons = [];

    public CommonBar()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 2;
        VerticalAlignment = VerticalAlignment.Center;
        foreach (var (piece, symbol, key) in (ReadOnlySpan<(CommonPiece, Symbol, string)>)
                 [
                     (CommonPiece.Link, Symbol.Link, TextKeys.CommonLink),
                     (CommonPiece.Image, Symbol.Image, TextKeys.CommonImage),
                     (CommonPiece.Table, Symbol.Table, TextKeys.CommonTable),
                     (CommonPiece.Rule, Symbol.LineHorizontal1, TextKeys.CommonRule),
                     (CommonPiece.LineBreak, Symbol.TextWrap, TextKeys.CommonLineBreak),
                     (CommonPiece.Division, Symbol.RectangleLandscape, TextKeys.CommonDivision),
                 ])
        {
            var words = Words.Get(key);
            Button button = new()
            {
                Classes = { "bar", "icon" },
                Content = new SymbolIcon { Symbol = symbol, FontSize = 16 },
                Focusable = false,
            };
            ToolTip.SetTip(button, words);
            AutomationProperties.SetName(button, words);
            button.Click += (_, _) => Insert?.Invoke(piece);
            buttons[piece] = button;
            Children.Add(button);
        }
    }

    /// <summary>Puts a piece in at the caret.</summary>
    public Action<CommonPiece>? Insert { get; set; }

    /// <summary>The button for <paramref name="piece"/>.</summary>
    internal Button ButtonFor(CommonPiece piece) => buttons[piece];
}
