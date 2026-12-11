# Design language

Nuvo has a design language of its own. It borrows from the
[Venture Design Language](https://github.com/tonytins/VentureOS/tree/main/docs/design-language) where that has
proven to work, such as its color roles, its plain voice, and the blue title bar of Roundhouse, VentureOS's IDE.
Otherwise it goes its own way, and takes after the website designers it's named for:
[Nvu](https://en.wikipedia.org/wiki/Nvu), FrontPage, and Dreamweaver. When Nuvo's language and Venture's differ,
Nuvo's wins, and the decision is written down here.

## The title bar is the toolbar

The title bar is in Roundhouse's unified blue, and it's the only toolbar. It keeps what's used constantly, or
shows what's in use; every other command goes in the menus.

Window buttons follow the platform: macOS's own on macOS, and Windows-style everywhere else. macOS and Windows
draw theirs beside the bar; on Linux, Nuvo draws minimize, maximize, and close at the bar's right end.

## Panels after Dreamweaver's

Panels are groups stacked one above another, as Dreamweaver's panel groups were. Each minimizes to its title row,
which can show a detail at its right, such as how many warnings there are. The Properties panel under the page,
the Common bar over the Design view, and the tag selector in the status bar are after Dreamweaver's too.

## Color roles

Nuvo draws with named roles, defined once in `Nuvo.Gui/App.axaml`, in a dark and a light set. Code and XAML use a
role, such as `text`, `secondaryText`, `errorText`, `panel`, `border`, or `chosenOutline`, never a color of their
own. A hex color is only for something that must be exactly that color, with a comment saying why.

## Voice

What people read is written in a plain voice, after VentureOS's: say what happened, calmly, and give a remedy only
when the reader couldn't work it out. From the words table:

- "Nuvo opens web pages, and notes.pdf isn't one." says what happened, and needs no remedy.
- "The design view draws with PageMake's pgmk, which wasn't found. Build it in Nuvo's PageMake folder, or name it
  with PGMK." gives one, since nobody could guess it.

## The words table

Every word someone reads, whether a label, a menu item, a tooltip, or a message, lives in one table,
`Nuvo.Gui/uitext/english.dir/_100_nuvo.cst`, read with [CSTNet](https://github.com/tonytins/cstdotnet). Code looks
words up by a key in `TextKeys`, through `Words.Get`. Errors meant for programmers, such as a broken invariant,
stay in code.

The table exists so its words, and later its translations, can change without touching code. That shapes the
tests:

- A test never copies the table's words. It finds a menu item or checks a message by its key, with
  `Words.Get(TextKeys.…)`.
- The tests check Nuvo's side of the table, not CSTNet: every key in `TextKeys` is in the table, the XAML names
  only real keys, a missing key shows itself, and the window shows words rather than keys.
