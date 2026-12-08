# Vouch

Fluent assertions for .NET with no dependencies. The `.Should()` surface of FluentAssertions, under MPL-2.0.

## Install

```sh
dotnet add package Vouch
dotnet add package Vouch.Time   # optional: 5.Minutes(), 1.March(2026).At(10, 30)
```

Targets `net8.0` and `net10.0`. No runtime dependencies. Vouch references no test framework, so it works under xUnit v2, xUnit v3, NUnit and MSTest. A failed assertion throws `VouchException`, and each framework shows it as a plain test failure.

## Example

```csharp
using Vouch;

order.Total.Should().Be(120m);
order.Lines.Should().HaveCount(3).And.ContainSingle(l => l.Sku == "A-1");
name.Should().StartWith("Juan").And.EndWith("Cruz");

Func<Task> act = () => service.SaveAsync(null!);
(await act.Should().ThrowAsync<ArgumentNullException>()).WithParameterName("order");
```

The expression text in a failure message comes from `[CallerArgumentExpression]` at compile time. Vouch never reads a stack trace or a source file.

## Supported assertions

**Any value:** `Be`, `NotBe`, `BeNull`, `NotBeNull`, `BeOfType<T>`, `BeOfType(Type)`, `NotBeOfType<T>`, `BeAssignableTo<T>`, `NotBeAssignableTo<T>`, `BeSameAs`, `NotBeSameAs`, `BeOneOf`, `BeEquivalentTo`, `Match<T>(predicate)`.

**Bool:** `BeTrue`, `BeFalse`, `Be`, `NotBe`.

**Numbers** (`int`, `long`, `short`, `byte`, `decimal`, `double`, `float`, and their nullable forms): `Be`, `NotBe`, `BeGreaterThan`, `BeGreaterThanOrEqualTo`, `BeLessThan`, `BeLessThanOrEqualTo`, `BePositive`, `BeInRange`, `BeOneOf`, `BeApproximately` (decimal, double, float). Other comparable structs such as `TimeSpan` get the four comparisons, and `Guid` gets `NotBeEmpty`.

**Dates** (`DateTime`, `DateTimeOffset`, `DateOnly`, and nullable forms): `Be`, `NotBe`, `BeAfter`, `BeBefore`, `BeOnOrAfter`, `BeOnOrBefore`, `BeCloseTo` (not on `DateOnly`).

**Strings:** `Be` (ordinal, case-sensitive), `NotBe`, `BeEmpty`, `NotBeEmpty`, `BeNull`, `NotBeNull`, `BeNullOrEmpty`, `NotBeNullOrEmpty`, `NotBeNullOrWhiteSpace`, `StartWith`, `NotStartWith`, `EndWith`, `Contain`, `NotContain`, `Match` (wildcards `*` and `?`), `MatchRegex`, `HaveLength`, `BeOneOf`, `BeEquivalentTo`, `NotContainEquivalentOf`.

**Collections:** `BeEmpty`, `NotBeEmpty`, `BeNull`, `NotBeNull`, `BeNullOrEmpty`, `HaveCount`, `HaveCountGreaterThan`, `HaveCountGreaterThanOrEqualTo`, `Contain` (an item, several items, a collection or a predicate), `NotContain`, `ContainSingle`, `OnlyContain`, `Equal`, `NotEqual`, `OnlyHaveUniqueItems`, `BeInAscendingOrder`, `BeInDescendingOrder` (with a key selector or a comparer), `AllSatisfy`, `NotIntersectWith`, `NotContainEquivalentOf`, `BeSubsetOf`, `BeSameAs`, `EndWith`, `BeEquivalentTo` (any order unless `WithStrictOrdering`).

**Dictionaries:** `ContainKey`, `NotContainKey`, `ContainKeys`, plus the collection assertions.

**Delegates:** `Throw<T>`, `ThrowAsync<T>`, `NotThrow`, `NotThrowAsync`. `T` matches a type derived from it. Then `WithMessage` (wildcard pattern), `WithParameterName` and `Which`. `Invoking` works as an extension on any subject and as `FluentActions.Invoking` and `FluentActions.Awaiting`.

**Chains:** `.And` returns to the same assertions. `.Which` gives the matched item from `ContainSingle`, the typed value from `BeOfType<T>` and the exception from `Throw`. `.Subject` gives the value from `NotThrowAsync` on a function with a result.

## What a failure looks like

```
Expected name to be "Juan Dela Cruz", but found "Juan Dela Kruz".
  They differ at index 10: "Cruz" against "Kruz".
```

```
Expected xs to equal the expected items, but it has 4 items, expected 3.
  They differ at index 2: expected 3, found 9.
```

```
Expected act to throw InvalidOperationException, but it threw ArgumentException:
  "Name is required."
```

`BeEquivalentTo` lists every difference with its member path:

```
Expected package to be equivalent to the expected Bundle, but:
  Name was "Alpha", expected "Alpha basic".
  Tests[1] expected "AAA" was not found.
```

Messages are built only when an assertion fails. A passing assertion on a value type, string or bool allocates 0 bytes.

## Custom assertions

Assertion types are readonly structs, so you extend Vouch with extension methods, not by inheriting. Report a failure with `Assertion.Fail(message, because)` from `Vouch.Sdk`; `because` is optional. It works like a built-in failure: inside an `AssertionScope` it is collected, otherwise it is thrown through `VouchConfiguration.ExceptionFactory`, and a non-blank `because` text is added to the message. Without one, an outer reason that is already set still applies. `Assertion.Name(expression)` gives the subject name, or "value" when there is none.

Every assertion type has an `Expression` property with the text captured from the call site. `ExceptionAssertions` is the one exception: it has no `Expression`, and its message name comes from the action under test.

An extension method on an existing assertion type:

```csharp
using Vouch;
using Vouch.Sdk;

public static class MyAssertions
{
    public static AndConstraint<ObjectAssertions> BeEven(
        this ObjectAssertions assertions, string? because = null)
    {
        if (assertions.Subject is not int n || n % 2 != 0)
        {
            Assertion.Fail(
                $"Expected {Assertion.Name(assertions.Expression)} to be an even number, but found {assertions.Subject}.",
                because);
        }

        return new(assertions);
    }
}
```

A type of your own needs its own `Should()` and a readonly struct. Take the expression text with `[CallerArgumentExpression]`:

```csharp
using System.Runtime.CompilerServices;
using Vouch;
using Vouch.Sdk;

// Placeholder type for this example.
public sealed record Money(decimal Amount, string Currency);

public static class MoneyExtensions
{
    public static MoneyAssertions Should(this Money? subject,
        [CallerArgumentExpression(nameof(subject))] string? expression = null)
        => new(subject, expression);
}

public readonly struct MoneyAssertions
{
    public MoneyAssertions(Money? subject, string? expression)
    {
        Subject = subject;
        Expression = expression;
    }

    public Money? Subject { get; }
    public string? Expression { get; }

    public AndConstraint<MoneyAssertions> BeIn(string currency, string? because = null)
    {
        if (Subject?.Currency != currency)
        {
            Assertion.Fail(
                $"Expected {Assertion.Name(Expression)} to be in {currency}, but found {Subject?.Currency ?? "null"}.",
                because);
        }

        return new(this);
    }
}
```

Both examples work inside `AssertionScope`. Build the message only inside the failing branch, so a passing assertion allocates nothing.

Vouch reads expressions only from `[CallerArgumentExpression]` and never walks the stack, so there is no attribute to put on your methods.

## Moving from FluentAssertions

1. Change the package reference from `FluentAssertions` to `Vouch`.
2. Change `using FluentAssertions;` to `using Vouch;`.
3. If you use the time helpers, add the `Vouch.Time` package. `using FluentAssertions.Extensions;` goes away, because the helpers are in namespace `Vouch`.

`Vouch.Time` has no `AddMicroseconds`. On .NET 8 and later the built-in `AddMicroseconds(double)` is chosen over an extension method, so the FluentAssertions one was never reached either.

Vouch shares method names and meanings with FluentAssertions 8. It does not copy any of its code, and its message text is its own.

Not supported:

- `AssertionScope`.
- `becauseArgs` format arguments. The reason is one plain string.
- `BeEquivalentTo` options other than `WithStrictOrdering`.
- Global `AssertionOptions`, and custom assertion extension points. The time helpers (`5.Minutes()`, `.March(2026)`) are in the `Vouch.Time` package.

### Reason strings

Most assertions take an optional `string because`. Vouch appends ` Because {reason}.` to the failure message (a period is added if missing). A null or blank reason changes nothing, and a passing assertion pays nothing.

The reason overload exists on:

- Any value: `Be`, `NotBe`, `BeNull`, `NotBeNull`, `BeOfType`, `BeAssignableTo`, `Match`.
- Bool: `BeTrue`, `BeFalse`, `Be`, `NotBe`.
- Numbers: `Be`, `NotBe`, the four comparisons, `BePositive`, `BeInRange`.
- Strings: `Be`, `NotBe`, `BeEmpty`, `NotBeEmpty`, `BeNull`, `NotBeNull`, `BeNullOrEmpty`, `NotBeNullOrEmpty`, `NotBeNullOrWhiteSpace`, `StartWith`, `NotStartWith`, `EndWith`, `Contain`, `NotContain`, `Match`, `MatchRegex`, `HaveLength`, `BeOneOf`, `BeEquivalentTo`, `NotContainEquivalentOf`.
- Collections: `BeEmpty`, `NotBeEmpty`, `BeNull`, `NotBeNull`, `BeNullOrEmpty`, `HaveCount`, `Contain`, `NotContain`, `ContainSingle`, `OnlyContain`, `Equal`, `BeEquivalentTo`.
- Dictionaries: `ContainKey`, `NotContainKey`.
- Delegates: `Throw`, `NotThrow`, `ThrowAsync`, `NotThrowAsync`.

It does not exist on the date assertions, `BeApproximately`, `BeSameAs`, `NotBeSameAs`, `NotBeOfType`, `NotBeAssignableTo`, `ContainKeys`, or the other collection assertions (`HaveCountGreaterThan`, `NotEqual`, `OnlyHaveUniqueItems`, the ordering checks, `AllSatisfy`, `NotIntersectWith`, `BeSubsetOf`, `BeSameAs`, `EndWith`).

`Contain(T, because)` and `NotContain(T, because)` exist and win over the `params` form, as in FluentAssertions. On a collection of strings, `Contain("a", "b")` and `NotContain("a", "b")` read the second string as the reason, not as a second item. To check several items, pass a collection: `Contain(["a", "b"])`.

### Reason arguments

`because` is a single string. There is no `becauseArgs` and no format-string overload. To put values in the reason, use string interpolation:

```csharp
order.Total.Should().Be(100, $"order {order.Id} has no discount");
```

The interpolated string is built before the call, so it costs an allocation even when the assertion passes. Keep it for cases where the extra context is worth it.

### Custom exception type

A failing assertion throws `VouchException`. The class is not sealed. Adapter code can change what is thrown by setting `Vouch.Sdk.VouchConfiguration.ExceptionFactory`, a `Func<string, Exception>` that receives the final failure message. Setting it to null restores the default. The setting is global, and it is read only when an assertion fails.

The factory must be thread-safe and should return a new exception for each call. It receives the final message. If it throws or returns null, Vouch throws `VouchException`. With a custom factory, `Throw<VouchException>()` around code that runs a failing Vouch assertion no longer matches, because the failure is the custom type.

### Where Vouch differs on purpose

Vouch was checked against AwesomeAssertions (the Apache-2.0 fork of FluentAssertions 8) with a differential test project that runs edge inputs through both libraries and compares pass and fail. It was also tried on a large existing FluentAssertions test suite, switched over by changing the package and the `using`. Where Vouch differs from FluentAssertions:

- The reason sits at the end of the message. FluentAssertions places it mid-sentence.
- `Match<T>` on a null subject or a subject of another type fails with a message. FluentAssertions throws `NullReferenceException` or `InvalidCastException`.
- `Which` after a `Throw<T>` that matched several inner exceptions fails with a plain message.
- `WithMessage` passes when any matching inner exception matches.
- `Throw<T>` and `ThrowAsync<T>` look through the inner exceptions of an `AggregateException` (flattened) before checking the exception itself. An empty `AggregateException` fails `Throw<Exception>`.
- `WithMessage` ignores case and newline differences. An empty pattern throws `ArgumentException`.
- String `Match` with an empty pattern throws `ArgumentException`, and one trailing newline on the subject is ignored.
- `Be`, `NotBe` and `BeEquivalentTo` on objects treat numbers of different types with the same value as equal (`1` and `1L`, `1` and `1.0`). `BeOneOf` uses plain `Equals`, so mixed types do not match.
- A `decimal` equals a `double` or `float` only when both round trips match. `NaN` and overflow never equal, except that a `float` `NaN` equals a `double` `NaN`.
- String `BeEquivalentTo(null)` does not throw. Null equals null only.
- `BeEquivalentTo` detects cycles and has a depth limit, so a graph that refers to itself fails with a message.

## Benchmarks

`benchmarks/Vouch.Benchmarks` compares Vouch with FluentAssertions 8.3.0 using BenchmarkDotNet. It covers passing `int Be`, `string Be`, `HaveCount` and `Contain` on a 100 item list, `ThrowAsync<T>().WithMessage`, and `BeEquivalentTo` on one record with 6 members, a list of 100 records in reverse order, and a list of 1,000 `Row(long Id, string Name)` records in reverse order.

Targets: 0 bytes on passing value type, string and bool assertions, and `BeEquivalentTo` at least 5 times faster and 5 times lighter on memory than FluentAssertions. Both are met on an Apple M1 with .NET 10:

| | Vouch | FluentAssertions |
|---|---:|---:|
| Passing `int Be` | 0.58 ns, 0 B | 131.6 ns, 1,072 B |
| Passing `string Be` | 2.83 ns, 0 B | 503.4 ns, 3,120 B |
| `BeEquivalentTo`, one record | 865 ns, 960 B | 29.2 us, 106,426 B |
| `BeEquivalentTo`, 100 records reordered | 142.6 us, 87,648 B | 1,085 ms, 1,758,949,096 B |
| `BeEquivalentTo`, 1,000 rows reordered | 54.2 ms, 24,122,264 B | 5,667 ms, 10,457,191,256 B |

The Vouch `BeEquivalentTo` memory figures were measured on 2026-12-08 with the short job. The Vouch `BeEquivalentTo` times were last updated on 2026-11-06 (#45) and were not measured again.

Full tables in [benchmarks/RESULTS.md](benchmarks/RESULTS.md).

## Licence

[MPL-2.0](LICENSE).
