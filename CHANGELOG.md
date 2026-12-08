# Changelog

## Unreleased

### Fixed

- A failure message that prints a `Task`, `ValueTask` or `Lazy<T>` keeps its safe member (`Status`, `IsCompleted`, `IsValueCreated`) in a trimmed or Native AOT app, and prints the type name alone if that member is missing anyway. Before, a missing member made the message read every public property, so a pending `Task<T>` could block on `Result` and a `Lazy<T>` could run its factory (#52). Under Native AOT these values printed as `Task<Int32> { }`; they now print `Task<Int32> { Status = WaitingForActivation }`.
- `BeEquivalentTo` compares a `Task`, `ValueTask` or `Lazy<T>` with `Equals` whether or not trimming left its safe member, so it no longer reads `Result` or `Value` when that member is missing (#52).
- `BeEquivalentTo` on a `Lazy<T>` subclass, such as `Lazy<T, TMetadata>`, no longer reads `Value`, so it does not run the factory. It compares the two with `Equals`, as it does for `Lazy<T>`, so two separate lazies that would produce equal values are no longer equivalent. A failure message prints such a value as `Lazy<Int32, String> { IsValueCreated = false }`, with the `IsValueCreated` that `Lazy<T>` declares; before, it printed what `Lazy<T>.ToString()` returns (#52).
- A `Task` subclass that hides `Status` with a property of another type gets a verdict from `BeEquivalentTo`, and a failure message prints the task's own `Status`. Before, `BeEquivalentTo` threw `AmbiguousMatchException` and the message printed `<threw AmbiguousMatchException>`. `ComparingByMembers<T>()` for such a subclass no longer throws either: as for any task, it reads every member, `Result` included (#52).

### Changed

- Only `ValueTask` and `ValueTask<T>` are treated as value tasks. Before, any type in namespace `System.Threading.Tasks` whose name starts with "ValueTask" and that has a public `IsCompleted` property was printed with `IsCompleted` alone and compared with `Equals`. Such a type is now printed and compared like any other type (#52).
- `BeEquivalentTo` creates its table of compared pairs only when it is needed (#48). One record allocates 960 B, down from 1,600 B, and 100 reordered records 87,648 B, down from 165,312 B. The comparison keeps a count of its work: one for each object, collection and dictionary it walks, one for each item and entry, one for every 8 members of an object and one for every 256 characters of a string. An equal pair that counts 16 or more is recorded when it is first compared. A smaller one is recorded when it is reached again while it is the one pair the comparison keeps. Once that happens, or once the count reaches 1,024, every equal pair is recorded, as all of them were before this change. A pair first compared before that point has no record, so after it the pair can be compared again once for each greater depth it is reached at. The work added over recording every pair is bounded for a given depth limit, by about 1,024 of the count for each depth, whatever the size of the graph. That is the price of the smaller figures: a list or a set of rows with fewer than 1,022 items that goes round 91 or more small shared objects reads up to 3.5 times as many members as before, and from 1,022 items it reads the same. 7 members or a string of 255 characters add nothing to the count. The result and the failure message do not change.

## 0.4.0

This release adds the first opt-in package from #20. Vouch itself has no changes since 0.3.0.

### Added

- `Vouch.Time`, a new package with the FluentAssertions 8 time helpers: `5.Minutes()`, `1.March(2026).At(10, 30)`, `Before`, `After`, `AsUtc`, `WithOffset` and the rest. It has no dependencies, the helpers are in namespace `Vouch`, and the differential tests check each one against AwesomeAssertions (#20). Nanoseconds are rounded to a tick through double, halves to even, so values above about 9e17 ns can be a few ticks off the exact nearest tick, as in FluentAssertions.

## 0.3.0

Breaking changes come first. All of them land before 1.0, as the roadmap in #20 planned.

### Breaking

- The `BeEquivalentTo` configure callback takes `EquivalencyOptions<TExpectation>`, and the non-generic `EquivalencyOptions` is internal (#2). `x.Should().BeEquivalentTo(y, o => o.WithStrictOrdering())` compiles unchanged. Code that names `EquivalencyOptions` in a callback type does not.
- `NotThrow()` on a `Func<T>` returns `AndWhichConstraint<FunctionAssertions<T>, T>`, so `.Which` is the returned value (#1, #11).
- `Guid`, `char`, `sbyte`, `ushort`, `uint`, `ulong`, `Half`, `TimeOnly`, `Task`, `Task<T>`, `Stream`, `ImmutableArray<T>` and non-generic `IEnumerable` have their own `Should()` overloads (#11, #15, #17, #18). Every call that compiled before still compiles. Code that names the old assertion type, such as `ValueAssertions<Guid>`, does not.
- `MatchRegex(null)` and `BeParsableInto<T>(null)` are now ambiguous between overloads (#14).
- Keyed `BeInAscendingOrder` and `BeInDescendingOrder` return an ordering constraint that converts implicitly to the old `AndConstraint<TSelf>`. Source compiles unchanged, and binaries built against 0.2.0 need a rebuild (#15).
- A NaN or negative delta in `BeCloseTo`, `NotBeCloseTo` and `BeApproximately` throws `ArgumentOutOfRangeException`. Before, `BeApproximately` accepted a NaN delta when the values were equal (#17).
- Messages print a `TimeOnly` in round-trip format ("o"), including when it is nested in an object or a collection (#11).

### Added

- `AssertionScope` collects every failure inside a `using` block and throws one exception on dispose. It supports nested scopes, flows across `await`, keeps parallel tests apart, and has `Discard()` (#8). This builds on a single failure path that every assertion now uses (#7).
- `VouchException` is unsealed, and `VouchConfiguration.ExceptionFactory` lets an adapter package throw the test framework's own exception (#12). `because` stays a single string, and arguments go in by string interpolation.
- A public API for custom assertions: `Vouch.Sdk.Assertion.Fail(message, because)`, `Assertion.Name(expression)`, and `Expression` on each assertion type. Custom assertions obey `AssertionScope`, `because` and the exception factory (#9).
- Equivalency options: `Excluding`, `Including`, `ExcludingMissingMembers`, `WithMapping`, `Using` (for a type or a member), `ComparingByMembers`, `ComparingByValue`, `WithoutStrictOrdering`, `IgnoringCyclicReferences`, `WithMaxDepth` and `RespectingRuntimeTypes` (#10).
- Value formatters: `IValueFormatter`, `VouchConfiguration.Formatters`, `[ValueFormatter]` with `AddFormattersFrom(assembly)`, and `VouchConfiguration.Formatting` (`MaxDepth`, `MaxItems`, `MaxLines`) (#19).
- Strings: occurrence constraints (`Exactly`, `AtLeast`, `AtMost`, `MoreThan`, `LessThan`), `StartWithEquivalentOf`, `EndWithEquivalentOf`, `MatchEquivalentOf`, `BeUpperCased`, `BeLowerCased`, `BeNullOrWhiteSpace`, `NotMatch`, `MatchRegex` and `NotMatchRegex` with a `Regex` or options (1 second timeout), `BeParsableInto`, `NotEndWith`, `ContainAll`, `ContainAny`, `NotContainAll`, `NotContainAny`, and the Not forms (#13, #14).
- Collections: `HaveElementPreceding`, `HaveElementSucceeding`, `ContainEquivalentOf`, `NotBeEquivalentTo`, `SatisfyRespectively`, `Satisfy`, `AllBe`, `AllBeOfType`, `AllBeAssignableTo`, `AllBeEquivalentTo`, `ContainInOrder`, `ContainInConsecutiveOrder`, `NotHaveCount`, `HaveCountLessThan`, `HaveCountLessThanOrEqualTo`, `HaveSameCount`, `IntersectWith`, `NotIntersectWith`, `NotContainNulls`, `ThenBeInAscendingOrder`, `ThenBeInDescendingOrder`, and `HaveElementAt` returning the element as `Which` (#11, #13, #15).
- Dictionaries: `ContainValue`, `ContainValues`, `NotContainValue`, `NotContainValues`, `Contain` and `NotContain` for pairs, `Equal`, `NotEqual`, `WhoseValue` and `NotContainKeys` (#13, #16).
- Numbers, dates and nullables: `BeCloseTo`, `NotBeCloseTo`, `BeNegative`, `BeNaN`, `BeFinite` and their Not forms; `HaveValue` and `NotHaveValue`; `BeSameDateAs`; `HaveYear` through `HaveSecond`; and `BeWithin(span).Before` and `.After` (#17).
- Guid, enum, char, unsigned, `TimeOnly` and `TimeSpan` assertions: `BeEmpty` and `NotBeEmpty` on `Guid`; `BeDefined`, `HaveFlag`, `HaveValue`, `HaveSameNameAs` and `HaveSameValueAs` on enums, with no boxing; `BeCloseTo`, `BePositive` and `BeNegative` on `TimeSpan` (#11).
- Tasks, timing and streams: `CompleteWithinAsync`, `NotCompleteWithinAsync`, `ThrowExactly`, `ThrowExactlyAsync`, `ThrowWithinAsync`, `NotThrowAfter`, `Where` on exception assertions, `WithInnerException` and `WithInnerExceptionExactly`, `ExecutionTime` and `ExecutionTimeOf`, and the stream assertions (#13, #18).

### Changed

- `BeInAscendingOrder` and `BeInDescendingOrder`, with or without a key selector and in `ThenBe...`, compare strings ordinally. They used the culture-sensitive default comparer, so `["B", "a"]` passed or failed depending on the machine culture. Pass an `IComparer<T>` for culture order.
- `BeEquivalentTo` fails when `Excluding` or `Including` leaves no member to compare on the root object, as AwesomeAssertions does. Before, it passed.
- `BeCloseTo` on `DateTime` and `DateTimeOffset` (and their nullable forms) throws `ArgumentOutOfRangeException` for a negative precision, like the number and `TimeSpan` overloads.
- Shared build settings moved to `Directory.Build.props` (#6).
- `IsTrimmable` and `IsAotCompatible` are back on the library (#30). Every `BeEquivalentTo`, `NotBeEquivalentTo`, `AllBeEquivalentTo`, `ContainEquivalentOf` and `NotContainEquivalentOf` overload, and `EquivalencyOptions<T>.ComparingByMembers`, now carries `RequiresUnreferencedCode`. Under trimming the comparison uses only the members that survive, so equal objects can fail and unequal ones can pass. Under Native AOT `BeEquivalentTo` on user types does not work. This behaviour is unchanged from before; the change adds the warnings.
- The README benchmark table shows current Vouch memory figures. One record allocates 1.56 KB, not 960 B, and 100 reordered records 161 KB, not 89 KB. The 5x targets against FluentAssertions still hold.

## 0.2.0

- `Func<ValueTask>` and `Func<ValueTask<T>>` now have their own `Should` overloads, so `Throw`, `NotThrow`, `ThrowAsync` and `NotThrowAsync` see the exception (#22). `.Which` after `NotThrow()` on a `Func<ValueTask<T>>` is now `T` instead of the `ValueTask`, and the sync `Throw` and `NotThrow` run the delegate on a thread-pool thread.
- Failure messages cut each string and each `ToString` result at 200 characters, and sequences that do not know their size are no longer walked to the end (#24). A cut never splits a surrogate pair.
- `Half.NaN.Should().BeLessThan(...)` and the other three ordering assertions on values without a numeric `Should` overload now fail when either side is NaN (#25).
- `BeEquivalentTo` stays fast on graphs that share references and on large unordered collections of types with their own equality (#23).

## 0.1.0

First release.

- `.Should()` for objects, bools, numbers, nullable numbers, strings, dates (`DateTime`, `DateTimeOffset`, `DateOnly`), collections, dictionaries and delegates.
- `BeEquivalentTo` compares member by member, any order unless `WithStrictOrdering`, and lists every difference with its member path.
- `Throw<T>`, `ThrowAsync<T>`, `NotThrow`, `NotThrowAsync`, with `WithMessage`, `WithParameterName` and `Which`.
- `.And`, `.Which` and `.Subject` chains.
- An optional reason string on most assertions, appended to the failure message.
- One `VouchException` type. Vouch references no test framework. Failures show as plain test failures in xUnit v2, xUnit v3, NUnit and MSTest.
- No runtime dependencies. Targets `net8.0` and `net10.0`.
