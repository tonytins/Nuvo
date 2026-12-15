# Design language

Nuvo has a design language of its own. It uses named roles, plain words, a unified title bar and toolbar, and
platform-native window controls where the desktop provides them. Nuvo's rules come first; inspiration does not
change the decisions written here.

## The title bar is the toolbar

The title bar is one neutral surface, and it's the only toolbar. Its buttons are flat until they're under the
pointer, and the view in use is filled. It keeps what's used constantly, or shows what's in use; every other
command goes in the menus. From left to right: ☰, where the desktop has no menu bar of its own; the Insert buttons;
and Design, Code, and Split at the right end. It has no title: the page's tab names it, and the window's title
still names it to the taskbar.

## Tabs over the page

Each page open has a tab over the page: its file's name, a dot while it has unsaved changes, and × to close it, on
the tab shown and the one under the pointer. The tabs sit in a track, the one shown filled like a card. A middle
click closes one too. Ctrl+W closes the tab shown, and Ctrl+Tab and Ctrl+Shift+Tab go to the next and the one
before. Too many to fit scroll sideways.

## The start page

Nuvo starts on a start page, unless a page is named on the command line: a card on the canvas, headed in Nuvo's
blue and teal with Nuvo's mark and version, with two columns, *Open a recent page* and *Create new*, and *Don't
show again* along the bottom. It's a tab like a page's, named Start, so it isn't a second way of showing things;
View ▸ Start Page brings it back. A page opened or begun from it takes its place. While it's shown, what works on a
page is turned off: the Insert buttons, the views, Save, and Format. Closing the last page shows it again, unless
*Don't show again* is ticked, when a new page opens instead. A recent page that's gone is dimmed, and opening it
says so and takes it off the list. A recent page's right-click menu has *Remove from Recent* and *Clear Recent*,
and Delete takes off the one that has the keyboard, which moves to the next. File ▸ Open Recent lists the same
pages, each by its file name and then its folder, since many sites have an `index.html`, and ends with *Clear
Recent*. The mark is an "N" until Nuvo has a logo.

Window buttons follow the platform: macOS's own on macOS, and Windows-style everywhere else. macOS and Windows
draw theirs beside the bar; on Linux, Nuvo draws minimize, maximize, and close at the bar's right end.

## Panels

Panels are groups stacked one above another. Each minimizes to its title row, which can show a detail at its right,
such as the element the inspector shows. Under the page, the bottom panel has two tabs: Properties, and the Log,
which is plain text to read, select, and copy, the newest last. Code view has no Properties, so it shows the Log.
Properties keeps its controls in place wherever the caret is, as a toolbar does, and turns off those that don't apply.

The status bar ends in the page's warning count, shown only when there are any, which opens the Log, and the tag
selector: the chosen element and those it's inside. The count holds the markup's warnings, and, while the design
shows, the design's: text low in contrast or small, as it's drawn.

## Color roles and tokens

The colors and sizes are the [Hudson Design Language](https://github.com/tonytins/hudson-design-language)'s, which
says what each is for. Nuvo writes its names in camel case, so `secondary_text` is `secondaryText`.

- **Colors** are roles, defined once in `Nuvo.Gui/App.axaml`, in a dark and a light set. Code and XAML use a role,
  never a color of their own. A hex color is only for something that must be exactly that color, with a comment
  saying why. Nuvo adds `canvasBackground`, `chosenOutline`, and `codeSelection`, and the design view's caret and
  selection.
- **Sizes** are in `Nuvo.Gui/Tokens.cs`: type, corners, and heights. The font is the platform's own, with Inter on
  a Linux desktop without Adwaita Sans.

`window` is the shell around the page, `view` what's worked in, and `card` what's grouped on that. `accent` is for
fills, outlines, and marks; words in its color use `accentText`. The accent is Hudson's blue, not the system's, so
what's drawn over it is known to read. `RolesTests` holds each pair that words are drawn in to 4.5 to 1 in both looks.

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
