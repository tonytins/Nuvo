# Principles

Three rules shape every change to Nuvo. When one rule and a feature pull different ways, the rule wins.

## Never crash

Nuvo opens pages nobody controls: hand-written HTML, the output of other editors and generators, pages saved from
the web, and files that only look like HTML. Broken markup is normal on the web, not an exception. A crash closes
the window and takes every unsaved change with it, so stability outranks features, and a crash is fixed before
anything is built on top of it.

- **Any unhandled exception is a crash.** In C#, the usual causes are the null-forgiving `!`, `.First()`,
  `.Single()`, `.Parse` on outside text, an unchecked index or `Substring`, a direct cast, and a reachable
  `NotImplementedException`. None of them may depend on a file's contents, a path, or what someone types. Nuvo
  uses `TryParse`, `FirstOrDefault`, bounds checks, and pattern matching instead.
- **Any markup opens.** Unclosed tags, stray end tags, bad nesting, unknown elements, odd encodings, and binary
  junk all open. What Nuvo can't design is still shown and edited as text.
- **Everything from outside is checked first.** Files can be missing, unreadable, locked, huge, or not text, and
  command-line arguments and settings can be anything. Sizes are checked before a whole file is read.
- **Each command handles its own failures.** Opening, saving, and every designer edit report what went wrong in
  the window, in plain words, and leave Nuvo running and the page as it was. Nothing is swallowed, replaced with a
  quiet default, or shown as a success. `App` catches anything that slips through, but that's a safety net, not a
  plan.
- **The window never hangs.** Reading and writing files, and anything slow on a big page, runs off the window's
  thread. Html Agility Pack can take seconds on pathological markup and can't be stopped, so pages are read
  through `StructureQueue`: one read at a time, the newest text winning, after a pause in typing.
- **Trees are walked without recursion.** Pages can nest elements thousands deep, so Nuvo walks them with an
  explicit stack.
- **Drawing happens in another process.** pgmk draws pages in a process of its own. A page too long or too odd
  for it costs a picture, never the window. A renderer that can't be found, can't start, stops, or takes too long
  is reported in words and started again with the next change, and the last picture stays meanwhile.
- **Nothing is fetched from the web.** Opening a page saved from the web mustn't tell anyone. The Design view
  sends pgmk only the stylesheets and images beside the page, and pgmk reads nothing but its requests and the
  image files they name.

## Never lose work

- **Saving writes the editor's text exactly.** It writes to a temporary file that replaces the original only once
  it's complete, so a failed save leaves the file as it was. A page is saved in the encoding it was opened in,
  byte-order mark included, so a page opened and saved unchanged is the same byte for byte. Text the encoding
  can't hold is refused with a reason, never replaced with `?`.
- **A late result never lands on the wrong page.** An open that finishes after a later one began, or after the
  page was typed in, isn't shown.
- **The author's HTML is kept.** A designer edit changes only the text it has to. Whitespace, comments, attribute
  order and quoting, and markup Nuvo doesn't understand stay byte for byte. Nuvo never reformats a page behind
  someone's back.
- **Every change is a change to the text,** typed or designed, so Undo takes it back. A designer edit is worked
  out as one `TextEdit`, made only while the structure it came from is still current, and applied as one change.
  Keys typed in the Design view wait their turn, and are dropped if the text changes some other way meanwhile.
- **What's drawn is never saved.** Nothing pgmk answers finds its way into the editor or a file.
- **Html Agility Pack reads; it never writes.** Its output doesn't reproduce a page exactly, so Nuvo takes only
  places from it, and checks each against the text. Its `OuterLength` is wrong wherever an end tag is left out,
  and its `EndNode` counts only when the text there really is that end tag.
- **Unsaved changes are asked about** before a page's tab or the window closes. Opening a page gives it a tab of
  its own, so it never replaces work.

## What you see is what you mean

The Design view is [WYSIWYM](https://en.wikipedia.org/wiki/WYSIWYM), not WYSIWYG. Pages are written for many
browsers and screens, none of which agree to the pixel, so Nuvo doesn't chase one exact picture. It shows what the
page means, drawn close enough to work by.

- **Edit meaning, not looks.** A designer edit says what text is: a heading, a paragraph, strong, emphasized, a
  link, a list. Nuvo writes the element that means it, such as `<h2>`, `<strong>`, `<em>`, or `<a>`, never a
  `<font>` or an inline `style` that only imitates the look. Looks belong in the page's stylesheets.
- **Show what's there, even when it can't be drawn exactly.** pgmk draws what it knows, and draws the rest as
  plain content; its [README](../PageMake/README.md) lists what it leaves out. Every element is in the outline and
  the code, and can be chosen, whatever it looks like.
- **Near enough is the goal.** A page that looks a little different from a browser is pgmk's limit, not a bug.
  It's worth fixing when it misleads: when it hides content, puts a click on the wrong element, or shows a
  structure the page doesn't have. The [templates](templates.md) are how "near enough" gets measured.
