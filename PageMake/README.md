# PageMake

PageMake's program, `pgmk`, lays out and draws a page for Nuvo's design view with
[raylib-swift](https://github.com/tonytins/raylib-swift), writes the picture as a PNG, and reports as JSON where it
drew every element and every character. That map is what lets the design view say which element and which character
are under the mouse.

It draws blocks, lines of text, lists, tables, and images, styled by CSS, the page's own and a built-in stylesheet.
Nuvo's design view draws with it.

It runs in its own process, so a page that's too much for it costs a picture, not Nuvo's window. It never reads
anything from the web: it draws only what the request carries, and the image files it names.

It needs a display, even though its window stays hidden, since raylib needs one to draw. Without a desktop, run it
on a virtual display such as Xvfb.

## Building

```sh
swift build -c release   # .build/release/pgmk
swift test
```

On Linux, install the X11 and GL development headers raylib-swift's README lists. The fonts it draws with are
resources of the `PageMake` target, so its bundle, `PageMake_PageMake.bundle` on macOS and
`PageMake_PageMake.resources` on Linux, must stay beside the program.

Nuvo finds it through `PGMK` when that's set, then beside Nuvo, then as a build in this folder
(the newer of `.build/release` and `.build/debug`), then on the `PATH`.

## Requests

```sh
pgmk [--serve]
```

It reads one JSON request per line from standard input, and answers each with one line on standard output,
`{"map": {...}}` or `{"error": "..."}`, a sentence saying what's wrong. A request that fails is answered with its
error, and the next line is read as usual. Blank lines are skipped. It runs until standard input ends. `--serve` is
accepted, and is what it always does.

| Field | |
| --- | --- |
| `nodes` | The page: its elements and runs of text, in the order they're written. Required. |
| `stylesheets` | The text of each stylesheet a `<link rel="stylesheet">` names, by the link's place in `nodes`, as a string: `{"4": "p { color: red }"}`. Nuvo reads them; a link without one is left out. |
| `images` | The full path of each image an `<img>` names, by the image's place in `nodes`, as a string: `{"7": "/site/logo.png"}`. Nuvo finds them beside the page; an image without one is drawn as a placeholder. |
| `backgroundImages` | The full path of each file a `background-image`'s `url()` names, by the address as it's written between the parentheses, without quotes: `{"img/sky.png": "/site/img/sky.png"}`. Nuvo finds them beside the page, and writes a linked stylesheet's addresses, which are relative to the sheet, as full paths in the text it sends. A background image without one isn't drawn. |
| `width` | How wide to lay the page out, in pixels, from 1 to 8192. Required. |
| `top` | How far down the page the picture starts: how far it's scrolled. Defaults to 0. |
| `coveredTop` | How much of the picture's top something is drawn over, such as Nuvo's tabs, in pixels. Boxes that stick to the top stop below it. Defaults to 0. |
| `height` | How tall the picture is, from 1 to 8192: the part of the page that shows, which `vh` is a share of. Required. |
| `output` | Where to write the PNG. Required. |
| `looks` | `true` to have the map say how the text looks (`looks` in the map). Nuvo asks once for each version of a page, not at every scroll, since they're work to find and add to every answer. Defaults to `false`. |
| `colorScheme` | The look the page is drawn in, `"light"` or `"dark"`, for its stylesheets' `prefers-color-scheme`. Nuvo sends its own. Defaults to `"light"`. |

Each node is an element, `{"name": "p", "attributes": {"class": "note"}}`, or a run of text, `{"text": "Café"}`, with
character references already worked out in both. An element's attributes are named in lower case, the first of two
with one name winning. Either can have a `parent`: the node it's in, by its place in the list. A parent always comes
before what's in it, and is an element. pgmk never reads HTML itself; Nuvo does, and sends the tree.

```json
{"nodes": [{"name": "body"}, {"name": "p", "attributes": {"style": "color: navy"}, "parent": 0}, {"text": "Hello", "parent": 1}], "width": 800, "height": 600, "output": "/tmp/page.png"}
```

## Styles

Each element's style comes from CSS's cascade: the built-in stylesheet, then what HTML's old attributes ask for,
then the page's `<style>` elements and linked stylesheets in the order it has them, then `style` attributes, with
`!important` above each. The old attributes read are `bgcolor`; `text` on `body`; `<font color size face>`; `width`
and `height` on tables, cells, rows, images, and rules; `align` on blocks, cells, rows, tables, and rules,
and `left` or `right` on images and tables, which float them; `clear` on `<br>`; `valign`
and `nowrap` on cells and rows; `border`, `cellpadding`, `cellspacing`, and `bordercolor` on tables; `border` on
images; `color`, `noshade`, and `size` on rules; `type` on lists and their items; and `hidden`.

- **Selectors:** type, class, id, `*`, and `:link`, joined by descendant and child combinators. A selector with
  anything else, such as `[href]`, `:hover`, `::before`, or `+`, is dropped, and with it its whole list, as browsers
  drop a list with a selector they can't read. Classes and ids match whatever their case, as in quirks mode.
- **At-rules:** `@media` applies when it may be for a screen: `prefers-color-scheme` is checked against the request's
  look, and other features, such as `min-width`, are taken as true. A query that starts with `not` doesn't apply.
  `media` on a `<style>` or `<link>` is read the same way.
  `@import`, `@font-face`, and the rest are skipped.
- **Properties:** `display` (`none`, block, inline, `list-item`, `flex`, and the table values); `flex`, `flex-grow`,
  `flex-shrink`, `flex-basis`, `flex-flow`, `flex-direction`, and `flex-wrap`; `justify-content`, `align-items`,
  and `align-self`; `gap`, `row-gap`, and `column-gap`, and their old `grid-` names, in flex containers; `color`,
  `background-color`, `background-image` (a `url()`), `background-repeat`, and `background`'s color, image, and
  repeat; `font-family`, `font-size`, `font-weight`, `font-style`, `font`, and
  `line-height`; `text-decoration`; `text-align`, with browsers' `-webkit-center` and its kin, which move blocks too;
  `white-space`; `list-style-type` and `list-style`'s type; `margin`, `padding`, and `border` and their sides;
  `width`, `min-width`, `max-width`, and `height` and `min-height` in pixels, and an image's `max-height`; `float` and
  `clear`;
  `position`, `top`, `right`, `bottom`, `left`, and `z-index`; `box-shadow`; `border-spacing`; and `vertical-align` on cells. Anything else is
  skipped.
- **Units:** CSS's absolute units, `em`, `rem`, `%`, and shares of the part of the page that shows, the request's
  `width` and `height`: `vh`, `vw`, `vmin`, `vmax`, and the small, large, and dynamic ones, such as `dvh`. A height
  given as a share of its block's holds nothing, and neither does `calc()`.
- **Fonts:** the Liberation fonts (SIL OFL 1.1), Serif, Sans, and Mono, each regular, bold, italic, and bold italic.
  They match the widths of Times New Roman, Arial, and Courier New. A `font-family` is drawn in the first family in
  it that's known, such as Verdana as Sans; one with
  none known is drawn in Serif, as browsers' default. The generic `monospace` is drawn at 13 pixels where other text
  is 16, as browsers draw it.

## Lists, tables, and images

- **Lists:** an item's marker sits outside it, beside its first line: a disc, circle, or square, or a number written
  as `decimal`, letters, or Roman numerals. Numbers count from an `<ol>`'s `start`, down in a `reversed` list, and
  from an item's `value`. Bullets change from disc to circle to square as lists nest.
- **Tables:** laid out as CSS's automatic table layout does, simplified. Each column is as wide as its cells need,
  from their longest word to everything on one line, and a table with a width shares what's over between its
  columns; a cell's width in pixels or as a share of the table holds its column. Cells span columns and rows, are as
  tall as their row, and sit at its top, middle, or bottom. Rows can be in `<thead>`, `<tbody>`, and `<tfoot>`, and
  captions go above. Borders are separate, `border-spacing` apart, never collapsed. Tables nested more than 16 deep
  are laid out as blocks.
- **Flexbox:** items go in rows, which wrap if the container says so, or in one column, either way round. They grow
  into the room left over or give up what's missing, held to their `min-width` and `max-width`, and stretch to their
  row's height or their column's width, though what's inside a stretched item doesn't grow with it. Images are stretched
  too, as in browsers: one in a row whose height isn't set loses its shape unless it's aligned another way. `auto`
  margins take what room is left, then `justify-content` places the items, and `align-items` and `align-self` place each
  across its row or column, on a shared baseline too in a row. What's placed apart in a container starts at its top left
  whatever they say. `align-content` and `order` aren't read; a column doesn't wrap, and its items never get shorter
  than they start; `wrap-reverse` is drawn as `wrap`, and `inline-flex` as inline. Containers nested more than 16 deep, counting tables and floats, are laid out as blocks.
- **Images:** the PNG, GIF, BMP, and QOI files Nuvo names are drawn. An image takes its own size, or what its
  style and attributes give it, keeping its shape when only one side is given, then its `max-width`. Its bottom sits
  on the baseline. JPEG and WebP files take their place at their own size but are drawn as a pale box, since raylib
  is built without them; so is any image that's missing, unreadable, over 8 MB, or over 8,192 pixels a side, at the
  size its attributes give it, or 16 pixels square.

## The map

Positions are in pixels from the page's top-left corner, not the picture's.

```json
{
  "width": 800,
  "height": 51.2,
  "boxes": [{"node": 1, "x": 8, "y": 16, "width": 784, "height": 19.2}],
  "pieces": [{"node": 2, "start": 0, "end": 5, "x": 8, "y": 16, "width": 40.1, "height": 19.2, "advances": [9.8, 8.6, 4.3, 4.3, 9.1]}],
  "looks": [{"node": 2, "color": "#000000", "backdrop": "#ffffff", "size": 16, "bold": false}]
}
```

| Field | |
| --- | --- |
| `width`, `height` | How wide the page was laid out, and how tall the whole page is, drawn or not. |
| `boxes` | Where each element is drawn: a block's border box, and an inline element's text on each line it's on. One with no text, and one that isn't drawn, has none. |
| `pieces` | A run of text's characters from `start` to `end` drawn on one line, counted in UTF-16 as .NET counts them, with the line's top and height. `advances` says how far each character moves the pen; a character that isn't drawn, such as whitespace collapsed into the space before it, or the second half of a surrogate pair, moves it by nothing. Only pieces in the picture have advances, since only what shows can be clicked, and they're most of a long page's map. |
| `layers` | What's drawn over what, first to last, so a click finds what's on top: the page, and each box placed apart. Each layer's `boxes` and `pieces` are places in those lists, from its first to just past its last. One that sticks to the top has `sticky`: `y`, its top where the flow has it, and `top`, how far below the top of what shows it stops; its first box is the one that sticks. Left out for a page that's all one layer. |
| `looks` | Only when the request asks. How each run's text looks where it's drawn, for Nuvo's design warnings: `color`, the text's color as it's seen, mixed with what's behind it when it isn't opaque; `backdrop`, the solid color drawn under the middle of its line, from the boxes of its layer and those below, over the page's background, over white, or none when a background image it can draw is under it; its `size` in pixels; and whether it's `bold`. Colors are `#rrggbb`. A run drawn over different backgrounds has one for each; text that's only spaces has none. Nuvo reads a map without looks, from a request that didn't ask or a pgmk too old to say, as one with nothing to check. |

What pgmk says goes on standard error, through [swift-log](https://github.com/apple/swift-log), one line a message:
`level: message`, with swift-log's level names, such as `error: Couldn't open a window to draw in.` Nuvo reads the
level off the front and logs the rest. raylib's own messages, which it would write on standard output where pgmk
answers, go the same way. Set `PGMK_TIMING=1` to have it say how long each part of each request took, at `info`.

## Limits

- The layout is CSS's normal flow, simplified: blocks stack with their vertical margins collapsed, and text fills
  lines that wrap between words and sit on one baseline. A word wider than its line overflows it. `inline-block`s
  are drawn as inline text, and an image's `vertical-align` is ignored. Justified text is drawn to the left.
- Floats are laid out in a flow of their own, as wide as they say or shrunk to their content, and placed as high
  and as far to their side as they fit. Lines beside them are shortened by the floats at their top, and a line too
  narrow for its first word moves below them. A float met partway through a line goes under it rather than beside
  it. Blocks go under floats, as CSS has them, but so do tables and blocks with `overflow`, which CSS moves beside
  them.
- Absolutely positioned and fixed boxes are laid out in flows of their own and placed in the padding box of the
  positioned block around them, or the page, by their offsets; an `auto` offset keeps where the box would have been
  in the flow. A fixed box is drawn where it would be on a page that isn't scrolled, so it scrolls away with the
  rest. A box with both `top` and `bottom` isn't stretched between them. Each is drawn as a layer of its own over
  the page, or under it for a negative `z-index`, ordered by `z-index`: within the box that holds it when that box is
  placed apart and has one, and across the whole page otherwise, even inside a `relative` box with one.
  `position: relative` moves a block and what's in it, but not an inline element, and takes
  its `top` and `bottom` only in pixels.
- A `sticky` block, float, or flex item is a layer over the page too, placed by the request's `top` and `coveredTop`: it
  keeps its room in the flow, and moves to stay in what shows by its `top` or `bottom`, as far as the block it's in
  goes. `left` and `right` don't stick, and neither do tables, rows, or cells. One inside a block that scrolls on its own
  or hides what overflows sticks to the page, since `overflow` isn't read.
- In a table, text that isn't in a cell, and elements that aren't rows, cells, or captions, aren't drawn, where
  browsers draw them before the table.
- An inline element's margins, borders, and padding take room before its first word and after its last, and its
  background covers its padding, but its borders aren't drawn, and its padding above and below doesn't move lines.
  Every border is drawn solid.
- `box-shadow` is drawn outside a block's box, its blur as layers that fade as a Gaussian blur does, with corners
  as round as the blur makes them. `inset` shadows, and shadows on inline elements, aren't drawn; nor is
  `border-radius`, so every box is square.
- Nothing is cut off at its box's edge, whatever its `overflow`, so a block's `max-height` isn't kept to: the rest of
  it would be drawn over what comes after.
- A background image is drawn at its own size from the top left of the padding box, repeated or not, but not
  positioned, sized, or fixed, and only on the element that has it: the root's and body's don't fill the canvas
  as their color does. Gradients aren't drawn.
- Text is rasterized at 48 pixels and drawn smaller through mipmaps. There's no kerning, no shaping, no right-to-left
  text, and no fallback font: a character the Liberation fonts haven't, such as Japanese or emoji, doesn't draw
  properly.
- A request takes up to 1,000,000 nodes.
- The design view shows one pixel of the picture for each CSS pixel, so on a high-density screen it's softer than a
  browser, and it doesn't scroll sideways: what's wider than the view is cut off.
