# Templates

`templates/` holds two site templates, Core 1 and Core 2. Each is plain HTML and CSS, with no scripts or build
step, and each is released into the public domain under the Unlicense, with its own `LICENSE`. Nuvo itself is under
the MPL-2.0, but a site made from a template owes nothing to anyone.

They do two jobs:

- **Starting points.** Each opens with a header, a menu, sample text that says what to replace, and a footer.
- **Benchmarks for pgmk,** in the spirit of [Acid2](https://en.wikipedia.org/wiki/Acid2): ordinary pages that use
  the CSS real sites use, which pgmk should draw close to a browser. A change to a template changes what the
  renderer is measured against, so it's worth saying so in the commit.

Nuvo doesn't offer them as templates in the app yet.

## Core 1

```text
templates/core1/
  index.html
  css/core/core.css          layout
  css/core/device.css        empty media queries, one per kind of screen
  css/core/default.core.css  colors, and the logo
  img/logo.png
```

An HTML5 template in the style of 2010s sites: a fixed logo box overlapping a fixed, shadowed menu bar, centred
content between a minimum and maximum width, and a footer. It's the page of the Core challenge, which brought pgmk
up to drawing it close to Firefox and Safari.

What it tests:

- `float` and `clear`, with shrink-to-fit widths and lines shortened beside floats
- `position: fixed` and `z-index`, with two boxes layered over each other
- `box-shadow` with two shadows and blur
- `background-image` from a linked stylesheet, whose `url()` is relative to the sheet
- `min-width`, `max-width`, percentage widths, and `margin: 0 auto`
- `@media` queries and `@viewport`, an at-rule browsers no longer read
- a byte-order mark at the start of the file, and `xmlns` on `<html>`
- scripts it names that aren't there, which browsers skip

## Core 2

```text
templates/core2/
  index.html  about.html  404.html
  css/core.css          layout
  css/default.core.css  colors: dark, or light where the reader's system asks for it
  img/favicon.ico
```

A static rewrite of [Core2](https://github.com/tonytins/core2), a Blazor WebAssembly template, without .NET or
JavaScript. It has a sticky menu bar with the current page's link marked, three pages that share their header and
footer, and a two-column footer pinned to the bottom of the page.

What it tests:

- `position: sticky`, `relative`, and `absolute`, with the footer at the bottom of a positioned page
- `vh` units, for the content's minimum height and margins
- flexbox, in the footer's row and columns
- `prefers-color-scheme`, with dark colors by default and light ones in a media query
- `:hover`, kept in a rule of its own so a renderer that drops it keeps the rest
- `rgba()` colors, and a shadow blurred in `em`
- `align` and `width` attributes, which old pages lean on

## How pgmk draws them

| Template | Draws close to a browser? | What's off |
| --- | --- | --- |
| Core 1 | Yes | A fixed box is drawn where it is on an unscrolled page, so it scrolls away. |
| Core 2 | Partly | pgmk doesn't read `vh` units or flexbox, so the footer's columns stack, and the footer sits over the content instead of below it. It applies every `@media` block that may be for screens, so it draws the light colors. `sticky` is drawn as `relative`. |

To draw one, open it in Nuvo's Design view, or send it to pgmk as [PageMake's README](../PageMake/README.md)
describes. To compare, open the same page in Firefox and Safari at the same width.
