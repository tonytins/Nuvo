# Design language

Nuvo has a design language of its own. It borrows from the
[Venture Design Language](https://github.com/tonytins/VentureOS/tree/main/docs/design-language) where that has
proven to work, such as its color roles, its plain voice, and the blue title bar of Roundhouse, VentureOS's IDE.
Otherwise it goes its own way, and takes after the website designers it's named for:
[Nvu](https://en.wikipedia.org/wiki/Nvu), FrontPage, and Dreamweaver. When Nuvo's language and Venture's differ,
Nuvo's wins, and the decision is written down here.

## The title bar is the toolbar

The title bar is in Roundhouse's unified blue, and it's the only toolbar. It keeps what's used constantly, or
shows what's in use; every other command goes in the menus. From left to right: ☰, where the desktop has no menu
bar of its own; the Insert buttons, after Dreamweaver's Insert bar; and Design, Code, and Split at the right end. It
has no title: the page's tab names it, and the window's title still names it to the taskbar.

## Tabs over the page

Each page open has a tab over the page, after Dreamweaver's and FrontPage's: its file's name, a dot while it has
unsaved changes, and × to close it. A middle click closes one too. Ctrl+W closes the tab shown, and Ctrl+Tab and
Ctrl+Shift+Tab go to the next and the one before. Too many to fit scroll sideways.

## The start page

Nuvo starts on a start page, after Dreamweaver's, unless a page is named on the command line: a card on the
canvas, headed in the bar's blue with Nuvo's mark and version, with two columns, *Open a recent page* and *Create
new*, and *Don't show again* along the bottom. It's a tab like a page's, named Start, so it isn't a second way of
showing things; View ▸ Start Page brings it back. A page opened or begun from it takes its place. While it's shown,
what works on a page is turned off: the Insert buttons, the views, Save, and Format. Closing the last page shows it
again, unless *Don't show again* is ticked, when a new page opens instead. A recent page that's gone is dimmed, and
opening it says so and takes it off the list. The mark is an "N" until Nuvo has a logo.

Window buttons follow the platform: macOS's own on macOS, and Windows-style everywhere else. macOS and Windows
draw theirs beside the bar; on Linux, Nuvo draws minimize, maximize, and close at the bar's right end.

## Panels after Dreamweaver's

Panels are groups stacked one above another, as Dreamweaver's panel groups were. Each minimizes to its title row,
which can show a detail at its right, such as how many warnings there are. The Properties panel under the page
and the tag selector in the status bar are after Dreamweaver's too.

## Color roles

Nuvo draws with named roles, defined once in `Nuvo.Gui/App.axaml`, in a dark and a light set. Code and XAML use a
role, such as `text`, `secondaryText`, `errorText`, `panel`, `border`, or `chosenOutline`, never a color of their
own. A hex color is only for something that must be exactly that color, with a comment saying why.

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
