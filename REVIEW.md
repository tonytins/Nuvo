# Review Guide

Use this checklist when reviewing a change to Nuvo. It checks a designer that edits HTML in place. The rules it
checks against are in [AGENTS.md](AGENTS.md).

## Before reviewing

- Read the change description and the relevant code, tests, and docs.
- Identify what the change is meant to do for someone building a website.
- Run `dotnet build Nuvo.slnx` and every test project under `tests/`:
  `dotnet test --project tests/Nuvo.Core.Tests` and `dotnet test --project tests/Nuvo.Gui.Tests`.
- When the change affects what Nuvo shows or how it responds, run it and look. Report checks that couldn't be
  run.

## Review checklist

- Does the behavior match the stated intent, including empty files, broken markup, files that aren't HTML, and
  sizes at or past a limit?
- **Stability:** Can anything in the change crash Nuvo? Look for the null-forgiving `!`, `.First()`,
  `.Single()`, `.Parse` on outside text, unchecked indexes and `Substring`s, direct casts, and reachable
  `NotImplementedException`s on paths that a file, a path, or user input can reach.
- **Markup:** Does reading HTML still accept anything, unclosed, misnested, or unknown, without throwing? Is what
  Nuvo can't design still shown and editable as text?
- **Failures:** Is every new failure reported in the window, in plain words, with Nuvo still running and the
  document as it was? Is anything swallowed, replaced with a silent default, or shown as a success? Does the
  change lean on the last-resort handler instead of handling errors where they happen?
- **Failure tests:** Does every new kind of failure have a focused test that triggers it and proves the report
  and state behavior?
- **Boundaries:** Are files, command-line arguments, and settings validated before use? Are sizes checked before a
  whole file is read into memory?
- **Responsiveness:** Can the change hang the window, or show a late result for the wrong document? Does reading
  a page's structure still go through `StructureQueue`? Does anything recurse over a page's elements? Does the
  design view still draw in pgmk's process, with its requests and answers off the window's thread?
- **Design view:** Does drawing still send only the page's tree and files beside it, and never fetch from the web?
  Is anything the renderer answers written into the page? Is a renderer that's missing or fails still reported?
- **HAP:** Is anything written from HAP's output? Is every place taken from HAP checked against the text?
- **Work:** Can the change lose someone's work? Does saving still write the text exactly, in the page's own
  encoding, and leave the file as it was when it fails? Is every edit a change to the text that Undo takes back? Are unsaved changes still asked
  about?
- **Faithfulness:** Does a designer edit change only the text it has to? Are whitespace, comments, attribute order
  and quoting, and unknown markup kept byte for byte? Is it worked out from a structure read from the text as it
  is now, and refused, not guessed, when it isn't?
- **Design Language:** Does new interface draw with the roles in `App.axaml`, put its words in the table, and speak
  in a plain voice? Do window buttons still follow the platform? Does the toolbar keep only what's used constantly, with the rest in the
  menus?
- **Words in tests:** Does a test copy the table's words, or re-test CSTNet, rather than check Nuvo by its keys?
- **Placement:** Does logic that doesn't need a window live in `Nuvo.Core`, with tests? Does `Nuvo.Core`
  still avoid Avalonia?
- **Threads:** Does code that touches Avalonia run on its thread, tests included?
- **Dependencies:** Are new packages or version bumps called out, approved, and kept in a change of their own?
- **Tests:** Do focused tests cover the change, and would a new test fail without it?
- **Compatibility:** Does a format or compatibility change have a focused read/write or migration test? Can older
  Nuvo input still be read, or does the change have a version boundary that preserves safe behavior?
- **Docs:** Are AGENTS.md and the pages in `docs/` updated where the layout or the rules changed, and do the docs
  describe only what works?

## Writing review comments

- Report concrete correctness, stability, data-loss, or missing-test concerns; don't block on style.
- Make each comment specific and actionable: the smallest relevant location, the impact, and a useful next step.
- Prioritize findings by impact:
  - **Blocking**: crashes Nuvo, loses or damages someone's page, or stops it building.
  - **High**: breaks opening, editing, or saving, rewrites markup the author didn't touch, or lets outside input
    reach code that can throw unhandled.
  - **Medium**: a limited but meaningful behavior or reliability issue, or docs describing something that isn't
    true.
  - **Low**: a small edge case or non-blocking improvement.
- If no actionable issues remain, say so and note any important checks that weren't run.
