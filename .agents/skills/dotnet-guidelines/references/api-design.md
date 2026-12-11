# Naming and API Design

Read this when naming anything, designing or reviewing an API, or answering a C# naming
question. It follows Microsoft's
[Framework Design Guidelines](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/),
with project defaults on top.

## Naming

Clarity at the point of use comes first, even at the cost of a few extra characters.

- Use .NET casing: PascalCase for namespaces, types, methods, properties, events, and
  constants; camelCase for parameters and locals; an `I` prefix for interfaces and a `T`
  prefix for type parameters. Private fields follow the codebase, usually `_camelCase` or
  `camelCase`.
- Name variables, parameters, and type parameters after their role, not their type. A
  `string` might be `title` or `identifier`, and with more than one type parameter, use
  `TKey` and `TResult` over bare `T`.
- Include every word needed to remove ambiguity at the call site, and drop words that
  carry no information there. Don't repeat the type in its members: `Order.Total`, not
  `Order.OrderTotal`.
- When a type is too weak to convey a role, such as two `int` parameters in a row, the
  name has to do that work.
- If the natural name collides with a C# keyword, rename it rather than use a verbatim
  identifier: `eventName`, not `@event`.

**Anti-pattern:** naming by type (`str`, `list`, `dict`) or by Hungarian prefix
(`strTitle`, `lstItems`). The type is already in the declaration.

### Terminology

- Prefer a common word over an obscure one with the same meaning. Keep terms of art for
  when they capture something that would otherwise be lost, and use them in their
  established sense.
- Avoid abbreviations, especially nonstandard ones.
- Follow .NET precedent rather than simplifying a name at the cost of conflicting with
  convention. Two-letter acronyms stay uppercase (`IOException`, `IPAddress`), and longer
  ones are PascalCase (`HtmlParser`, `XmlReader`).

### Interfaces

Always use the `I` prefix.

- If the type *is something*, use a noun: `IRepository`, `ILogger`.
- If *something is done to* it, or it can do something, use an `able` or `ible`
  adjective: `IComparable`, `IDisposable`.
- If it *is doing something*, an `ing` adjective can work (`IProtecting`), though .NET
  precedent leans toward nouns and `able`, so check the codebase first.

## API Design

### Names

- Use verb phrases for methods (`order.Cancel()`, `stream.CopyTo(destination)`) and nouns
  for properties and types.
- Follow the common patterns:
  - `Create` for factories: `Widget.Create(cogCount: 47)`.
  - `Get` for methods that compute or fetch a value.
  - `To` for conversions that produce a new object (`ToArray()`), and `As` for views over
    the same data (`AsSpan()`).
  - `Try` for operations expected to fail sometimes, returning `bool` with an `out`
    result: `int.TryParse(text, out var value)`. Mark the `out` parameter
    `[NotNullWhen(true)]` when it's a reference type, so callers don't need `!`.
- For mutating and nonmutating pairs, the mutating form is an imperative verb
  (`list.Sort()`), and the nonmutating form describes the result (`items.Order()`,
  `point.WithX(3)`). Records get this from `with` expressions.
- Booleans read as assertions about the receiver: `IsEmpty`, `HasValue`, `CanSeek`.
- Add the `Async` suffix to methods that return `Task`, `ValueTask`, or
  `IAsyncEnumerable<T>`.

**Anti-pattern:** `GetX` on a property-shaped value that's cheap and has no arguments.
Make it a property. The reverse is in [Properties](#properties).

### Properties

Keep properties cheap, since readers assume access is free. If getting a value is O(n),
does I/O, or can throw for reasons beyond invalid state, make it a method such as
`ComputeChecksum()`. If a property can't avoid being expensive, document its complexity.

C# 14 adds extension properties, and the same rule applies: an extension property that
enumerates, like `IsEmpty` over `IEnumerable<T>`, runs a deferred query each time it's
read, so say so or make it a method.

### Parameters

- Order parameters from most to least important, and keep the same order across
  overloads. Put `out` parameters and the `CancellationToken` last.
- Use named arguments when a literal's meaning isn't obvious: `Save(path, overwrite:
  true)`. If it still isn't clear, replace the `bool` with an enum.
- Skip names when the arguments can't usefully be told apart: `Math.Min(a, b)`.
- Past three or four parameters, consider an options type or record.
- Accept the narrowest type that does the job, such as `IEnumerable<T>` or
  `IReadOnlyList<T>` over `List<T>`, and return `IReadOnlyList<T>` to keep the concrete
  collection free to change.

**Anti-pattern:** a `bool` parameter that switches behavior, like `Load(path, true)`. Use
a named argument at minimum, and an enum when there are, or may soon be, more than two
meanings.

**Anti-pattern:** adding an optional parameter to a published method. Callers' source
still compiles, but already-compiled callers fail with `MissingMethodException` until
rebuilt. Add an overload instead.
