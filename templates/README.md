# Blue Ribbon

Blue Ribbon is Nuvo's bundled starting template for a small, self-contained website. It has no build step and no
JavaScript: edit the HTML and CSS directly, then open the pages in Nuvo's Design view.

```text
templates/blue-ribbon/
  index.html
  about.html
  404.html
  css/core.css
  css/default.core.css
  img/favicon.ico
  LICENSE
```

## Pages

- `index.html` introduces the site and has instructions for replacing the sample content.
- `about.html` contains a short page for a person or organization.
- `404.html` is a plain page for missing addresses.

All three pages share the header, menu, page width, and footer. The menu marks the current page by applying the
`active` class to its link.

## Customize

Start with `index.html` and replace "Your Site", "Your Name", and the sample text. Add or remove menu links in every
page so navigation stays consistent.

Put layout and reusable structure in `css/core.css`. Put colors and theme rules in `css/default.core.css`. The default
theme follows the reader's `prefers-color-scheme` setting: it uses dark colors unless the reader asks for light.

Put local images in `img/` and refer to them from the HTML or CSS with relative paths. Keep files beside the page they
support; the template does not need a server or build tool.

## Use with Nuvo

Open `index.html`, `about.html`, or `404.html` in Nuvo. The source stays plain HTML and CSS, and a Nuvo document edit
does not copy the template into a new file format.

Blue Ribbon is also a pgmk benchmark. It exercises sticky and relative positioning, viewport units, flexbox,
system-dependent colors, hover and active states, `rgba()` shadows, and legacy `align` and `width` attributes.

pgmk currently draws the sticky menu as relative, does not apply `vh` units or flexbox as a browser does, and applies
every screen media block. As a result, it stacks the footer columns, may place the footer over content, and may show
the light theme. Open the page in Nuvo and compare it with a browser at the same width.

## License

Blue Ribbon and every file in this directory are released into the public domain under the Unlicense. See `LICENSE`.