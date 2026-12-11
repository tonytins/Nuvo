# Version Differences

Read this when a feature, flag, or behavior may not exist on the project's SDK or target
framework, when adding or dropping a target, or when a project behaves differently on two
SDKs.

Three things carry a version, and each limits something different. The SDK decides which
commands, flags, and build behavior you get. The target framework decides which runtime
APIs exist. The C# version, which defaults from the target framework, decides which
syntax compiles. A feature listed here for .NET 10 may need the 10 SDK, the `net10.0`
target, C# 14, or all three; each entry says which.

**Sources.** Microsoft Learn's "What's new" pages for the
[.NET 10 SDK](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/sdk),
[.NET 9 SDK](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-9/sdk),
[.NET 8 SDK](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-8/sdk),
[C# 14](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14),
[C# 13](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-13), and the
[C# version history](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-version-history).
Entries marked **checked** were built or run on SDK 10.0.404 (macOS, arm64), and entries
that say so also on SDK 8.0.428 (Ubuntu 24.04, arm64). A check shows a feature exists by
that release; that it's new there comes from the sources above. Entries without the mark
are from the release notes only.

## Telling versions apart

| Question | Where to look |
| --- | --- |
| Which SDK is running? | `dotnet --version` in the project folder, since `global.json` can change the answer |
| Which SDKs and runtimes are installed? | `dotnet --list-sdks` and `dotnet --list-runtimes`; `dotnetup list` if it manages them |
| Which SDK does the project ask for? | `sdk.version` and `rollForward` in `global.json` |
| Which runtime APIs exist? | `TargetFramework` or `TargetFrameworks` in the project file or `Directory.Build.props` |
| Which C# version applies? | `dotnet build --getProperty:LangVersion`, which prints the value after defaults (`"14.0"`). `#error version` in a file reports it as `CS8304`. **Checked** |
| Is a release still supported? | Microsoft's [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) |

### Default C# version

**Checked** on SDK 10.0.404 with `#error version` and one project targeting all four:

| Target | Default C# |
| --- | --- |
| `net10.0` | 14 |
| `net9.0` | 13 |
| `net8.0` | 12 |
| `netstandard2.0` | 7.3 |

The SDK doesn't raise the default. A `net8.0` project built with SDK 10 is still C# 12.

## .NET 10 (LTS, November 2025)

### C# 14

Needs C# 14, so `net10.0` or a raised `LangVersion`. On `net8.0` each fails with
`CS9202: Feature 'extensions' is not available in C# 12.0. Please use language version
14.0 or greater.` (or `'field keyword'`). **Checked.** The 8.0 SDK's compiler doesn't know
the syntax at all and reports parse errors (`CS1513: } expected`) instead. **Checked on
8.0.428.**

- **Extension members.** An `extension` block inside a static class declares extension
  properties, static members, and operators as well as methods. **Checked:**

  ```csharp
  public static class SequenceExtensions
  {
      extension<T>(IEnumerable<T> source)
      {
          public bool IsEmpty => !source.Any();
      }
  }
  // numbers.IsEmpty
  ```

  Classic `this` extension methods still work and are the only option below C# 14.
- **The `field` keyword** in property accessors refers to the compiler's backing field.
  **Checked:**

  ```csharp
  public string Message
  {
      get;
      set => field = value ?? throw new ArgumentNullException(nameof(value));
  } = "";
  ```

  In a type that already has a member named `field`, the keyword wins; write `this.field`
  or `@field` for the member, or rename it.
- **Null-conditional assignment.** `customer?.Order = GetCurrentOrder();` skips the right
  side when `customer` is `null`. Compound assignment works; `++` and `--` don't.
  **Checked.**
- **`nameof` on unbound generics**: `nameof(List<>)` is `"List"`.
- **Implicit span conversions** between arrays, `Span<T>`, and `ReadOnlySpan<T>`, which
  also lets spans be extension receivers.
- **Modifiers on untyped lambda parameters**: `(text, out result) => int.TryParse(text,
  out result)`.
- **Partial constructors and events**, and **user-defined compound assignment
  operators** (`+=` defined directly, not derived from `+`).

### SDK

- **File-based apps.** `dotnet run app.cs` builds and runs a single file with no project.
  `#:package Name@Version`, `#:property Name=Value`, and `#:project ../Lib/Lib.csproj`
  directives replace the project file, and a `#!/usr/bin/env dotnet` first line lets it
  run as a script after `chmod +x`. `AppContext.GetData("EntryPointFilePath")` gives the
  file's path. `dotnet project convert app.cs` turns one into a normal project.
  **Checked**, including `#:package` and the entry point path. On SDK 8.0.428,
  `dotnet run app.cs` fails with `Couldn't find a project to run`. **Checked on 8.0.428.**
- **File-based apps publish with native AOT by default.** `dotnet publish app.cs` makes a
  native executable. Add `#:property PublishAot=false` for code that uses reflection AOT
  can't handle.
- **`dotnet new sln` makes a `.slnx` file**, the XML solution format, where SDK 8 makes
  `.sln`. **Checked on both.** Older tools and IDEs may not read `.slnx`; use
  `dotnet new sln --format sln` if a consumer needs the old format. **Checked.**
- **Package pruning.** For `net10.0` targets, restore drops package references the
  framework already provides, and a direct reference to one warns with
  `NU1510: PackageReference System.Text.Json will not be pruned. This package is
  automatically available and does not need to be referenced explicitly. Remove the
  PackageReference item.` **Checked.** Remove the reference, or condition it on the older
  targets that still need it. `RestoreEnablePackagePruning=false` turns pruning off.
- **`dotnet tool exec` and `dnx`** run a .NET tool without installing it. They prompt
  before downloading, and use the version pinned in `.config/dotnet-tools.json` if there
  is one.
- **Noun-first commands**: `dotnet package add`, `dotnet package list`,
  `dotnet reference add`, and so on. The verb-first forms (`dotnet add package`) still
  work and are what SDK 8 understands; 8.0.428 rejects `dotnet package add` with
  `Unrecognized command or argument 'add'`. **Checked on 8.0.428.** Use the verb-first
  form in docs and scripts that should work on both.
- **`--interactive` is on by default** in an interactive terminal, so a command can stop
  to ask for credentials. Pass `--interactive false` in scripts that may run in a
  terminal.
- **Microsoft.Testing.Platform in `dotnet test`**, opted into in `global.json`:

  ```json
  { "test": { "runner": "Microsoft.Testing.Platform" } }
  ```

  Every test project must then use it. A project on VSTest, including one made by the
  10.0.404 `xunit` template, fails with `global.json defines test runner to be
  Microsoft.Testing.Platform. All projects must use that test runner.` **Checked.**
- **Platform-specific tools.** A tool package can carry builds for several runtime
  identifiers, including self-contained, trimmed, and AOT ones, plus an `any` build.
- **`dotnet completions script <shell>`** prints a tab-completion script for bash, fish,
  nushell, PowerShell, or zsh.
- **Containers.** Console apps publish images with `dotnet publish /t:PublishContainer`
  without setting `EnableSdkContainerSupport`, and `ContainerImageFormat` picks `Docker`
  or `OCI`.
- **`--cli-schema`** on any command prints its options and subcommands as JSON.
- MSBuild tasks built for .NET can run in `msbuild.exe` and Visual Studio with
  `Runtime="NET"` and `TaskFactory="TaskHostFactory"` on `UsingTask`.

### Compiler behavior

- **`CS1998` is gone.** The SDK 10.0.404 compiler doesn't report "This async method lacks
  'await' operators", even with `LangVersion` 12 or 13. SDK 8.0.428 does. **Checked on
  both.** Nothing flags an `async` method that never awaits on SDK 10, so review for it.

## .NET 9 (STS, November 2024)

Covered briefly because it sits between the two LTS releases, so a project upgrading from
8 to 10 picks up its changes too.

### C# 13

- **`params` collections**: `params ReadOnlySpan<T> items`, and other collection types.
- **`System.Threading.Lock`.** `lock` on a `Lock` uses its faster API. Converting it to
  `object` falls back to `Monitor` and warns with `CS9216: A value of type
  'System.Threading.Lock' converted to a different type will use likely unintended
  monitor-based locking in 'lock' statement.` **Checked.** The type is new in the `net9.0`
  runtime, so `net8.0` can't use it.
- **`\e`** for the escape character, U+001B.
- **Partial properties and indexers**, mostly for source generators.
- **`ref struct` types can implement interfaces**, and generics can accept them with
  `where T : allows ref struct`.
- `ref` locals and `unsafe` blocks in iterators and `async` methods, as long as they don't
  cross a `yield` or `await`.
- `^` indexes in object initializers, and `[OverloadResolutionPriority]` for library
  authors.

### SDK

- **Terminal logger on by default** for `build`, `restore`, `test`, `pack`, `publish`, and
  `clean`. It groups output by project and summarizes warnings at the end. `--tl:off` or
  `MSBUILDTERMINALLOGGER=off` restores the old log, which some CI log parsers need.
- **`dotnet test` runs each target framework in parallel.** Tests that share a file, port,
  or database across targets can collide; `TestTfmsInParallel=false` turns it off.
- **NuGet audit** covers transitive packages, and a rewritten dependency resolver is the
  default.
- **Workload sets** pin all workloads to one version, with `dotnet workload history` to
  roll back.
- **`/check`** runs BuildChecks, analyzers for MSBuild files.
- New analyzers, including `CA1515` (make public types in an app `internal`).

## .NET 8 (LTS, November 2023, support ended November 2026)

.NET 8 is out of support, so don't start a project on it. It's documented because
existing projects and multi-targeted libraries still build for it, and because SDK 8
behaves differently from SDK 10. Use `net8.0` as a target only when a real consumer needs
it, and build with an SDK that's still supported.

### C# 12

Default for `net8.0`. **Checked.**

- **Primary constructors** on any class or struct. Only records turn the parameters into
  public properties; in a class they're captured parameters, mutable, and visible in
  every member. Using one both to initialize a property and inside a method warns with
  `CS9124: Parameter 'string owner' is captured into the state of the enclosing type and
  its value is also used to initialize a field, property, or event.` **Checked.**
- **Collection expressions**: `int[] values = [1, 2, 3];` and the spread `[..first,
  ..second]`.
- **Default values for lambda parameters**, **`ref readonly` parameters**, `using` aliases
  for any type, inline arrays, and `[Experimental]`.

### SDK

- **`dotnet publish` and `dotnet pack` build `Release` by default.** **Checked** on SDK
  10: output goes to `bin/Release/<tfm>/publish/`. Set `PublishRelease=false` for a debug
  publish.
- **Artifacts output layout** (opt-in): `UseArtifactsOutput=true` or `--artifacts-path`
  puts all build output under one folder, as `artifacts/bin/<project>/debug/`.
  **Checked** on SDK 10.
- **`--getProperty`, `--getItem`, and `--getTargetResult`** print MSBuild values, which
  is better than parsing build logs in scripts: `dotnet build --getProperty:OutputPath`.
  Several properties print as JSON. **Checked** on SDK 10.
- **Terminal logger** behind `--tl` (on by default from SDK 9).
- **Source Link is built in**, which adds the commit hash to `InformationalVersion`. Code
  that shows that string as a version may now show a `+<commit>` suffix.
- **`dotnet new console --aot`** for native AOT console apps.
- **`dotnet restore` audit** reports vulnerable packages as `NU1901` through `NU1904`.
- **NuGet verifies package signatures on Linux** by default.
- **`TimeProvider`** in the `net8.0` runtime makes time injectable.
- **Throw helpers** such as `ArgumentOutOfRangeException.ThrowIfNegative` and
  `ArgumentException.ThrowIfNullOrWhiteSpace` are in the `net8.0` runtime, and analyzers
  `CA1510` through `CA1513` suggest the throw helpers in place of `if` blocks.
- The minimum glibc is Ubuntu 16.04's, so .NET 8 won't start on older distributions.

## After .NET 10

C# 15 and .NET 11, a standard-term release, appear in Microsoft's version history as
released in November 2026. They aren't covered or checked here. .NET 10 stays the newest
LTS until the next even-numbered release; confirm against the support policy.

## Older features worth knowing the floor for

| Feature | C# | Runtime |
| --- | --- | --- |
| `required` members, raw string literals, generic math (`INumber<T>`) | 11 | `net7.0` for generic math |
| File-scoped namespaces, global usings, `record struct` | 10 | |
| Records, `init`, top-level statements, target-typed `new()` | 9 | |
| Nullable reference types, switch expressions, default interface methods, `using` declarations, `await using` | 8 | `netcoreapp3.0` for default interface methods |
| `ArgumentNullException.ThrowIfNull` | | `net6.0` |
| `ArgumentException.ThrowIfNullOrEmpty` | | `net7.0` |
| `ArgumentOutOfRangeException.ThrowIfNegative`, `TimeProvider` | | `net8.0` |
| `System.Threading.Lock` | 13 | `net9.0` |
