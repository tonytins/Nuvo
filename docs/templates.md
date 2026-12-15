# Templates

`templates/` holds Blue Ribbon, the bundled site template. It is plain HTML and CSS, with no scripts or build step,
and it is released into the public domain under the Unlicense with its own `LICENSE`. Nuvo itself is under the
MPL-2.0, but a site made from the template owes nothing to anyone.

They do two jobs:

- **Starting point.** It opens with a header, a menu, sample text that says what to replace, and a footer.
- **A benchmark for pgmk,** in the spirit of [Acid2](https://en.wikipedia.org/wiki/Acid2): an ordinary page that uses
  the CSS real sites use, which pgmk should draw close to a browser. A change to a template changes what the
  renderer is measured against, so it's worth saying so in the commit.

Nuvo doesn't offer them as templates in the app yet.

## Blue Ribbon

```text
templates/blue-ribbon/
  index.html  about.html  404.html
  css/core.css          layout
  css/default.core.css  colors: dark, or light where the reader's system asks for it
  img/favicon.ico
```

A static site template without .NET or JavaScript. It has a sticky menu bar with the current page's link marked,
three pages that share their header and footer, and a two-column footer pinned to the bottom of the page.

What it tests:

- `position: sticky`, `relative`, and `absolute`, with the footer at the bottom of a positioned page
- `vh` units, for the content's minimum height and margins
- flexbox, in the footer's row and columns
- `prefers-color-scheme`, with dark colors by default and light ones in a media query
- `:hover`, kept in a rule of its own so a renderer that drops it keeps the rest
- `rgba()` colors, and a shadow blurred in `em`
- `align` and `width` attributes, which old pages lean on

## How pgmk draws it

| Template | Draws close to a browser? | What's off |
| --- | --- | --- |
| Blue Ribbon | Yes | Verdana is drawn in Liberation Sans, which is narrower, so lines break in other places. `:hover` isn't drawn. The menu bar stops below Nuvo's tabs rather than at the very top, and the colors follow Nuvo's light or dark look. |

To draw one, open it in Nuvo's Design view, or send it to pgmk as [PageMake's README](../PageMake/README.md)
describes. To compare, open the same page in Firefox and Safari at the same width.
