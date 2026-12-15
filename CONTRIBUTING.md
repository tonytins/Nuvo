# Contributing to Nuvo

Thanks for taking a look. Nuvo is early and mostly built by one person, so issues, questions, and pull requests are
all welcome. This page covers building Nuvo, checking a change, and what a change needs before it's merged.

## What you need

- The [.NET 10 SDK](https://dotnet.microsoft.com/download), for Nuvo itself.
- A [Swift 6.3 toolchain](https://www.swift.org/install/), for pgmk, the renderer the Design view draws with. On
  Linux, also install the X11 and GL development headers that
  [raylib-swift's README](https://github.com/tonytins/raylib-swift) lists.
- Git. Nuvo's version comes from its history, so build from a clone rather than a downloaded archive.

Nuvo runs on Linux, macOS, and Windows.

## Build, test, and run

```sh
dotnet build Nuvo.slnx                       # warnings are errors, so this must be clean
dotnet test --project tests/Nuvo.Core.Tests
dotnet test --project tests/Nuvo.Gui.Tests
(cd PageMake && swift build && swift test)   # the renderer
dotnet run --project Nuvo.Gui -- page.html   # Nuvo, opening a page
```

Nuvo finds pgmk in `PageMake`'s build folder on its own. To use another build, set `PGMK` to its path.

pgmk needs a display to draw, even though its window stays hidden.

## Check that it works

Tests don't prove the app works. When a change affects what Nuvo shows or how it responds, run it and look. In the
pull request, say what you checked and what you couldn't.

For a change to pgmk, open the [templates](docs/templates.md) in the Design view and compare them with a browser.

### Mutation testing

Passing tests don't show that the tests would catch a mistake. [Stryker.NET](https://stryker-mutator.io/docs/stryker-net/introduction/)
checks that for `Nuvo.Core`: it makes small changes to the code, such as turning `<` into `<=`, runs the tests
against each one, and reports the changes no test noticed.

```sh
dotnet tool restore
cd tests/Nuvo.Core.Tests && dotnet tool run dotnet-stryker
```

A run takes about 15 minutes. The report goes in `tests/Nuvo.Core.Tests/StrykerOutput`, which Git ignores; open
its `mutation-report.html` to see each surviving change in place. A change that survives isn't always a gap:
some make no difference to what the code does. Changes to argument checks (`ThrowIf…`) and exception messages
aren't made at all.

Read the report knowing two limits:

- **Static initializers.** A change to a static constructor or a static field's value is reported as surviving
  even when a test catches it, because the tests read those values once per run. Break the code by hand to check.
- **Compile errors.** When one change in a method doesn't compile, often because it leaves a pattern's variable
  unassigned, Stryker leaves the whole method untested and counts its changes as compile errors. The log names
  each method it gives up on.

There's no target score. Use the report to find code whose tests would miss a mistake, and write a test that fails
with the mistake made.

## Packaging

vpk, [Velopack](https://docs.velopack.io)'s tool, makes Nuvo's packages. Run the script for the system you're on:

```sh
deploy/package.sh      # macOS and Linux
deploy\package.ps1     # Windows
```

| System | Packages | Also needs |
| --- | --- | --- |
| macOS | `-Setup.pkg`, an installer, and `-Portable.zip`, the app | |
| Linux | `.AppImage` | `mksquashfs`, from `squashfs-tools` |
| Windows | `-Setup.exe`, an installer, and `-Portable.zip` | |

They land in `artifacts/packages`, in a folder named for the system, such as `osx-arm64`, which each run replaces.
The version is the one GitInfo gives the commit. The `.nupkg` and the `RELEASES` and JSON files beside the packages
are for updates, which Nuvo doesn't look for, so there's no need to publish them.

Each script builds pgmk and puts it in the package, so packaging needs the Swift toolchain too. pgmk is built only
for the machine it's built on, so package each system and architecture on its own machine.

### Signing

Arguments go on to `vpk pack`, which signs when it's given an identity. On macOS:

```sh
deploy/package.sh --signAppIdentity "Developer ID Application: …" \
    --signInstallIdentity "Developer ID Installer: …" --notaryProfile <profile>
```

Without one, the app has an ad-hoc signature, and macOS refuses a downloaded copy until it's allowed in System
Settings ▸ Privacy & Security.

The `Velopack` package in `Nuvo.Gui.csproj` and vpk in `dotnet-tools.json` go together: keep them at one version.

## What a change needs

Read [Principles](docs/principles.md) first. Nuvo opens pages nobody controls, so a change mustn't crash it, lose
someone's work, or rewrite markup the author didn't touch, whatever the page holds.

- **One change at a time.** Keep a pull request to one coherent piece of work.
- **Tests.** Logic that doesn't need a window goes in `Nuvo.Core`, with tests in `tests/Nuvo.Core.Tests`. A new
  test should fail without the change it covers.
- **Words.** Anything someone reads goes in the words table, not in code. See
  [The words table](docs/architecture.md#the-words-table).
- **Style.** Follow [.editorconfig](.editorconfig) and the
  [.NET guidelines](.agents/skills/dotnet-guidelines/SKILL.md). `///` comments explain why, not what.
- **Docs.** The docs describe what works today. If a change makes one untrue, fix it in the same change.
- **Dependencies.** A new package needs the maintainer's approval first, so open an issue before adding one. Version
  bumps go in a change of their own.
- **Say what's risky.** Call out breaking changes, dependency changes, and anything you couldn't verify.

Changes are reviewed against [REVIEW](REVIEW.md). [Architecture](docs/architecture.md) is the map of where things
live.

## Personal files

Anything ending in `.local`, such as `AGENTS.local.md` or a `notes.local` folder, is ignored by Git. Keep personal
notes and machine-specific settings there.

## License

Nuvo is under the [MPL-2.0](LICENSE), and contributions are accepted under it. The site templates in `templates/`
are under the Unlicense instead; a change to one is released into the public domain with it.
