<p align="center">
    <picture>
      <img alt="Nuvo in Split view, with a page's design above its HTML and the Properties panel below" src="screenshot.png" width="350">
    </picture>
</p>

<h1 align="center">Nuvo</h1>

<p align="center">
  <b>an open-source website designer.</b><br>
  WYSIWYM, code split, properties editor
</p>

Nuvo is an open-source website designer for Linux, macOS, and Windows.

It edits your HTML in place. Whatever you do in the Design view becomes a change to the page's text, and everything it doesn't need to touch, your whitespace, comments, and markup it doesn't understand included, stays exactly as you wrote it. 

Nuvo's Design view uses a custom render is based on [WYSIWYM](https://en.wikipedia.org/wiki/WYSIWYM), what you see is what you mean: it shows what a page's parts are, drawn close to how a browser shows them, rather than restricting itself to a single browser engine.

## What it does today

Nuvo is early, but it can already:

- open any page, however broken its markup, and save it back in the encoding it came in
- show it in the Design view, the Code view, or both at once
- in the Design view, place the caret with a click, select with a drag or the arrow keys, type, delete, and split
  paragraphs with Enter
- make text strong, emphasized, or a link, and change a block's format, alignment, or list from the Properties panel
- choose an element with a click, or from the tag selector in the status bar, and edit its attributes in the
  inspector
- insert links, images, tables, rules, line breaks, divisions, and ready-made snippets
- list the CSS rules that style the chosen element
- warn about the page's markup, and, as it's drawn, about text that's hard to read: low in contrast, or small
- count the warnings, and keep a log of them and of what went wrong, where a double-click goes to the line

Joining blocks in the Design view isn't there yet; that goes through the code for now.

## Building

You need the .NET 10 SDK, a Swift 6.3 toolchain for the renderer, and Git.

```sh
(cd PageMake && swift build)                 # pgmk, the renderer the Design view draws with
dotnet run --project Nuvo.Gui -- page.html   # Nuvo, opening a page
```

[CONTRIBUTING](CONTRIBUTING.md) covers the rest: Linux packages, tests, and checking a change.

## Learn more

- [Architecture](docs/architecture.md): how Nuvo is put together.
- [Principles](docs/principles.md): why it never crashes, never loses work, and never reformats your page.
- [Templates](docs/templates.md): Blue Ribbon, a starting point for a site that doubles as the renderer's
  benchmarks.
- [Roadmap](docs/roadmap.md): where it's headed.

## Credits

Nuvo's name and goals take inspiration from Mozilla's [Nvu](https://en.wikipedia.org/wiki/Mozilla_Composer). It's overall design takes inspiration from other classic website editors. The interface is drawn in the [Hudson Design Language](https://github.com/tonytins/hudson-design-language), and borrows from [Passenger](https://passenger-ide.net/), a .NET IDE, via [VentureOS](https://github.com/tonytins/VentureOS)'s Roundhouse IDE. Although [Depot](https://github.com/tonytins/Depot) served as the foundation, both it and Nuvo's client-server model between ``pgmk`` and the editor were inspired by Visual Studio's [Windows Forms Designer](https://devblogs.microsoft.com/dotnet/updates-to-net-core-windows-forms-designer-in-visual-studio-16-5-preview-1/#under-the-hood). ``pgmk`` itself is based on Tony Bark's [Swift port](https://github.com/tonytins/raylib-swift) of Raylib. The [Blue Ribbon](templates/README.md) template was written and designed by Tony Bark sometime during the mid-2010s.

# License

I license this project under the MPL-2.0 - see [LICENSE](LICENSE) for details.

The Blue Ribbon template in [templates](templates) is released into the public domain under the
[Unlicense](templates/blue-ribbon/LICENSE).
