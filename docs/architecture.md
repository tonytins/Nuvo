# Architecture

Nuvo is in three parts:

| Part | Language | What it does |
| --- | --- | --- |
| `Nuvo.Gui` | C#, [Avalonia](https://avaloniaui.net/) | The app: the window, its views and panels, and its menus. |
| `Nuvo.Core` | C# | Everything that doesn't need a window: opening and saving pages, reading their structure, working out edits, reading CSS, and talking to the renderer. It never references Avalonia. |
| `PageMake` | Swift, [raylib-swift](https://github.com/tonytins/raylib-swift) | `pgmk`, the renderer: it lays out and draws a page for the Design view, in a process of its own. |

The page's text is the only document. The Code view edits it directly. The Design view shows a drawing of it, and
turns what's done there into changes to the text.

```text
file ──open──► editor text ──save──► file
                  │    ▲
                  │    └── one TextEdit ◄── Editing ◄── PageStructure ◄── StructureQueue
                  │
                  └──► DesignPage ──request──► pgmk ──picture and map──► DesignView
```

1. `PageDocument` reads a file into the editor, and saves the editor's text back.
2. `StructureQueue` reads the text's structure off the window's thread: its elements, where each starts and
   ends, their attributes, and warnings.
3. A designer edit, such as making a selection strong, is worked out from that structure in `Nuvo.Core` as one
   `TextEdit`, and applied to the editor as one change, so Undo takes it back.
4. For the Design view, `DesignPage` turns the page into a flat tree, with the stylesheets and images found
   beside it, and sends it to pgmk. pgmk answers with a picture and a map of where it drew every element and
   character, which is how a click finds its element and the caret finds its place.

Nothing pgmk answers is ever written into the page. [Principles](principles.md) explains why.

## Nuvo.Gui

`MainWindow` is the glue. It holds:

- the title bar, which is also the toolbar
- the tabs over the page, one for each page open, and the Start tab, which shows the start page in the page's place
- the Code view, an AvaloniaEdit editor with TextMate's HTML highlighting
- the Design view, with `PageView` switching between Code, Design, and Split
- the panels on either side and below
- the status bar, with a tag selector

It opens and saves pages through `Nuvo.Core`, and `UnsavedDialog` asks about unsaved changes: one page's as its tab
closes, or every page's at once as the window closes. The Design view's caret and selection are the editor's own, so
there's one of each, whichever view moves them.

| Folder or file | What it holds |
| --- | --- |
| `Structure/` | `StructureQueue`, which reads a page's structure off the window's thread, one read at a time with the newest text winning. |
| `Tabs/` | `PageTab`, a page open in the window, with its own text, undo history, caret, selection, and scrolling, which the window swaps into its one editor and design view; results that arrive after another page is shown are dropped. `TabBar`, the tabs over the page. `StartPage`, the start page the Start tab shows: the recent pages, each with a right-click menu to remove it or clear them all, Open…, Blank page, and Don't show again. |
| `Design/` | `DesignView`, which shows the page as pgmk draws it, asking for the part that shows as it scrolls, and places the caret, draws the selection, chooses the element under a click, and outlines it. `DesignRenderer` is the one pgmk the app draws with, and passes what it says to the log. |
| `Logging/` | `NuvoLog`, the log, through [NLog](https://nlog-project.org/): a file a day, `nuvo-YYYY-MM-DD.log`, in a `Nuvo/logs` folder among the user's local application data (`~/.local/share/Nuvo/logs` on Linux, `~/Library/Application Support/Nuvo/logs` on macOS, `%LOCALAPPDATA%\Nuvo\logs` on Windows), kept for a week. It holds pages opened and saved, each page's warnings as they first appear, every problem the status bar or the Design view reports, errors nothing handled, and what pgmk says. The newest 2,000 entries are also kept in memory for `LogPane`, the Log tab: the log as read-only text, where a double-click or Enter on a page's warning goes to its line in the code. `Program` starts the file; until then, as in the tests, the log is only kept in memory. `Nuvo.Core` doesn't log. |
| `Panels/` | `PanelStack` and `PanelGroup`: groups stacked one above another. Each minimizes to its title row, and the edge between two open groups can be dragged. |
| `Properties/` | `PropertiesPane`, the Properties panel: format, strong, emphasis, alignment, and link for the text the caret is in, then lists and target behind an arrow. Its controls are always shown; those that don't apply where the caret is are turned off. |
| `Inspector/` | `InspectorPane`, which shows the chosen element's attributes and asks the window to set, add, or remove them. |
| `Styles/` | `StylesPane`, the Styles group, which lists the CSS rules that style the chosen element. |
| `Insert/` | `CommonBar`, the Insert buttons in the title bar, and `SnippetsPane`, the Snippets group. |
| `Menus/` | The menus, shown in the desktop's global menu bar or behind ☰. About Nuvo is in Help, or on macOS in the menu under Nuvo's name, which `App` sets. |
| `AboutDialog` | Nuvo's version and license. |
| `WindowTitleBar`, `TitleBars`, `TitleBarStyles.axaml` | The title bar, which is the toolbar. `MacTitleBar` centres macOS's window buttons in it. |
| `StartupArguments` | Reads the command line: `Nuvo [page.html]`. With no page named, `App` starts on the start page. |
| `App.axaml`, `App` | The color roles, and the last-resort handler for exceptions nothing else caught. |
| `Tokens` | The type, corner, and height sizes. |
| `ThemeRoles` | Which role each of the theme's own color keys gets, so its buttons, boxes, menus, and scroll bars draw with Nuvo's colors. |
| `uitext/english.dir/_100_nuvo.cst`, `Words`, `TextKeys` | The words people read, looked up by key. See [The words table](#the-words-table). |

The panels sit as follows: Inspector, Styles, and Snippets at the right; under the page, the bottom panel's two tabs,
Properties and Log. Properties goes with the design, so Code view shows only the Log. The View menu, or the tab on a
side's edge, hides either side. The status bar counts the page's warnings, and a click on the count shows the Log.

## Interface

Nuvo follows the [Hudson Design Language](https://github.com/tonytins/hudson-design-language/blob/main/docs/README.md),
which says what each color, size, and control is for. Its names are written in camel case here, so `secondary_text`
is `secondaryText`. The colors are roles in `App.axaml`, in a dark and a light set, and the sizes are in `Tokens`.
`RolesTests` holds each pair that words are drawn in to 4.5 to 1 in both looks.

What's Nuvo's own:

- **The tabs float.** Hudson has a strip for them between the bar and the content. Nuvo's track lies over the top of
  the page, with nothing behind it, so a click beside it reaches the page. The Design view starts scrolled down by
  the track's room, showing the page's top row of pixels carried up, and what's scrolled to always clears the tabs.
  A page's header that sticks to the top stops below them; what's scrolled to clears that too, and a click on it never
  reaches the text underneath. Alone in Code view, the code starts below the tabs.
- **The accent is Hudson's blue,** not the system's, so what's drawn over it is known to read.
- **A few colors more:** `canvasBackground`, `chosenOutline`, `codeSelection`, and the design view's caret and
  selection. The start page's heading wears Nuvo's blue and teal.
- **The bar has no title.** The page's tab names it, and the window's title still names it to the taskbar. The bar
  holds only what's used constantly or shows what's in use; every other command goes in the menus.
- **Properties keeps its controls in place** wherever the caret is, as a toolbar does, and turns off those that don't
  apply.

The start page shows when Nuvo starts with no page named, and again when the last page closes, unless *Don't show
again* is ticked, when a new page opens instead. View ▸ Start Page brings it back. A page opened or begun from it
takes its place. While it's shown, what works on a page is turned off. A recent page that's gone is dimmed, and
opening it says so and takes it off the list.

### The words table

Every word someone reads, whether a label, a menu item, a tooltip, or a message, lives in one table,
`Nuvo.Gui/uitext/english.dir/_100_nuvo.cst`, read with [CSTNet](https://github.com/tonytins/cstdotnet). Code looks
words up by a key in `TextKeys`, through `Words.Get`. Errors meant for programmers, such as a broken invariant,
stay in code.

The table exists so its words, and later its translations, can change without touching code. So a test never copies
them: it finds a menu item or checks a message by its key. The tests check Nuvo's side of the table, not CSTNet:
every key in `TextKeys` is in the table, the XAML names only real keys, a missing key shows itself, and the window
shows words rather than keys.

## Nuvo.Core

| Folder | What it holds |
| --- | --- |
| `Pages/` | `PageDocument` reads a file, refusing what's missing, too large, or not text, and saves through a temporary file. `PageEncoding` finds the encoding a file is in and writes it back the same way. `SiteFolder` tells whether two paths name the same file. |
| `Settings/` | `NuvoSettings`, what Nuvo remembers between runs: the recent pages, and whether the start page shows. It's XML in `settings.xml`, in a `Nuvo` folder among the user's application data (`~/.config/Nuvo` on Linux, `~/Library/Application Support/Nuvo` on macOS, `%APPDATA%\Nuvo` on Windows). What a newer Nuvo adds is kept and written back, and a file it can't use is reported and never saved over. The window reads it off its thread, remembers a page as it's opened or saved, and builds File ▸ Open Recent again whenever the recent pages change. |
| `Structure/` | `PageStructure` reads a page's elements, attributes, runs of text, and warnings. It takes places from [Html Agility Pack](https://html-agility-pack.net/) (HAP), and works out what HAP gets wrong, such as where an element whose end tag is left out ends. |
| `Editing/` | Turns each designer edit into one `TextEdit`, keeping every tag it needn't change: `AttributeEdits` (attributes), `TagEdits` (renaming an element), `TypingEdits` (typing in the Design view), `FormatEdits` (`<strong>`, `<em>`, and links), `BlockEdits` (a block's format, alignment, and lists), and `InsertEdits` (new markup from `Pieces`, the Insert buttons' pieces and the snippets). `Markup` is what they know of HTML's elements. |
| `Styles/` | Reads a page's CSS for the Styles group. `CssRules` and `CssSelector` follow pgmk's `StyleSheet` and `Selector`, so the group lists what the Design view applies; change them together. Both read a page for a `ColorScheme`, Nuvo's own light or dark look, and again when it changes. `PageStyles` finds a page's stylesheets and the rules that apply to an element. |
| `Design/` | `PageResources`, which finds the stylesheets and images beside a page. |
| `Rendering/` | Talks to pgmk. `PageTree` is the page as a flat list of elements and runs of text. `DrawnText` works out character references and leads each drawn character back to its place in the text. `DesignPage` makes a page ready to draw, with its stylesheets and images, writing a linked sheet's `url()`s as full paths. `DrawnPage` finds elements, caret places, and caret steps in pgmk's map. `DesignChecks` finds design warnings in the map's looks, which the window asks for until a version of the page has been checked: text whose contrast with what's behind it is under WCAG 2's AA ratio, 4.5, or 3 for large text, and text under 12 pixels. Text over a background image isn't checked for contrast. `Renderer`, `RenderSession`, `PreviewQueue`, and `RendererLocation` start, ask, and find pgmk. `RendererMessage` reads a line pgmk says on standard error into its level and its words. |

## PageMake

`pgmk` reads one JSON request per line and answers each with a map; its [README](../PageMake/README.md) covers the
requests, the CSS it reads, and its limits.

In `Sources/PageMake`:

| File | What it does |
| --- | --- |
| `StyleSheet`, `Selector` | Read CSS. |
| `Cascade` | Works out each element's `Style`. Its built-in stylesheet is CSS too. |
| `PageLayout` | Lays the page out without raylib, walking it into a `Flow` of blocks, lines, list markers, images, and floats. Tables are laid out in `Tables`, flex containers in `Flex`, and each float and positioned box in a flow of its own; positioned boxes are drawn in layers over the page. |
| `Fonts` | Reads the bundled Liberation fonts' metrics. |
| `ImageFile` | Reads an image's kind and size from its header. |
| `Renderer` | Draws with raylib. |

Nuvo finds pgmk through the `PGMK` environment variable when it's set, then beside Nuvo, then as a build in
`PageMake`, then on the `PATH`.

## Tests

- `tests/Nuvo.Core.Tests` covers `Nuvo.Core`.
- `tests/Nuvo.Gui.Tests` covers the app, driving its window off-screen with `Avalonia.Headless`, with
  `FakeRenderer` standing in for pgmk. They share Avalonia's one thread, so they run one at a time; `TestApp.Run`
  closes the windows each test leaves open, and the page is read again 1 ms after an edit rather than 300, unless a
  test makes its window with `TestApp.WithTypingPause`.
- `PageMake/Tests` covers pgmk's layout and drawing.

A new test project goes under `tests/`, named after the project it covers.

## The rest

- `templates/` holds Blue Ribbon, the site template. See [Templates](templates.md).
- `Nuvo.slnx` lists the .NET projects. `Directory.Build.props` holds the settings they share: .NET 10, nullable on,
  and warnings as errors.
- `GitInfo.txt` holds the base version. [GitInfo](https://github.com/devlooped/GitInfo) counts the patch up with
  each commit since the file last changed. Patches go in feature bands (`1xx`, `2xx`, ...); a new band starts by
  changing the file to its first number, such as `0.1.200`.
- `dotnet-tools.json` pins the local .NET tools: Stryker.NET, for mutation testing `Nuvo.Core`, set up by
  `tests/Nuvo.Core.Tests/stryker-config.json`. See [Contributing](../CONTRIBUTING.md#mutation-testing). And
  vpk, [Velopack](https://github.com/velopack/velopack)'s tool, which makes the packages.
- `deploy/` holds what makes them: `package.sh` for macOS and Linux and `package.ps1` for Windows. Each publishes
  Nuvo, builds pgmk into it, and runs vpk at GitInfo's version. `Program.Main` starts with Velopack's own start-up
  call, which answers Windows' installer; Nuvo doesn't look for updates. See
  [Contributing](../CONTRIBUTING.md#packaging).
- `Nuvo.Gui/Assets/icons/` holds the icon, a placeholder until Nuvo has a logo: `nuvo.svg`, and what `render.sh`
  draws from it, an ICO for Windows and the window, an ICNS for macOS, and a PNG for Linux.
