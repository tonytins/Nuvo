# Project Guidelines

## Project Structure

Nuvo is a website designer in the spirit of FrontPage and Dreamweaver, named in homage to
[Nvu](https://en.wikipedia.org/wiki/Nvu), Mozilla's short-lived editor. Its look comes from
Roundhouse, VentureOS's IDE, unified blue toolbar included. It edits `.html` files the way Roundhouse and
[Depot](https://github.com/tonytins/Depot) edit `.uix` files: by changing the document's text in place.
Its design view is [WYSIWYM](https://en.wikipedia.org/wiki/WYSIWYM), what you see is what you mean: it shows
and edits what a page's parts are, drawn close to how a browser shows them, rather than promising a browser's
exact picture.

It's early: pages open, are drawn in the Design view, where a click places the caret in text, a drag or the
arrow keys select, typing, Backspace, and Delete change the text, Enter splits a paragraph, and a click on an
image or between blocks chooses an element; are edited as HTML in the Code view, with an outline, warnings, and
the files beside the page, from which another page opens, an inspector for the chosen element's attributes, a Properties panel under the page, after
Dreamweaver's, for the format, alignment, list, and link of the text the caret is in, a tag selector in the status
bar, a Format menu that makes a selection strong, emphasized, or a link, a Styles group listing the CSS rules that style the chosen element, a Common bar over the
design, after Dreamweaver's Insert bar, that puts in links, images, tables, rules, line breaks, and divisions, and a
Snippets group of ready-made blocks; and save. The design view doesn't join blocks yet: that goes through the code.
The layout below is what exists today; update it as the project grows.

- `Nuvo.Gui` is the app, in C# with Avalonia (.NET 10), for Linux, macOS, and Windows. `MainWindow` holds the
  title bar, the Code view (an AvaloniaEdit editor with TextMate's HTML highlighting) and the Design view, which
  `PageView` switches between, the outline and warnings at the left, the inspector at the right, the Properties
  panel under the page in Design and Split views (the View menu, or the tab on its edge, hides any of the three),
  and the status bar, with the tag selector after Dreamweaver's; it opens and saves pages through `Nuvo.Core`, and
  `UnsavedDialog` asks about unsaved changes. The design view's caret and selection are the editor's own, so there's
  one of each, whichever view moves them. `Structure/` holds `StructureQueue`, which reads a page's structure off the window's thread, and the
  outline's and warnings' rows. `Files/` holds the Files group's rows. `Design/` holds `DesignView`, which shows the page as pgmk draws it,
  asking for the part that shows as it's scrolled, places the caret, draws the selection, and chooses the element
  under a click from the renderer's map, and outlines the chosen element, and `DesignRenderer`, the one pgmk the app draws with. `Panels/` holds `PanelStack` and `PanelGroup`, groups stacked one above
  another that each minimize to their title row, after Dreamweaver's panel groups, with the edge between two open
  groups dragged to share the height differently, and a detail at the title row's right, such as the warnings'
  count or the inspector's tag; each side is one, with Outline,
  Warnings, and Files at the left, Inspector, Styles, and Snippets at the right, and Properties at the bottom. `Properties/` holds
  `PropertiesPane`, after Dreamweaver's Properties, in two rows for the text the caret or selection is in: Format
  (paragraph, heading, or preformatted), Strong, Emphasis, alignment, and Link, then, behind an arrow, lists and
  Target. `Styles/` holds `StylesPane`, the Styles group. `Insert/` holds `CommonBar`, over the design view, and `SnippetsPane`, the
  Snippets group under the inspector. `Inspector/` holds `InspectorPane`, which shows the chosen element's attributes and asks the window to
  set, add, or remove them. `Menus/` holds the menus, shown in the desktop's global menu bar or behind ☰.
  `WindowTitleBar`, `TitleBarPanel`, `TitleBars`, and `TitleBarStyles.axaml` make Roundhouse's blue title bar, which
  is the toolbar, and `MacTitleBar` centres macOS's window buttons in it. `StartupArguments` reads the command line
  (`Nuvo [page.html]`). `App.axaml` holds the color roles; `uitext/english.dir/_100_nuvo.cst` holds the
  words, which `Words` reads by the keys in `TextKeys`.
- `Nuvo.Core` is the logic that doesn't need a window, and never references Avalonia. `Pages/` opens and saves
  pages: `PageDocument` reads a file, refusing what's missing, too large, or not text, and saves through a temporary
  file; `PageEncoding` finds the encoding a file is in and writes it back the same way; `SiteFolder` lists the files
  beside a page, within limits, for the Files group. `Structure/` reads a page's
  elements, where each starts and ends, their attributes, its runs of text, and warnings: `PageStructure` uses Html Agility Pack (HAP)
  for where things are, and works out what HAP gets wrong, such as where an element whose end tag is left out ends.
  `Editing/` turns a designer edit into one `TextEdit`: `AttributeEdits` sets, adds, and removes attributes at
  `PageStructure`'s places, `TagEdits` renames an element in its start and end tags, `TypingEdits` makes what's
  typed in the design view, and `FormatEdits` adds or takes away `<strong>`, `<em>`, and links, nesting properly
  and never around a block, and `BlockEdits` changes the blocks a selection is in: their format, their alignment
  (CSS's `text-align` in `style`), and lists; `InsertEdits` puts new markup in, inline pieces at the caret and blocks after the block the
  caret is in, from `Pieces`, the Common bar's pieces and the snippets; each keeps every tag it needn't change; `Markup` is what they know of
  HTML's elements. `Styles/` reads a page's CSS for the Styles group: `CssRules` and `CssSelector` follow pgmk's
  `StyleSheet` and `Selector`, so the group lists what the design view applies (change them together), and
  `PageStyles` finds a page's stylesheets and the rules that apply to an element. `Design/` holds `PageResources`, which finds the stylesheets and images beside a page.
  `Rendering/` talks to `pgmk`, which draws the design view: `PageTree` is the page as one flat list of
  elements and runs of text that the renderer reads, `DrawnText` works out a run's character references and leads
  each drawn character back to its place in the text, `DesignPage` makes a page ready to draw with the stylesheets
  and images beside it, background images included, writing a linked sheet's `url()`s as full paths in the copy sent, `DrawnPage` finds elements, places for the caret, and the
  caret's steps in the map the renderer answers with, and `Renderer`,
  `RenderSession`, `PreviewQueue`, and `RendererLocation` start, ask, and find the renderer, after Depot's.
- `PageMake` is a Swift package, begun from Depot's `depot-render`: `pgmk`, a program that lays out and draws a page
  with raylib-swift and answers where every element and character went, so the design view can place a caret. It
  replaced HtmlRenderer; see its [README](PageMake/README.md) for its requests and limits. In
  `Sources/PageMake`, `StyleSheet` and `Selector` read CSS, `Cascade` works out each element's `Style` (its
  built-in stylesheet is CSS too), `PageLayout` lays the page out without raylib, walking it into a `Flow` (blocks,
  lines, list markers, images, floats) and laying out tables in `Tables` and each float and positioned box in a
  flow of its own, then placing positioned boxes in layers drawn over the page, `Fonts` reads the bundled fonts' metrics,
  `ImageFile` reads an image's kind and size from its header, and `Renderer` draws with raylib.
- `templates/` holds the site templates, Core 1 and Core 2: plain HTML and CSS, each under the Unlicense with its
  own `LICENSE`. They're starting points for a site and pages pgmk should draw close to a browser, so a change to
  one is a change to what the renderer is measured against. Nuvo doesn't offer them yet.
- `tests/Nuvo.Core.Tests` covers `Nuvo.Core`, and `tests/Nuvo.Gui.Tests` covers the app, driving its
  window off-screen with `Avalonia.Headless`, with `FakeRenderer` standing in for pgmk. Each new test project goes under `tests/`, named after the project
  it covers.
- `Nuvo.slnx` lists the projects, and `Directory.Build.props` holds the settings they share: .NET 10, nullable
  on, and warnings as errors.

The version comes from Git, through GitInfo: `GitInfo.txt` holds the base version, and its patch counts up with each
commit since the file last changed. Patches go in feature bands (`1xx`, `2xx`, ...): to start a band, change the
file to its first number, such as `0.1.200`.

Never commit build output (`bin/`, `obj/`, `TestResults/`, `artifacts/`).

## Build and Run

```sh
dotnet build Nuvo.slnx                       # no warnings; they're errors
dotnet test --project tests/Nuvo.Core.Tests  # all must pass
dotnet test --project tests/Nuvo.Gui.Tests
dotnet run --project Nuvo.Gui -- page.html   # the app, opening a page
(cd PageMake && swift build && swift test) # the renderer; it needs a display to draw
```

- Tests don't prove the app works. When a change affects what Nuvo shows or how it responds, run it and look.
  Without a desktop, start Xvfb on a free display, such as `:99`, and set `DISPLAY`; `import -window root`
  captures the screen and `xdotool` clicks and types. Say what you checked and what you couldn't.

## Golden Rules

### Design Process

- **Iterate**. A first design or name is a draft. Rebuild clumsy parts as understanding
  improves.
- **Ask when a decision is open**, and explain the reasoning behind what you suggest. A request that starts a
  discussion ("discuss", "brainstorm", a question) gets an answer, not code.
- **Keep it simple**. The simplest approach that does what a web designer needs wins.
- **Say what you're unsure of**: assumptions, unverified behavior, and what needs testing.

### Never Crash (Outranks Feature Work)

Nuvo opens pages nobody controls: hand-written HTML, the output of other editors and generators, pages saved
from the web, and files that only look like HTML. Broken markup is normal on the web, not an exception. A crash
closes the window and takes every unsaved change with it, so stability outranks features. Fix a crash before
building on top of it.

- **Treat any unhandled exception as a crash.** In C# the usual sources are the null-forgiving `!` on a value that
  can be null, `.First()`, `.Single()`, `.Parse` on outside text, an unchecked index or `Substring`, a direct cast,
  and a reachable `NotImplementedException`. None of them may depend on a file's contents, a path, or user input.
  Use `TryParse`, `FirstOrDefault`, bounds checks, and pattern matching instead.
- **Accept any markup.** Reading HTML never throws on content: unclosed tags, stray `</div>`s, bad nesting,
  unknown elements and attributes, odd encodings, and binary junk all open. What Nuvo can't design is still
  shown and edited as text.
- **Validate everything that crosses a boundary**: files (missing, unreadable, locked, huge, not text),
  command-line arguments, settings, and anything read from disk. Check sizes before reading a whole file into
  memory.
- **Catch where the work happens.** Each command, such as opening, saving, or a designer edit, handles its own
  failures, reports them, and leaves Nuvo running and the document as it was. A last-resort handler for
  unhandled exceptions is a safety net, not a way to skip handling errors where they happen.
- **Report failures explicitly** in the window, in plain words someone can act on. Don't swallow one, substitute
  a silent default, or show success for something that didn't happen.
- **Don't block the window.** Work that reads or writes files, or could take long on a big page, runs off
  Avalonia's thread and can't leave the window hung. HAP can take seconds on pathological markup, such as thousands
  of unclosed elements, and can't be stopped, so pages are read through `StructureQueue`: one read at a time, the
  newest text winning, after a pause in typing.
- **Walk trees without recursion.** Pages can nest elements thousands deep; use an explicit stack.
- **Draw in another process.** pgmk lays out and draws pages in a process of its own, so a page too long
  or too odd for it costs a picture, never the window, and its work stays off the window's thread. A renderer that
  can't be found, can't start, stops, or takes longer than `Renderer.Timeout` is reported in words, and started again
  with the next change; the last picture stays meanwhile.
- **Never fetch from the web to draw a page.** Opening a page saved from the web mustn't tell anyone. The design
  view sends pgmk only the stylesheets and images beside the page (`DesignPage`), read and found off the
  window's thread, and pgmk reads nothing but its requests and the image files they name.

### Never Lose Work

- **Saving writes the editor's text exactly**, through a temporary file that replaces the original only once it's
  written, so a failed save leaves the file as it was. A page is saved in the encoding it was opened in, with its
  byte-order mark if it had one, so a page opened and saved unchanged is byte for byte the same. Text the encoding
  can't hold is refused with a reason, never replaced with `?`.
- **A late result never lands on the wrong page.** Files are read and written off the window's thread; an open
  that finishes after a later one began, or after the page was typed in, isn't shown.
- **Keep the author's HTML.** A designer edit changes only the text it has to; everything else stays byte for
  byte, including whitespace, comments, attribute order and quoting, and markup Nuvo doesn't understand.
  Nuvo never reformats a page behind someone's back.
- **Every change is a change to the text**, typed or designed, so Undo takes it back. A designer edit is worked
  out in `Nuvo.Core` as a `TextEdit`, made only while the structure it was worked out from is current, and
  applied as one `Document.Replace`, which is one Undo. Keys typed in the design view wait in turn for the page
  to be read again after the one before, and are let go if the text changes some other way meanwhile.
- **What's drawn is never saved.** The design view sends pgmk a tree made from the page, and nothing
  the renderer answers finds its way back into the editor or a file.
- **HAP reads; it never writes.** Its own output doesn't reproduce a page exactly, so nothing Nuvo saves comes
  from it. Take only places from it, and check them against the text: `OuterLength` is wrong wherever an end tag
  is left out, and `EndNode` counts only when the text there really is that end tag.
- **Ask about unsaved changes** before closing or opening another document.

### What You See Is What You Mean

The design view is WYSIWYM, not WYSIWYG. Pages are written for many browsers and screens, none of which agree to the
pixel, so Nuvo doesn't chase one exact picture. It shows what the page means, drawn close enough to work by.

- **Edit meaning, not looks.** A designer edit says what text is: a heading, a paragraph, strong, emphasised, a
  link, a list. Nuvo writes the element that means it (`<h2>`, `<strong>`, `<em>`, `<a>`), never a `<font>` or an
  inline `style` that only imitates the look. Looks belong to the page's stylesheets.
- **Show what's there, even when it can't be drawn exactly.** pgmk draws what it knows and draws the rest as
  plain content (its [README](PageMake/README.md) lists what it leaves out). An element is always in the outline
  and the code, and can be chosen, whatever it looks like.
- **Near enough is the goal.** A page that looks a little different from a browser is pgmk's limit, not a bug.
  It's worth fixing when it misleads: when it hides content, misplaces what a click chooses, or shows a structure
  the page doesn't have.

### Design Language

Nuvo has a design language of its own. It borrows from the
[Venture Design Language](https://github.com/tonytins/VentureOS/tree/main/docs/design-language) where that has
proven to work, such as its color roles, its plain voice, and Roundhouse's title bar, and otherwise goes its own way.
When the two differ, follow Nuvo's and write the decision down here.

- The title bar is the toolbar, in Roundhouse's unified blue. It keeps only what's used constantly or shows what's
  in use; every other command goes in the menus.
- Window buttons follow the platform: macOS's own (the same style as VentureOS's) on macOS, and Windows-style
  everywhere else. macOS and Windows draw theirs beside the bar; on Linux, Nuvo draws minimize, maximize, and
  close at the bar's right end.
- Draw with named roles defined in one place in `App.axaml`, not with colors in code or scattered through XAML. A
  hex color is for something that must be exactly that color, and says why.
- Write what people read in a plain voice, after VentureOS's: say what happened, calmly, and give a remedy only
  when the reader couldn't work it out.
- Put words in the table, with a key in `TextKeys`, not in code: labels, menus, tooltips, and messages someone
  reads. Programmer errors stay in code.

### Tests and the words table

The table exists so its words, and later its translations, change without touching code, so changing them mustn't
break a test.

- Never copy the table's words into a test. Find a menu item or check a message by its key, with
  `Words.Get(TextKeys.…)`.
- Test Nuvo's side of the table, not CSTNet: every `TextKeys` key is in the table, the XAML names only real
  keys, a missing key shows itself, and the window shows words rather than keys.

### Code

- C# with nullable on and warnings as errors. `///` comments explain why, not what.
- Follow the [.NET guidelines skill](.agents/skills/dotnet-guidelines/SKILL.md) and [.editorconfig](.editorconfig)
  for style. Where they disagree with this file, this file wins.
- Keep `MainWindow` the glue. Logic that doesn't need a window goes in `Nuvo.Core`, with tests.
- Code that touches Avalonia runs on its thread. Tests that touch it run inside `TestApp.Run`, including ones that
  only call a static method on a window class.
- `App` catches exceptions nothing else handled, reports them in the status bar, and keeps the window open. That's
  the Never Crash rule's safety net; don't lean on it.
- A new test should fail without the change it covers. Check by breaking the code on purpose, then restore it by
  editing, not with `git checkout`.

### Dependencies

Approved: Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent2, Avalonia.Fonts.Inter, and
AvaloniaUI.DiagnosticsSupport (debug builds only); Avalonia.AvaloniaEdit and AvaloniaEdit.TextMate, for the Code
view; CSTNet; Html Agility Pack (HtmlAgilityPack), for reading HTML;
FluentIcons.Avalonia, for icons; GitInfo, for the version; and xunit.v3, Avalonia.Headless, and Avalonia.Skia for tests. For
`PageMake`: raylib-swift, and the Liberation fonts (SIL OFL 1.1), whose license sits beside them. The owner's own
packages (published by `tonytins`) are approved too. Anything else needs the owner's approval. Bump versions in a
change of their own.

## Keeping Docs Current

Describe only what works today. Update this file when the layout or the rules change, and the pages in
[docs](docs/README.md) and [CONTRIBUTING](CONTRIBUTING.md) when what they describe changes.

State breaking changes, dependency changes, and anything you couldn't verify in the commit message. If you notice a
risk outside your task, report it rather than fixing it quietly.

See [REVIEW.md](REVIEW.md) for the review checklist.

## Personal Configuration

Keep personal preferences and machine-specific guidance in git-ignored `*.local` files or directories, such as
`AGENTS.local.md`, rather than here. Check for relevant local guidance before starting work.
