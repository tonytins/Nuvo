# Project Guidelines

Nuvo is a website designer. It edits `.html` files by changing their text in place, and its Design view is WYSIWYM:
it shows what a page means, drawn close to a browser, not a browser's exact picture.

This file holds the rules every change follows. The explanations are in `docs/`; read the page for the work at
hand rather than all of them.

| Working on | Read |
| --- | --- |
| Anything in `Nuvo.Gui`, `Nuvo.Core`, or `PageMake`, or finding where something lives | [docs/architecture.md](docs/architecture.md) |
| Why a rule below exists, or a case it doesn't settle | [docs/principles.md](docs/principles.md) |
| Interface: layout, colors, words, or messages | [Hudson](https://github.com/tonytins/hudson-design-language/blob/main/docs/README.md), then [Interface](docs/architecture.md#interface) for what's Nuvo's own |
| `templates/`, or pgmk's layout and drawing | [docs/templates.md](docs/templates.md) and [PageMake/README.md](PageMake/README.md) |
| Building, checking a change, or what a change needs | [CONTRIBUTING.md](CONTRIBUTING.md) |
| Reviewing | [REVIEW.md](REVIEW.md) |

## Layout

- `Nuvo.Gui`: the app, in C# with Avalonia (.NET 10). `MainWindow` is the glue.
- `Nuvo.Core`: everything that doesn't need a window. It never references Avalonia.
- `PageMake`: `pgmk`, the Swift renderer the Design view draws with, in a process of its own.
- `templates/`: Blue Ribbon, the site template under the Unlicense that doubles as pgmk's benchmark.
- `tests/`: one test project per project it covers, named after it.
- `deploy/`: the packages, made with PupNet Deploy. `Nuvo.Gui/Assets/icons/`: the icon, drawn from `nuvo.svg`.
- `docs/`: the explanations. `GitInfo.txt`: the base version. `dotnet-tools.json`: the local tools, Stryker.NET
  and PupNet Deploy.

Never commit build output (`bin/`, `obj/`, `TestResults/`, `artifacts/`, `StrykerOutput/`).

## Build and Run

```sh
dotnet build Nuvo.slnx                       # no warnings; they're errors
dotnet test --project tests/Nuvo.Core.Tests  # all must pass
dotnet test --project tests/Nuvo.Gui.Tests
(cd tests/Nuvo.Core.Tests && dotnet tool run dotnet-stryker)  # mutation testing, after dotnet tool restore
dotnet run --project Nuvo.Gui -- page.html   # the app, opening a page
(cd PageMake && swift build && swift test)   # the renderer; it needs a display to draw
```

Tests don't prove the app works. When a change affects what Nuvo shows or how it responds, run it and look. Say
what you checked and what you couldn't.

When verification is relevant, report each level separately:

- Build and test results show that the commands completed.
- A running Nuvo process shows that the app started.
- A visible page shows that Nuvo rendered a page and responded to the checked interaction.
- A pgmk check shows that the renderer worked for the tested page.
- An unchecked desktop, platform, or interaction is not reported as verified.

The version comes from GitInfo: `GitInfo.txt`'s version, its patch counting up with each commit since the file last
changed. Patches go in feature bands (`1xx`, `2xx`, ...); start a band by changing the file to its first number.

## Golden Rules

### Design Process

- **Iterate.** A first design or name is a draft. Rebuild clumsy parts as understanding improves.
- **Ask when a decision is open**, and explain the reasoning behind what you suggest. A request that starts a discussion ("discuss", "brainstorm", a question) gets an answer, not code.
- **Do one thing.** Give each program, function, type, command, or interface one clear purpose. Split separate jobs instead of growing an old one with unrelated options.
- **Make the pieces work together.** Prefer clear boundaries, simple inputs and outputs, and composition over monolithic machinery. Keep output free of extras and don't require interaction when composition can work.
- **Start small and try it.** Build a prototype early, keep it portable and understandable, and rebuild the clumsy parts. Prefer reuse and plain formats over local efficiency or custom interfaces that trap the work.
- **Keep it simple.** When approaches meet the same need, prefer the one with fewer parts, assumptions, and special cases. Don't mistake less code or a direct first version for simplicity: choose the shape that is easiest to understand, change, and get right, such as an interface that keeps policy apart from mechanism or a table in place of a branch chain. Keep complexity when a real requirement needs it; don't add machinery for a feature the project doesn't need yet.
- **Say what you're unsure of**: assumptions, unverified behavior, and what needs testing.

### Reduce Cognitive Complexity

- Write code so a reader can understand its behavior without carrying excessive detail in mind.
- Make the flow of behavior easy to follow; avoid unnecessary nesting, hidden control flow, or compressed logic that forces readers to reconstruct what happens.
- Keep necessary complexity visible rather than disguising it through indirection or shorter syntax.
- Refactor when the result is easier to understand in context, not merely shorter or different, and preserve behavior.

### Never Crash (Outranks Feature Work)

Nuvo opens pages nobody controls. A crash takes every unsaved change with it, so fix a crash before building on it.

- No unhandled exception may depend on a file's contents, a path, or user input: no null-forgiving `!` on what can be null, `.First()`, `.Single()`, `.Parse` on outside text, unchecked indexes or `Substring`s, direct casts, or reachable `NotImplementedException`s. Use `TryParse`, `FirstOrDefault`, bounds checks, and pattern matching.
- Reading HTML never throws on content. What Nuvo can't design is still shown and edited as text.
- Validate files, arguments, settings, and anything from disk. Check sizes before reading a whole file.
- Each command handles its own failures, reports them in the window in plain words, and leaves Nuvo running and the document as it was. Never swallow a failure, substitute a silent default, or show a false success. `App`'s handler is a safety net; don't lean on it.
- A new kind of failure needs a focused test that triggers it and proves that Nuvo reports it and preserves its state.
- Don't block the window. Files and slow work go off Avalonia's thread. Pages are read through `StructureQueue`.
- Walk trees with an explicit stack, never recursion.
- pgmk draws in its own process; a renderer that's missing, fails, or times out is reported and restarted.
- Never fetch from the web to draw a page. pgmk gets only the stylesheets and images beside the page.

### Never Lose Work

- Saving writes the editor's text exactly, through a temporary file, in the encoding it was opened in, byte-order mark included. Text the encoding can't hold is refused with a reason, never replaced with `?`.
- A late result never lands on the wrong page.
- A designer edit changes only the text it has to: whitespace, comments, attribute order and quoting, and unknown markup stay byte for byte. Never reformat a page.
- Every change is a change to the text: a designer edit is one `TextEdit` from `Nuvo.Core`, made only while its structure is current, applied as one `Document.Replace`, so one Undo takes it back.
- What's drawn is never saved: nothing pgmk answers goes into the editor or a file.
- HAP reads; it never writes. Take only places from it, checked against the text: `OuterLength` is wrong where an end tag is left out, and `EndNode` counts only when the text there is that end tag.
- Ask about unsaved changes before a page's tab or the window closes. Opening a page never replaces work: it gets a tab of its own.

### What You See Is What You Mean

- Edit meaning, not looks: write `<h2>`, `<strong>`, `<em>`, `<a>`, never `<font>` or an inline `style` that
  imitates a look.
- Every element is in the code, and can be chosen from it, however pgmk draws it.
- Near enough to a browser is the goal. Fix a difference when it misleads: hidden content, a click on the wrong
  element, or a structure the page doesn't have.

### Voice

Trust the reader. Lead with the outcome or decision, explain only what matters, and stop. Use clear, direct language
and avoid padding.

- State what happened. Don't add a reason when the fact already says it.
- Give a remedy only when it is not obvious and the reader needs it.
- Explain uncertainty and trade-offs when they affect a decision.
- Keep questions for decisions the reader must make.
- Don't make software or an agent talk about itself.

### Credits

Document software in its own terms. Describe what it does and why it exists without repeatedly naming larger works
that inspired it.

- If another work is a meaningful inspiration, give it credit once in a dedicated `Credits` section or changelog.
- Do not repeat that credit throughout documentation or code unless it remains necessary for context.
- Credit directly derived code at the relevant place, such as beside the implementation in a comment.
- Credit a comparison or adaptation separately when it is useful for understanding an edge case or a direct relationship to the larger work.

### Visual Checks

If DistroBox, Docker, or Apple Container are available, run visual checks on ``pgmk`` (which needs a display, even though its window stays hidden) or Nuvo within a container, on a display number that's free.

```sh
Xvfb :99 -screen 0 1280x800x24 -nolisten tcp &
export DISPLAY=:99
```

If none of these environments are available, stop and say so.

## Design Language

Nuvo follows the [Hudson Design Language](https://github.com/tonytins/hudson-design-language/blob/main/docs/README.md).
Where Nuvo differs on purpose, Nuvo's rules come first, and the difference is written in
[Interface](docs/architecture.md#interface).

- The title bar is the toolbar, in the neutral `barBg`, with only what's used constantly; the rest goes in menus.
- Window buttons follow the platform; on Linux, Nuvo draws them at the bar's right end.
- Draw with the named roles in `App.axaml` and the sizes in `Tokens`. A hex color is for something that must be exactly that color, and
  says why.
- Words someone reads go in the table, `uitext/english.dir/_100_nuvo.cst`, with a key in `TextKeys`. Programmer
  errors stay in code.

## Code and Tests

- C# with nullable on and warnings as errors. `///` comments explain why, not what.
- Follow the [.NET guidelines skill](.agents/skills/dotnet-guidelines/SKILL.md) and [.editorconfig](.editorconfig).
  Where they disagree with this file, this file wins.
- Keep `MainWindow` the glue. Logic that doesn't need a window goes in `Nuvo.Core`, with tests.
- Code that touches Avalonia runs on its thread. Tests that touch it, even a static method on a window class, run
  inside `TestApp.Run`.
- `CssRules` and `CssSelector` in `Nuvo.Core` follow pgmk's `StyleSheet` and `Selector`: change them together.
- A new test should fail without the change it covers. Check by breaking the code on purpose, then restore it by
  editing, not with `git checkout`.
- A format or compatibility change needs a focused read/write or migration test. Preserve old Nuvo input where
  possible; make a format version change only for a change older readers cannot safely read.
- Never copy the words table's words into a test: find them by key, with `Words.Get(TextKeys.…)`. Test Nuvo's side
  of the table, not CSTNet.

## Dependencies

Approved: Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent2, Avalonia.Fonts.Inter, and
AvaloniaUI.DiagnosticsSupport (debug builds only); Avalonia.AvaloniaEdit and AvaloniaEdit.TextMate; CSTNet; Html
Agility Pack (HtmlAgilityPack); FluentIcons.Avalonia; GitInfo; NLog (in `Nuvo.Gui` only); xunit.v3,
Avalonia.Headless, and Avalonia.Skia for tests; Stryker.NET (dotnet-stryker), a local tool for mutation
testing; and PupNet Deploy (KuiperZone.PupNet), a local tool for packaging. For `PageMake`: raylib-swift, swift-log, and the Liberation fonts (SIL OFL 1.1), whose license sits beside
them.
Tony Bark's packages (published by `tonytins`) are approved too. The maintainer approves anything else and
sets roadmap scope. Package version bumps belong in a change of their own and must be called out in the summary
or commit message.

## Keeping Docs Current

Describe only what works today. When a change makes a doc untrue, fix it in the same change: this file for the
rules, [docs/architecture.md](docs/architecture.md) and this file's Layout for where things live,
[docs](docs/README.md) for what they explain, [CONTRIBUTING](CONTRIBUTING.md) for building
and checking, [docs/roadmap.md](docs/roadmap.md) for where Nuvo is headed, and
[PageMake/README.md](PageMake/README.md) for what pgmk reads and draws. The maintainer decides scope and release
milestones.

Write docs and code comments in Nuvo's own terms. Credit inspirations once in a dedicated Credits section or
changelog, then describe Nuvo itself. Credit a directly derived implementation beside that code. As with the voice,
trust the reader: someone familiar with the relevant work can recognize its influence without repeated mention.

State breaking changes, dependency changes, and anything you couldn't verify in the commit message. If you notice a
risk outside your task, report it rather than fixing it quietly.

## Personal Configuration

Keep personal preferences and machine-specific guidance in git-ignored `*.local` files or directories, such as
`AGENTS.local.md`, rather than here. Check for relevant local guidance before starting work.
