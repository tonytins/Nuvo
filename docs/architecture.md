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
| `Menus/` | The menus, shown in the desktop's global menu bar or behind ☰. |
| `WindowTitleBar`, `TitleBars`, `TitleBarStyles.axaml` | The blue title bar. `MacTitleBar` centres macOS's window buttons in it. |
| `StartupArguments` | Reads the command line: `Nuvo [page.html]`. With no page named, `App` starts on the start page. |
| `App.axaml`, `App` | The color roles, and the last-resort handler for exceptions nothing else caught. |
| `uitext/english.dir/_100_nuvo.cst`, `Words`, `TextKeys` | The words people read, looked up by key. See [Design language](design-language.md). |

The panels sit as follows: Inspector, Styles, and Snippets at the right; under the page, the bottom panel's two tabs,
Properties and Log. Properties goes with the design, so Code view shows only the Log. The View menu, or the tab on a
side's edge, hides either side. The status bar counts the page's warnings, and a click on the count shows the Log.

## Nuvo.Core

| Folder | What it holds |
| --- | --- |
| `Pages/` | `PageDocument` reads a file, refusing what's missing, too large, or not text, and saves through a temporary file. `PageEncoding` finds the encoding a file is in and writes it back the same way. `SiteFolder` tells whether two paths name the same file. |
| `Settings/` | `NuvoSettings`, what Nuvo remembers between runs: the recent pages, and whether the start page shows. It's XML in `settings.xml`, in a `Nuvo` folder among the user's application data (`~/.config/Nuvo` on Linux, `~/Library/Application Support/Nuvo` on macOS, `%APPDATA%\Nuvo` on Windows). What a newer Nuvo adds is kept and written back, and a file it can't use is reported and never saved over. The window reads it off its thread, remembers a page as it's opened or saved, and builds File ▸ Open Recent again whenever the recent pages change. |
| `Structure/` | `PageStructure` reads a page's elements, attributes, runs of text, and warnings. It takes places from [Html Agility Pack](https://html-agility-pack.net/) (HAP), and works out what HAP gets wrong, such as where an element whose end tag is left out ends. |
| `Editing/` | Turns each designer edit into one `TextEdit`, keeping every tag it needn't change: `AttributeEdits` (attributes), `TagEdits` (renaming an element), `TypingEdits` (typing in the Design view), `FormatEdits` (`<strong>`, `<em>`, and links), `BlockEdits` (a block's format, alignment, and lists), and `InsertEdits` (new markup from `Pieces`, the Insert buttons' pieces and the snippets). `Markup` is what they know of HTML's elements. |
| `Styles/` | Reads a page's CSS for the Styles group. `CssRules` and `CssSelector` follow pgmk's `StyleSheet` and `Selector`, so the group lists what the Design view applies; change them together. `PageStyles` finds a page's stylesheets and the rules that apply to an element. |
| `Design/` | `PageResources`, which finds the stylesheets and images beside a page. |
| `Rendering/` | Talks to pgmk. `PageTree` is the page as a flat list of elements and runs of text. `DrawnText` works out character references and leads each drawn character back to its place in the text. `DesignPage` makes a page ready to draw, with its stylesheets and images, writing a linked sheet's `url()`s as full paths. `DrawnPage` finds elements, caret places, and caret steps in pgmk's map. `DesignChecks` finds design warnings in the map's looks, which the window asks for until a version of the page has been checked: text whose contrast with what's behind it is under WCAG 2's AA ratio, 4.5, or 3 for large text, and text under 12 pixels. Text over a background image isn't checked for contrast. `Renderer`, `RenderSession`, `PreviewQueue`, and `RendererLocation` start, ask, and find pgmk. `RendererMessage` reads a line pgmk says on standard error into its level and its words. |

## PageMake

`pgmk` began as [Depot](https://github.com/tonytins/Depot)'s `depot-render` and replaced HtmlRenderer. It reads one
JSON request per line and answers each with a map; its [README](../PageMake/README.md) covers the requests, the CSS
it reads, and its limits.

In `Sources/PageMake`:

| File | What it does |
| --- | --- |
| `StyleSheet`, `Selector` | Read CSS. |
| `Cascade` | Works out each element's `Style`. Its built-in stylesheet is CSS too. |
| `PageLayout` | Lays the page out without raylib, walking it into a `Flow` of blocks, lines, list markers, images, and floats. Tables are laid out in `Tables`, and each float and positioned box in a flow of its own; positioned boxes are drawn in layers over the page. |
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

- `templates/` holds Core 1 and Core 2, the site templates. See [Templates](templates.md).
- `Nuvo.slnx` lists the .NET projects. `Directory.Build.props` holds the settings they share: .NET 10, nullable on,
  and warnings as errors.
- `GitInfo.txt` holds the base version. [GitInfo](https://github.com/devlooped/GitInfo) counts the patch up with
  each commit since the file last changed. Patches go in feature bands (`1xx`, `2xx`, ...); a new band starts by
  changing the file to its first number, such as `0.1.200`.
- `dotnet-tools.json` pins the local .NET tools: Stryker.NET, for mutation testing `Nuvo.Core`, set up by
  `tests/Nuvo.Core.Tests/stryker-config.json`. See [Contributing](../CONTRIBUTING.md#mutation-testing). And
  [PupNet Deploy](https://github.com/kuiperzone/PupNet-Deploy), which makes the packages.
- `deploy/` holds what packaging needs: `nuvo.pupnet.conf`, the desktop entry and AppStream metainfo it fills in,
  `pgmk-publish.sh` and `pgmk-publish.bat`, which build pgmk into the package beside Nuvo, and `package.sh` and
  `package.ps1`, which run PupNet at GitInfo's version. See [Contributing](../CONTRIBUTING.md#packaging).
- `Nuvo.Gui/Assets/icons/` holds the icon, a placeholder until Nuvo has a logo: `nuvo.svg`, and the PNGs and ICO
  `render.sh` draws from it. The ICO is the window's icon and Windows' `Nuvo.exe`'s; packages take the rest.
