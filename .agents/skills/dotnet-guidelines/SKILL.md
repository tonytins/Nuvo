---
name: dotnet-guidelines
description: C# and .NET workflow, patterns, and anti-patterns for working in a real project, covering SDK, target framework, and C# version choices, global.json, platform-specific APIs, naming, comments, control flow, nullable reference types, value and reference types, records, primary constructors, interfaces and composition, extension members, access control, API design, error handling, async and cancellation, shared state and locks, disposal, project structure, unit tests, verification, and common compiler and SDK errors. Use this whenever C# or .NET comes up in any form, including writing, editing, refactoring, reviewing, or explaining C# code; changing or reviewing .cs, .csproj, .sln, .slnx, global.json, or Directory.Build.props files; fixing errors or warnings like "NETSDK1045", "Dereference of a possibly null reference", "CA1416", "is captured into the state of the enclosing type", "is not available in C# 12.0", or "NU1510"; or answering a .NET API-design or style question, even if nobody asks for "guidelines" or a "style guide".
---

# .NET Guidelines

These are defaults. When one disagrees with the project's existing conventions or
instructions, follow the project and mention the tension briefly. A project's
`.editorconfig` is part of its conventions and wins over this file. The examples show
patterns and aren't templates to copy.

Most sections pair a **pattern** with the **anti-pattern** it replaces. An anti-pattern is
something that compiles somewhere, often on an older target or on one operating system,
and fails or misbehaves somewhere else.

Microsoft Learn is the reference: the
[C# language reference](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/)
for exact rules, the [.NET API browser](https://learn.microsoft.com/en-us/dotnet/api/) for
which target frameworks have an API, and the "What's new" pages for what changed in each
release. Its pages track the newest release, so check a feature against the project's SDK
and target framework before using it.

Two references hold detail this file only summarizes:

- [references/api-design.md](references/api-design.md): naming, terminology, interface
  names, and API design. Read it when naming something public or reviewing an API.
- [references/versions.md](references/versions.md): what changed in .NET 8, 9, and 10, the
  SDK and C# features each needs, and how SDK 8 and SDK 10 behave differently. Read it
  when a feature may be newer than the project's SDK, target, or C# version, or when
  behavior differs between SDKs.

## Workflow

### Check the SDK first

- Run `dotnet --version` in the project folder, since `global.json` can pin a different
  SDK than the newest installed one. `dotnet --list-sdks` and `dotnet --list-runtimes`
  show what's installed; if `dotnetup` is present, `dotnetup list` shows what it manages.
  This file was checked against SDK 10.0.404. If the SDK is missing or broken, check
  `DOTNET_ROOT`, then stop and ask rather than working around it.
- Read the project file, plus `global.json`, `Directory.Build.props`, and
  `Directory.Packages.props` if they exist. Note the target frameworks, `LangVersion`,
  nullable setting, and whether warnings are errors.
- Check which frameworks and operating systems CI covers, so you know what your own run
  can't show.

### Before changing code

- Read the code around the change and match its style.
- Ask when a design decision is open, such as which interface to use or whether an
  abstraction earns its keep. Expect first drafts of APIs and names to change.

### Reviewing C#

Beyond correctness, look for:

- New APIs or syntax that a declared target framework or C# version doesn't have.
- Changes to public names, signatures, or behavior that existing callers would notice.
  Adding an optional parameter breaks binary compatibility even though callers' source
  still compiles.
- `CA1416` platform warnings, and assumptions about paths, line endings, or culture.
- `!`, `.Result`, `.Wait()`, `async void`, `catch (Exception)`, `#pragma warning
  disable`, and `[SuppressMessage]` without a stated reason.
- `async` methods that never await. SDK 10's compiler no longer warns about them.

### Larger changes

Break a change that spans many files or systems into named, sequential phases, starting
with scaffolding. Leave the project working after each phase. If the project has its own
process for this, follow that instead.

## Design

- Build things to be tried early, and rebuild the clumsy parts rather than patching
  around them. Detouring to build a throwaway tool is fine when it lightens the task.
- Apply Occam's razor: don't add language features or abstractions beyond what the
  problem needs. Weigh a feature by how easily a programmer can use its power, not by its
  theoretical ceiling.
- A method or tool should do one thing well. This limits scope, not size, and matters
  less for GUIs.
- Supporting older frameworks can force more complex code, such as `#if` branches or
  polyfills. That complexity is the cost of the constraint, not a failure of the razor.

## SDKs and Compatibility

Four settings are easy to mix up, and they fail differently:

| Setting | Controls | When it's too new |
| --- | --- | --- |
| SDK (`global.json`) | Which toolchain builds the project | `A compatible .NET SDK was not found`, or `NETSDK1045` if the SDK is older than the target framework |
| Target framework | Which APIs exist and which runtime is required | Compile errors on the missing API, or `You must install or update .NET to run this application` |
| `LangVersion` | Which syntax is allowed | `CS9202: Feature '…' is not available in C# 12.0`, or `CS1617` if the SDK doesn't know that version |
| Platform-specific APIs | Which operating systems an API works on | `CA1416` warning, then a runtime failure |

### Target frameworks

**Pattern:** target only the newest LTS framework. Add a standard-term (STS) release or an
older target only when a project has a concrete need for it, and run your tests against
every target you ship, because a framework nothing tests isn't really supported.

Don't rely on memory for which release is the newest LTS, since a new one ships every two
years. Check Microsoft's
[.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core),
which lists each release with its type (LTS or STS) and end-of-support date. Pick the
newest LTS that is still in support and has shipped, not a preview. As of this writing
that's .NET 10; .NET 8 left support in November 2026.

- **Each extra target needs its own runtime.** SDK 10 builds `net8.0` without the 8.0
  runtime, but `dotnet run -f net8.0` then fails with `You must install or update .NET to
  run this application`, and so do its tests. Confirm each target runs on a machine that
  has that runtime.
- **A newer SDK proves little about an older SDK.** SDK 10 accepts `dotnet package add`
  and `dotnet run app.cs`, and SDK 8 rejects both. SDK 10's `dotnet new sln` also makes a
  `.slnx` file where SDK 8 makes `.sln`. If older SDKs
  matter, build with one in CI or pin it in `global.json`.
- **Prefer real target frameworks over `netstandard2.0`** unless a real consumer needs it.
  It lacks helpers such as `ArgumentNullException.ThrowIfNull`, and it defaults to C# 7.3,
  where `<Nullable>enable</Nullable>` fails with `CS8630: Invalid 'nullable' value:
  'Enable' for C# 7.3`.

**Anti-pattern:** adding `net8.0` next to `net10.0` "for compatibility" with no consumer
asking for it. It doubles the build and test matrix, keeps C# 12 as the floor for shared
code, and targets a framework that no longer gets security fixes.

### SDK pinning

**Pattern:** pin the SDK in `global.json` only when reproducibility matters, and let it
roll forward within a feature band:

```json
{ "sdk": { "version": "10.0.400", "rollForward": "latestFeature" } }
```

**Anti-pattern:** `"rollForward": "disable"` with an exact patch version. It fails
outright on a machine without that exact SDK, with `A compatible .NET SDK was not found`,
and every servicing update breaks it again.

### Language version

`LangVersion` defaults from the target framework, not from the SDK, so `net8.0` gets C# 12
even on SDK 10. `dotnet build --getProperty:LangVersion` prints the value in effect.

**Pattern:** leave it at the default. Raising it above the default can compile, but
Microsoft doesn't support that combination, and features that need runtime support can
fail.

**Anti-pattern:** `<LangVersion>latest</LangVersion>`. The language then changes with
whichever SDK builds the project, so code that compiles on one machine fails on another.
If the project must set it, write the number.

### Platform differences

The platform analyzer runs on every operating system, so a Linux or macOS build does warn
when it reaches a Windows-only API:

```
warning CA1416: This call site is reachable on all platforms. 'Console.Beep(int, int)' is only supported on: 'windows'.
```

It's only a warning, though, so read it.

```csharp
if (OperatingSystem.IsWindows())
{
    Console.Beep(440, 200);
}
```

- Guard calls with `OperatingSystem.Is...()`, mark your own platform-specific APIs with
  `[SupportedOSPlatform]`, and keep both paths behind the same interface.
- The analyzer doesn't cover behavior. Paths are case-sensitive on Linux, default line
  endings differ, and `Environment.NewLine` isn't always what a file contains. Use
  `Path.Combine`, and handle `\r\n`, `\r`, and `\n` when reading text from elsewhere.
- Format and parse machine-readable data with `CultureInfo.InvariantCulture`.
- Legacy encodings aren't built in. `Encoding.GetEncoding(1252)` throws
  `NotSupportedException: No data is available for encoding 1252` until
  `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` has run.

**Anti-pattern:** treating a clean macOS or Linux run as proof for Windows, or the reverse.
The analyzer catches API calls, not path separators, file locking, or case sensitivity.
Run on each operating system CI claims, or say which you couldn't.

### dotnetup

`dotnetup` is .NET's rootless SDK manager, similar to `rustup`, and is still in preview
(0.3.0 at the time of writing). Use `-h` on it or any subcommand for options, since they
may change.

- It tracks channels such as `10`, `10.0.4xx`, or `lts`, so name a channel rather than an
  exact patch: `dotnetup sdk install 10`.
- `dotnetup update` applies servicing updates, and `dotnetup self update` updates the
  tool.
- Installing or updating changes the user's machine, so ask first. To try an older SDK
  without touching the machine, use a container.

## Naming and API Design

Clarity at the point of use comes first, even at the cost of a few extra characters. Name
things after their role, not their type, and follow .NET casing and precedent. For the
full rules on names, terminology, interface names, method patterns (`Create`, `Try`,
`To`, `As`), properties, and parameters, read
[references/api-design.md](references/api-design.md) whenever you name something public or
review an API.

**Anti-pattern:** naming by type (`str`, `list`, `dict`) or by Hungarian prefix
(`strTitle`, `lstItems`). The type is already in the declaration.

**Anti-pattern:** a `bool` parameter that switches behavior, like `Load(path, true)`. Use a
named argument at minimum, and an enum when there are, or may soon be, more than two
meanings.

## Comments

- Keep comments sparse, since well-named code needs fewer of them.
- Write XML documentation (`///`) for all `public` APIs, with `<summary>` plus `<param>`,
  `<returns>`, and `<exception>` where they add information. Elsewhere, use it only when
  naming can't carry the meaning.
- Describe what the code does now, not its history. "Renamed from X" and "previously did
  Y" belong in commit messages.
- Write plain, short sentences without em dashes.
- Document the complexity of any property that isn't O(1), since readers assume property
  access is cheap.

**Anti-pattern:** a comment that restates the line below it, like `// Increment count`
above `count++`. Say why, or say nothing.

## Control Flow

Prefer flat, linear logic over deep branching.

- Use `switch` statements and expressions with pattern matching where they fit.
- Otherwise use `if`, and invert it when that removes a level of nesting.
- Filter loops with `if (...) continue;` at the top of the body, or with LINQ where
  performance doesn't matter: `foreach (var value in values.Where(v => v > 500)) { }`.
- Use pattern matching over a type check and a cast: `if (shape is Circle circle)`.
- Use a switch expression to assign a value once.

```csharp
var label = score switch
{
    >= 90 => "great",
    >= 50 => "fine",
    _ => "low",
};
```

**Anti-pattern:** declaring a variable and assigning it in every branch of an `if` chain.
The expression keeps the value assigned once, and the compiler checks every input has an
arm.

**Anti-pattern:** a discard arm (`_ =>`) in a switch over your own enum just to silence the
compiler. A new member then falls into the discard silently. List every member, and the
compiler warns with `CS8509 … For example, the pattern 'Shade.Auto' is not covered` when
one is added. Listing them all still leaves `CS8524` for unnamed values like `(Shade)3`,
since any integer converts to an enum; end with
`_ => throw new ArgumentOutOfRangeException(nameof(shade))` after the named arms.

## Nullable Reference Types

**Pattern:** enable them in every project (`<Nullable>enable</Nullable>`), handle `null`
once at the boundary where it stops making sense, and let the annotations carry that
decision inward.

```csharp
ArgumentNullException.ThrowIfNull(config);
if (user?.Profile?.DisplayName is { } name) Greet(name);
var port = settings.Port ?? 8080;
customer?.Order = GetCurrentOrder();   // C# 14
```

Use `required` for properties every caller must set, instead of a constructor with many
parameters or a property that's `null` until someone remembers. Missing one fails with
`CS9035: Required member 'Config.Path' must be set in the object initializer`.

**Anti-pattern:** the null-forgiving operator (`!`) to quiet `CS8602: Dereference of a
possibly null reference` or `CS8618: Non-nullable property 'Name' must contain a non-null
value when exiting constructor`. It moves a compile-time check to a
`NullReferenceException`. Handle the `null` case, fix the annotation, or make the
property `required`.

**Anti-pattern:** `?? ""` or `?? new()` with a made-up default that hides a missing value
for a required field. If `null` means bad input, report it.

**Anti-pattern:** `#nullable disable` around new code. Keep it to generated code or a
file still being migrated, and say which.

## Value and Reference Types

**Pattern:** pick the type kind by what the thing is.

| Kind | Use for |
| --- | --- |
| `sealed record` | Immutable data compared by value: messages, settings, results |
| `readonly record struct` or `readonly struct` | Small values, roughly 16 bytes or less, copied freely: coordinates, IDs, money |
| `sealed class` | Things with identity or lifetime: services, caches, connections |
| unsealed `class` | Types designed for inheritance, with the extension points documented |

Mark classes `sealed` unless they're designed for subclassing. Records give value
equality, `with` copies (`point with { X = 3 }`), and a readable `ToString()` without
hand-written code.

**Anti-pattern:** a mutable `struct`. Copies are made on assignment, on `foreach`, and when
reading through a `readonly` field, so a method that mutates one changes a copy and the
original stays the same. Make structs `readonly`.

**Anti-pattern:** a large `struct` passed around by value, or a `struct` boxed into an
interface or `object` on every call. Both copy more than a reference would.

### Primary constructors

Primary constructors (C# 12) are concise, but in a class the parameters are mutable
captured state, not properties.

```csharp
public sealed class Account(string owner)
{
    public string Owner { get; } = owner;           // copies the value once
    public string Describe() => $"Owned by {owner}"; // also captures it
}
// warning CS9124: Parameter 'string owner' is captured into the state of the enclosing
// type and its value is also used to initialize a field, property, or event.
```

**Pattern:** either initialize members from the parameter and use only those members, or
use the parameter directly and never copy it. In a record, positional parameters become
properties, so this doesn't arise.

### Lifetimes and leaks

The garbage collector frees cycles of objects, so Swift-style reference cycles aren't a
leak in .NET. What keeps objects alive is a reference from something long-lived.

**Anti-pattern:** subscribing to an event on a long-lived object (a static event, an app
service, a timer) from a short-lived one without unsubscribing. The publisher keeps the
subscriber alive. Unsubscribe in `Dispose`, or have the publisher hold a weak reference.

**Anti-pattern:** a `static` collection used as a cache with no eviction. It grows for the
life of the process.

## Interfaces and Composition

Compose a type's behavior from small interfaces rather than sharing it through class
inheritance. Each interface should represent one capability, and a type implements as
many as it needs. This gives shared behavior and interchangeable types without a forced
single lineage or a base class bloated with behavior only some subclasses use.

```csharp
public interface IAdoptable
{
    string OwnerName { get; }
    string Name { get; }
}

public interface IProtecting
{
    void Protect();
}

public sealed record Cat(string OwnerName, string Name) : IAdoptable, IProtecting
{
    public void Protect() => Console.WriteLine($"{Name} protects the home.");
}

public static class AdoptableExtensions
{
    public static string Describe(this IAdoptable pet) =>
        $"{pet.OwnerName} adopted {pet.Name}.";
}
```

Using them:

- Accept the narrowest interface that does the job, such as `IEnumerable<T>` or
  `IReadOnlyList<T>` over `List<T>`, and return `IReadOnlyList<T>` to keep the concrete
  collection free to change.
- Use constrained generics (`where T : IComparable<T>`) to avoid casts and boxing. Static
  abstract members such as `INumber<T>` cover operators and factories, and need .NET 7 or
  later.
- Take care with `object`, `dynamic`, and unconstrained type parameters, which make
  ambiguous overloads easy to create. `dynamic` also gives up compile-time checking.

**Anti-pattern:** an interface with one implementation and no test double, written in case
a second one appears. `IFooService` beside `FooService` doubles the files and the
navigation for nothing. Add the interface when the second implementation or the fake
does.

**Anti-pattern:** a deep class hierarchy to share a few methods. Each subclass inherits
everything above it, and changing the base class touches all of them.

## Extension Members

Extension members give every implementer of an interface the same behavior, as `Describe`
does above, and add utilities to types you don't own. Put a utility on the most general
type that fits.

C# 14 (the `net10.0` default) adds `extension` blocks, which can declare extension
properties and static members as well as methods:

```csharp
public static class SequenceExtensions
{
    extension<T>(IEnumerable<T> source)
    {
        public bool IsEmpty => !source.Any();
    }
}
```

Classic `this` methods still work on every target. Use blocks when the project's C#
version is 14 or later and a property or static member reads better; on C# 12 they fail
with `CS9202: Feature 'extensions' is not available in C# 12.0`.

**Default interface methods** are the closer match to Swift's protocol defaults, but they
have limits. They can only be called through the interface, so `new Cat().Feed()` fails
with `CS1061: 'Cat' does not contain a definition for 'Feed'` when `Feed` is a default
that `Cat` doesn't implement itself, and `netstandard2.0` can't use them. Use them mainly
to add a member to a published interface without breaking its implementers.

**Anti-pattern:** an extension method with the same signature as an instance method on the
type. The instance method always wins, so the extension is never called and nothing
warns.

## Access Control

**Pattern:** keep the default `internal` for types and `private` for members, and widen
only what callers need. Use `public` for API, `protected` only on types designed for
inheritance, `file` (C# 11) for helpers used by one file, such as a source generator's
output, and `InternalsVisibleTo` for test projects.

**Anti-pattern:** `public` on everything in a library. Every public name is a promise, and
removing it later is a breaking change. In an app, analyzer `CA1515` (.NET 9 and later)
suggests making public types `internal`.

**Anti-pattern:** making a member `public` so a test can reach it. Use `InternalsVisibleTo`.

## Error Handling

- Use guard clauses at the top of a method so the main path stays flat.
- Validate arguments with the throw helpers where the target framework has them:
  `ArgumentNullException.ThrowIfNull(value)`, `ArgumentException.ThrowIfNullOrEmpty(name)`,
  `ArgumentOutOfRangeException.ThrowIfNegative(count)`.
- Throw the most specific exception that fits. Use the `Try` pattern for failures callers
  should expect.
- Catch only what you can handle. Catching `Exception` belongs at a top-level boundary,
  such as a request handler or command loop, where the failure is logged or reported.
- Use `using` declarations and `await using` to dispose resources, and `try`/`finally` for
  other cleanup that has to run.
- Validate input and report failures explicitly. Don't return a success-shaped value that
  hides one.

**Pattern:** a specific exception type, or a result type, that carries what the caller
needs to explain or recover.

```csharp
public sealed class ConfigException(string message, string path, Exception? inner = null)
    : Exception(message, inner)
{
    public string Path { get; } = path;
}
```

**Anti-pattern:** `throw ex;` inside a `catch`. It resets the stack trace, and `CA2200:
Re-throwing caught exception changes stack information` warns about it. Use `throw;`, or
wrap it: `throw new ConfigException("…", path, ex)`.

**Anti-pattern:** `throw new Exception("…")` or `catch (Exception) { }`. The first gives
callers nothing to catch selectively; the second turns every failure, including bugs,
into silence.

**Anti-pattern:** returning `-1`, `""`, or `null` to mean "something went wrong". Throw, or
use the `Try` pattern.

## Async

- Don't make a method `async` unless it actually awaits something. SDK 8's compiler warns
  with `CS1998`, but SDK 10's no longer does, so check by reading.
- Add the `Async` suffix to methods returning `Task`, `ValueTask`, or
  `IAsyncEnumerable<T>`, and accept a `CancellationToken` last. Pass it to every call that
  takes one.
- Await rather than blocking with `.Result` or `.Wait()`, which can deadlock under a
  synchronization context and wastes a thread everywhere else.
- Use `ConfigureAwait(false)` in library code that may run under a synchronization
  context.
- Use `Task.WhenAll` for a fixed set of independent operations, and `Parallel.ForEachAsync`
  for a bounded number running at once.

**Anti-pattern:** a call to an async method without `await` inside an `async` method. The
compiler warns with `CS4014: Because this call is not awaited, execution of the current
method continues before the call is completed`, and an exception from that call is lost.
In a synchronous method there's no warning at all.

**Anti-pattern:** `async void`, except for event handlers. Nothing can await it, and an
exception from it crashes the process.

**Anti-pattern:** `Task.Run` wrapped around synchronous work in a library to make it look
asynchronous. It spends a thread-pool thread for nothing. Offer the synchronous method,
and let the caller decide.

**Anti-pattern:** `Thread.Sleep` in async code, or a `CancellationToken` accepted and never
used. Use `await Task.Delay(…, token)`, and check
`token.ThrowIfCancellationRequested()` in long loops.

## Shared State and Threads

**Pattern:** keep shared state immutable, or behind one lock. On `net9.0` and later, use
`System.Threading.Lock`:

```csharp
private readonly Lock _gate = new();

public void Increment()
{
    lock (_gate) { _count++; }
}
```

On `net8.0`, lock a `private readonly object`. For a single counter, `Interlocked` is
simpler than a lock. For shared collections, use `ConcurrentDictionary` and friends, or
`ImmutableArray` swapped atomically.

**Anti-pattern:** converting a `Lock` to `object` (by storing it in an `object` field or
passing it as one). `lock` then uses the old `Monitor` path, and the compiler warns with
`CS9216: A value of type 'System.Threading.Lock' converted to a different type will use
likely unintended monitor-based locking`.

**Anti-pattern:** `public static` mutable fields or a `static List<T>` written from several
threads. Nothing warns by default. Make it `static readonly` of an immutable type, or
guard it.

**Anti-pattern:** `lock (this)` or `lock (typeof(T))`. Outside code can take the same
lock. **Anti-pattern:** `await` inside a `lock`, which fails with `CS1996: Cannot await in
the body of a lock statement`; use `SemaphoreSlim` for async code.

## Resources and Disposal

**Pattern:** dispose what you create, with a `using` declaration so every return path is
covered:

```csharp
using var stream = File.OpenRead(path);
await using var connection = await OpenAsync(token);
```

Implement `IDisposable` on a type that owns a disposable field, and seal it so the plain
`Dispose()` form is enough. A finalizer is only for a type that owns an unmanaged handle
directly, and `SafeHandle` covers that case better.

**Anti-pattern:** disposing something you were given, such as an `HttpClient` or stream
passed into a constructor. The caller owns it. **Anti-pattern:** `new HttpClient()` per
request, which exhausts sockets; reuse one, or use `IHttpClientFactory`.

**Anti-pattern:** `unsafe` code or pointers where `Span<T>` would do. Spans give the same
access without giving up bounds checks.

## Project Structure

- Library conventions, such as a minimal `public` surface, full XML docs, and binary
  compatibility, assume other code will reference the project. In an executable that
  nothing references, keep them only where they aid clarity.
- A monolithic solution has one project holding all of its code, across as many files and
  folders as make sense. Small tools and GUI apps are often monolithic. This describes the
  current structure, so revisit it as the project grows.
- When an executable grows logic worth testing, consider moving it into a class library
  with a thin executable on top, so tests and other tools can reference it.
- Put one top-level type in each file, named after the type. Folders mirror namespaces,
  and namespaces are file-scoped.
- Keep shared `using` directives in a `GlobalUsings.cs` file or `<Using>` items rather than
  repeating them.
- Once a solution has several projects, move shared settings into `Directory.Build.props`
  and package versions into `Directory.Packages.props`.
- For a NuGet package, set `EnablePackageValidation` so `dotnet pack` catches accidental
  breaking changes between versions.
- SDK 10 creates `.slnx` solution files. Keep an existing `.sln` unless every tool the
  project uses reads `.slnx`.
- For a one-off script, a file-based app (`dotnet run script.cs`, SDK 10) replaces a
  project. See [references/versions.md](references/versions.md) before relying on one in a
  repository, since SDK 8 can't run it.

**Anti-pattern:** a `PackageReference` to a package the framework already includes, such as
`System.Text.Json` on `net10.0`. SDK 10 warns with `NU1510 … will not be pruned`. Remove
it, or condition it on the older targets that need it.

## Tests

- Match the framework the solution already uses. For a new test project, default to
  xUnit, and name it after the project it tests with a `.Tests` suffix. SDK 10.0.404's
  `dotnet new xunit` template uses xUnit 2.9 on VSTest.
- Reduce duplication with shared helpers and fixtures, and generate cases with
  `[Theory]` and `[InlineData]`, or `[MemberData]` for computed cases. Each `InlineData`
  row is one case, so build combinations of two lists in a `[MemberData]` source.
- Prefer a hand-written fake implementing a small interface over a mocking library.
- Keep tests deterministic, with no real clocks, random seeds, network, or shared mutable
  state. `TimeProvider` makes time injectable on .NET 8 and later.
- Cover both the internals and the public API, since each can hide bugs the other misses.
- Keep fixtures realistic. Hand-written samples tend to contain only the shapes their
  author already knows about, so test against real data when it's available.

```csharp
[Fact]
public void EmptyInputThrows() =>
    Assert.Throws<ArgumentOutOfRangeException>(() => Statistics.Summarize([]));

[Theory]
[InlineData(new[] { 1, 2 }, 3)]
[InlineData(new[] { 3 }, 3)]
public void SumsRatings(int[] ratings, int expected) =>
    Assert.Equal(expected, Statistics.Summarize(ratings));
```

xUnit's `Assert.Throws<T>` matches the exact type, so it fails when the code throws a
subclass such as `ArgumentOutOfRangeException` for `ArgumentException`. Use
`Assert.ThrowsAny<T>` when any subclass is fine.

**Anti-pattern:** a `foreach` over cases inside one `[Fact]`. The first failure hides the
rest; use `[Theory]` so each case reports on its own.

**Anti-pattern:** `Thread.Sleep` or `Task.Delay` to wait for async work. Await the work,
or use a `TaskCompletionSource` the code under test completes.

**Anti-pattern:** tests that write to the same file, port, or database. Since SDK 9,
`dotnet test` runs each target framework in parallel, so they collide in a multi-targeted
project even when each target passes alone.

## Verifying

A build proves the types line up and a passing suite proves the tests pass. Neither shows
the program does what was asked.

1. Run `dotnet build` and `dotnet test`. Use `dotnet test --filter <expression>` while
   iterating, then run the whole suite. Read the warnings, since a successful build can
   still report real problems, and the terminal logger summarizes them at the end.
2. Run `dotnet format --verify-no-changes` if the project uses it.
3. Run the program when the change affects what it does, and check its output against
   what was asked. For a library, call it from a small scratch project or a file-based
   app outside the repository, which also proves the public API is enough without
   `InternalsVisibleTo`.
4. For a multi-targeted project, run on each target's runtime (`dotnet run -f <tfm>`,
   `dotnet test` covers every target), or say which runtimes weren't installed.
5. For a cross-platform project, run on each operating system CI claims, or say which you
   couldn't. The platform analyzer doesn't check paths, line endings, or culture.
6. For a graphical program, look at it. Capture a screenshot on a virtual display rather
   than the active desktop, and look at the image, since a capture can succeed on a blank
   frame.
7. Report what was checked, which SDK, target, and operating system ran it, and what
   wasn't.

## Symptoms

Messages are from SDK 10.0.404 unless marked; older SDKs word some differently.

| Symptom | Cause and fix |
| --- | --- |
| `A compatible .NET SDK was not found. Requested SDK version: 9.0.100` | `global.json` pins an SDK that isn't installed. Install it, or loosen `rollForward`. |
| `NETSDK1045: The current .NET SDK does not support targeting .NET 11.0` | Target framework newer than the SDK. Install a newer SDK, or lower the target. |
| `You must install or update .NET to run this application` | The target's runtime isn't installed, common for a `net8.0` target on an SDK 10 machine. Install the runtime, or drop the target. |
| `CS9202: Feature 'extensions' is not available in C# 12.0` | C# 14 syntax on a `net8.0` target. Use classic syntax, or drop the older target. |
| `CS1513: } expected` on valid-looking C# 14 code | SDK 8's compiler, which doesn't know the syntax. Build with SDK 10. |
| `CS1617: Invalid option '14' for /langversion` | `LangVersion` newer than the SDK's compiler. Lower it or install a newer SDK. |
| `CS8630: Invalid 'nullable' value: 'Enable' for C# 7.3` | Nullable on `netstandard2.0`. Raise `LangVersion` to 8 or later for that target, or drop it. |
| `CA1416: This call site is reachable on all platforms` | Platform-specific API without a guard. Wrap it in `OperatingSystem.Is…()`. |
| `CS8602: Dereference of a possibly null reference` | A nullable value used without a check. Handle `null`; don't add `!`. |
| `CS8618: Non-nullable property 'X' must contain a non-null value when exiting constructor` | Uninitialized non-nullable member. Initialize it, make it `required`, or make it nullable. |
| `CS9035: Required member 'X' must be set in the object initializer` | A `required` property was left out. Set it. |
| `CS9124: Parameter 'x' is captured into the state of the enclosing type and its value is also used to initialize a field, property, or event` | A primary constructor parameter is both copied and captured. Use one or the other. |
| `CS8509: The switch expression does not handle all possible values` | A switch over an enum is missing a member. Add the arm. |
| `CS8524: … involving an unnamed enum value` | All named members are covered, but integers cast to the enum aren't. End with `_ => throw new ArgumentOutOfRangeException(…)`. |
| `CS1061: 'Cat' does not contain a definition for 'Feed'` when `IFeed` declares it | A default interface method, callable only through the interface. Cast to the interface, or implement it on the type. |
| `CS4014: Because this call is not awaited` | An async call inside an `async` method without `await`. Await it, or keep the task and observe it. |
| `CS1998: This async method lacks 'await' operators` (SDK 8 only) | `async` with nothing to await. Remove `async` and return the task. SDK 10 doesn't report this. |
| `CS9216: A value of type 'System.Threading.Lock' converted to a different type` | A `Lock` stored or passed as `object`. Keep it typed as `Lock`. |
| `CS1996: Cannot await in the body of a lock statement` | `await` inside `lock`. Use `SemaphoreSlim.WaitAsync` and release it in `finally`. |
| `CA2200: Re-throwing caught exception changes stack information` | `throw ex;`. Use `throw;`. |
| `NU1510: PackageReference X will not be pruned` | A reference to a package the framework includes. Remove it, or condition it on older targets. |
| `NotSupportedException: No data is available for encoding 1252` | Code-page encodings aren't registered. Call `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` first. |
| `global.json defines test runner to be Microsoft.Testing.Platform. All projects must use that test runner.` | A VSTest project, such as one from the `xunit` template, under an MTP `global.json`. Move every test project to MTP, or remove the setting. |
| `Couldn't find a project to run` for `dotnet run app.cs` (SDK 8) | An SDK older than 10, which can't run file-based apps. Use SDK 10. |
| `Unrecognized command or argument 'add'` for `dotnet package add` (SDK 8) | An SDK older than 10. Use `dotnet add package`, which every SDK accepts. |
| Builds on macOS or Linux, fails or misbehaves on Windows CI | Paths, line endings, file locking, or a `CA1416` warning that was ignored. |
| Memory grows, objects never collected | A long-lived event or static collection holding them. Unsubscribe or evict. |
| A script can't find `.sln` after `dotnet new sln` | SDK 10 makes `.slnx`. Use `--format sln`, or update the script. |
