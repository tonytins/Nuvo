# Project Guidelines

## Project Structure

OmniPage (a working title) is a website designer in the spirit of FrontPage and Dreamweaver. Its look comes from
Roundhouse, VentureOS's IDE, unified blue toolbar included. It edits `.html` files the way Roundhouse and
[Depot](https://github.com/tonytins/Depot) edit `.uix` files: by changing the document's text in place.

It's a bare skeleton so far. The layout below is what exists today; update it as the project grows.

- `OmniPage.Gui` is the app, in C# with Avalonia (.NET 10), for Linux, macOS, and Windows. `Program` starts it,
  `App.axaml` holds the theme, and `MainWindow` is the window.
- `OmniPage.Core` is for logic that doesn't need a window, such as reading and editing HTML. It references
  nothing but the BCL and approved packages, never Avalonia.
- `OmniPage.slnx` lists both projects.

There are no tests yet. When the first ones arrive, put them under `tests/`, one project per project they cover.

Never commit build output (`bin/`, `obj/`, `TestResults/`, `artifacts/`).

## Build and Run

```sh
dotnet build OmniPage.slnx                 # no warnings
dotnet run --project OmniPage.Gui          # the app
```

- Tests don't prove the app works. When a change affects what OmniPage shows or how it responds, run it and look.
  Without a desktop, start Xvfb on a free display, such as `:99`, and set `DISPLAY`; `import -window root`
  captures the screen and `xdotool` clicks and types. Say what you checked and what you couldn't.

## Golden Rules

### Design Process

- **Iterate**. A first design or name is a draft, OmniPage's name included. Rebuild clumsy parts as understanding
  improves.
- **Ask when a decision is open**, and explain the reasoning behind what you suggest. A request that starts a
  discussion ("discuss", "brainstorm", a question) gets an answer, not code.
- **Keep it simple**. The simplest approach that does what a web designer needs wins.
- **Say what you're unsure of**: assumptions, unverified behavior, and what needs testing.

### Never Crash (Outranks Feature Work)

OmniPage opens pages nobody controls: hand-written HTML, the output of other editors and generators, pages saved
from the web, and files that only look like HTML. Broken markup is normal on the web, not an exception. A crash
closes the window and takes every unsaved change with it, so stability outranks features. Fix a crash before
building on top of it.

- **Treat any unhandled exception as a crash.** In C# the usual sources are the null-forgiving `!` on a value that
  can be null, `.First()`, `.Single()`, `.Parse` on outside text, an unchecked index or `Substring`, a direct cast,
  and a reachable `NotImplementedException`. None of them may depend on a file's contents, a path, or user input.
  Use `TryParse`, `FirstOrDefault`, bounds checks, and pattern matching instead.
- **Accept any markup.** Reading HTML never throws on content: unclosed tags, stray `</div>`s, bad nesting,
  unknown elements and attributes, odd encodings, and binary junk all open. What OmniPage can't design is still
  shown and edited as text.
- **Validate everything that crosses a boundary**: files (missing, unreadable, locked, huge, not text),
  command-line arguments, settings, and anything read from disk. Check sizes before reading a whole file into
  memory.
- **Catch where the work happens.** Each command, such as opening, saving, or a designer edit, handles its own
  failures, reports them, and leaves OmniPage running and the document as it was. A last-resort handler for
  unhandled exceptions is a safety net, not a way to skip handling errors where they happen.
- **Report failures explicitly** in the window, in plain words someone can act on. Don't swallow one, substitute
  a silent default, or show success for something that didn't happen.
- **Don't block the window.** Work that reads or writes files, or could take long on a big page, runs off
  Avalonia's thread and can't leave the window hung.

### Never Lose Work

- **Saving writes the editor's text exactly**, through a temporary file that replaces the original only once it's
  written, so a failed save leaves the file as it was.
- **Keep the author's HTML.** A designer edit changes only the text it has to; everything else stays byte for
  byte, including whitespace, comments, attribute order and quoting, and markup OmniPage doesn't understand.
  OmniPage never reformats a page behind someone's back.
- **Every change is a change to the text**, typed or designed, so Undo takes it back.
- **Ask about unsaved changes** before closing or opening another document.

### Follow the Venture Design Language

OmniPage follows the [Venture Design Language](https://github.com/tonytins/VentureOS/tree/main/docs/design-language)
as an app outside VentureOS, a cousin of Roundhouse and Depot rather than one of the family: its structure, roles,
behavior, and voice, in its own paint.

- The title bar is the toolbar, in Roundhouse's unified blue. It keeps only what's used constantly or shows what's
  in use; every other command goes in the menus.
- Draw with named roles defined in one place in `App.axaml`, not with colors in code or scattered through XAML. A
  hex color is for something that must be exactly that color, and says why.
- Write what people read in the Design Language's plain voice.

### Code

- C# with nullable on. `///` comments explain why, not what.
- Follow the [.NET guidelines skill](https://github.com/tonytins/VentureOS/tree/main/.agents/skills/dotnet-guidelines)
  for style. Where it disagrees with this file, this file wins.
- Keep `MainWindow` the glue. Logic that doesn't need a window goes in `OmniPage.Core`, with tests.
- Code that touches Avalonia runs on its thread, tests included.
- A new test should fail without the change it covers. Check by breaking the code on purpose, then restore it by
  editing, not with `git checkout`.

### Dependencies

Approved: Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent2, Avalonia.Fonts.Inter, and
AvaloniaUI.DiagnosticsSupport (debug builds only); CSTNet. The owner's own packages (published by `tonytins`) are
approved too. Anything else, including an HTML parser, needs the owner's approval. Bump versions in a change of
their own.

## Keeping Docs Current

Describe only what works today. Update this file when the layout or the rules change.

State breaking changes, dependency changes, and anything you couldn't verify in the commit message. If you notice a
risk outside your task, report it rather than fixing it quietly.

See [REVIEW.md](REVIEW.md) for the review checklist.

## Personal Configuration

Keep personal preferences and machine-specific guidance in git-ignored `*.local` files or directories, such as
`AGENTS.local.md`, rather than here. Check for relevant local guidance before starting work.
