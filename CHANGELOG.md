# Changelog

## Unreleased

### Fixed

- `NotBeEquivalentTo` and `NotContainEquivalentOf` on a collection no longer pass when the comparison was cut short by a cyclic reference, the depth limit, the item cap or a member that threw and nothing else differs. Before, each of those counted as a difference, so two identical cyclic graphs were "not equivalent" and the assertion passed. Now a cut is not a difference and the walk goes on past it. The assertion passes when a difference is found anywhere, whether it comes before or after the cut. It fails when nothing but cuts was found, and says what stopped it. On a graph that both shares and cycles, a difference that can only be reached through a part already cut may not be found, so the assertion fails as unfinished rather than pass: `Expected xs not to be equivalent to [...], but the two could not be compared to the end: [0].Child.Parent is a cyclic reference.` `NotBeEquivalentTo(expected, o => o.IgnoringCyclicReferences())` walks a cyclic graph to the end. In an unordered list, a subject item that differs from every expected item left open is a difference, whatever the cut items turn out to be. Once one item of a list was left open, each later item stops at the first item it may match, so a difference that only another pairing would show can be missed. The scalar members of an object are compared first, so `NotContainEquivalentOf` tells most items apart without walking a large or cyclic member, but a difference nested under such a member is found by walking that member again for each item.
- `BeEquivalentTo` no longer passes when it counts more than `int.MaxValue` differences. An object with nine members that hold the same child, ten levels deep, counts one differing leaf 3,486,784,401 times. The count stopped at `int.MaxValue`, the next difference wrapped it below zero, and that read as no difference. The count now stays at `int.MaxValue`.
### Changed

- A `DateTime`, `DateTimeOffset`, `DateOnly` or `TimeOnly` inside a `Tuple`, `ValueTuple` or `DictionaryEntry` prints as it does on its own, in round-trip form: `(1, 2026-01-01T10:00:01.0050000)` where it printed `(1, 01/01/2026 10:00:01)`. Before, two items that differed only in a fraction of a second, or two `TimeOnly` items that differed only in seconds, printed the same text on both sides of a failure message. A test that pins a message with a date inside a tuple needs an update.
### Fixed

- `BeEquivalentTo` compares a member that hides a base member with `new` once, as the derived member. Before, a base member hidden by one of another type was listed too and looked up on the subject by name, which gave the derived member, so two identical objects failed with `Id was 1, expected "a"` and a difference in the hidden base member went unseen. The hidden base member is now left out of the comparison, and a failure message prints `Derived { Id = 1 }` where it printed `Derived { Id = 1, Id = "a" }`.
- `BeEquivalentTo` compares an array with more than one dimension, such as `int[,]`, and a `BitArray` item by item. Before, both failed with `M threw RankException` or `Bits threw ArgumentException`, also when the two values were equal. An array with more than one dimension is equivalent only to an array with the same dimensions: `M is an array of 2 by 2, expected an array of 1 by 4`. Its items are numbered in one run, row after row, so the last item of a 2 by 2 array is `M[3]`.
- `BeEquivalentTo` and `Equal` on a dictionary report a subject key that no expected key asked for when the subject's comparer treats two expected keys as one. An ignore-case dictionary with keys `a` and `b` found both `a` and `A`, the counts agreed, 2 and 2, and the assertion passed without looking at `b`. `BeEquivalentTo` now reads the subject's `Comparer` or `KeyComparer` to tell, so one expected key for each subject key in another case still passes. A subject that hides its comparer, such as a `ReadOnlyDictionary` around an ignore-case dictionary or a dictionary type of your own, now has to hold each key the way the expected pairs write it: `Content-Type` against an expected `content-type` passed before and fails now with `unexpected key "Content-Type"`. `NotEqual` on such a subject no longer fails for two dictionaries that differ this way.
- A type that has a generic method beside the one Vouch looks up no longer breaks the lookup. `BeEquivalentTo` on a class with an `Equals(object)` override and a generic `Equals<T>(object)`, or on a record struct with a generic `PrintMembers<T>(StringBuilder)`, threw `AmbiguousMatchException` instead of giving a verdict. A failure message printed such a value, and a class with a `ToString()` override and a generic `ToString<T>()`, as `<threw AmbiguousMatchException>`. They are now compared and printed like any other type. A class whose only `ToString` is generic prints its members, `Row { V = 1 }`, where it printed its type name.
- `BeEquivalentTo` and `Equal` on a dictionary report a subject key that no expected key asked for when the subject's comparer treats two expected keys as one. An ignore-case dictionary with keys `a` and `b` found both `a` and `A`, the counts agreed, 2 and 2, and the assertion passed without looking at `b`. `BeEquivalentTo` now reads the subject's `Comparer` or `KeyComparer` to tell, so one expected key for each subject key in another case still passes. A subject that hides its comparer, such as a `ReadOnlyDictionary` around an ignore-case dictionary or a dictionary type of your own, now has to hold each key the way the expected pairs write it: `Content-Type` against an expected `content-type` passed before and fails now with `unexpected key "Content-Type"`. `NotEqual` on such a subject no longer fails for two dictionaries that differ this way. `Equal` reads the comparer of a `FrozenDictionary` too, as `BeEquivalentTo` does.

## 0.5.1

One security fix. Vouch.Time has no changes since 0.5.0.

### Security

- `BeEquivalentTo` no longer takes exponential time on nested collections that share items and differ. Each expected item is tried against every unused item of the subject, and a pair found different in such a trial was not remembered, so every level of nesting multiplied the work by about 9. An array that holds the same array 8 times took 8.7 seconds to fail at 7 levels and did not finish in 4 minutes at 9. A pair found different is now remembered for the parent pair it was found under, and both fail in under 30 ms. It is not reused under another parent: a different depth limit or other pairs above it can make the same pair match there. In a fuzz run of 2,000,000 comparisons the result and the differences the message lists did not change. The total in "... and N more differences" differed in 2, as it already does with the memo 0.5.0 added. In a second run of 600,000 comparisons with depth limits and lists matched in any order, 4 that pass on 0.5.0 fail now; those 4 also fail with every memo turned off. Not covered: the same shape when the shared item holds a cyclic reference, with or without `IgnoringCyclicReferences`.

## 0.5.0

The security fix comes first. Failure messages for tuples, pairs and dates inside them change text, and `BeEquivalentTo` on a `Lazy<T>` subclass or on a type that only looks like a `ValueTask` can change its result, so a test that pins a message or relies on that comparison may need an update. Vouch.Time has no changes since 0.4.0.

### Security

- A failure message stops below `MaxDepth` for nested `KeyValuePair`, `Tuple`, `ValueTuple` and `DictionaryEntry` values, and for a class that derives from `System.Tuple` unless it overrides `ToString`. Before, these had no depth limit: 1,000 nested pairs printed 1,000 levels although `MaxDepth` is 3, and deeply nested pairs, tuples or entries overflowed the stack and killed the test process (20,000 pairs were enough). A pair, tuple or entry that sits exactly at `MaxDepth` prints as before, so `Lines = [(a, 1)]` inside a list of orders still shows the line. One level further down it prints `{...}`, `(...)` or `[...]`.

### Fixed

- A failure message that prints a `Task`, `ValueTask` or `Lazy<T>` keeps its safe member (`Status`, `IsCompleted`, `IsValueCreated`) in a trimmed or Native AOT app, and prints the type name alone if that member is missing anyway. Before, a missing member made the message read every public property, so a pending `Task<T>` could block on `Result` and a `Lazy<T>` could run its factory (#52). Under Native AOT these values printed as `Task<Int32> { }`; they now print `Task<Int32> { Status = WaitingForActivation }`.
- `BeEquivalentTo` compares a `Task`, `ValueTask` or `Lazy<T>` with `Equals` whether or not trimming left its safe member, so it no longer reads `Result` or `Value` when that member is missing (#52).
- `BeEquivalentTo` on a `Lazy<T>` subclass, such as `Lazy<T, TMetadata>`, no longer reads `Value`, so it does not run the factory. It compares the two with `Equals`, as it does for `Lazy<T>`, so two separate lazies that would produce equal values are no longer equivalent. A failure message prints such a value as `Lazy<Int32, String> { IsValueCreated = false }`, with the `IsValueCreated` that `Lazy<T>` declares; before, it printed what `Lazy<T>.ToString()` returns (#52).
- A `Task` subclass that hides `Status` with a property of another type gets a verdict from `BeEquivalentTo`, and a failure message prints the task's own `Status`. Before, `BeEquivalentTo` threw `AmbiguousMatchException` and the message printed `<threw AmbiguousMatchException>`. `ComparingByMembers<T>()` for such a subclass no longer throws either: as for any task, it reads every member, `Result` included (#52).
- `Half`, `Int128`, `nint`, `NFloat`, `BigInteger`, `Complex`, `Vector2`, `Vector3` and `Vector4` values are written with the invariant culture, like the other number types. Before, `((Half)1.5).Should().Be((Half)2.5)` printed `2,5` and `1,5` under de-DE, and a negative `Int128`, `nint` or `BigInteger` took the culture's minus sign. An infinite `Half`, `NFloat` or `Complex` prints `Infinity` where en-US printed the infinity sign.
- A number or a date inside a `Tuple`, `ValueTuple` or `DictionaryEntry` is written with the invariant culture: `(1.5, -2)` under de-DE, where it printed `(1,5, -2)`. The text is the one the invariant culture always gave, `(1.5, 5)` and `(10/19/2026 20:30:15)`. Under en-US a number item prints as before, except that an infinite one prints `Infinity` where en-US printed the infinity sign. A date or time item prints the invariant form under en-US too: a `DateTime` item prints `01/05/2026 08:03:05` where en-US printed `1/5/2026 8:03:05 AM`, a `DateOnly` item `01/05/2026` where it printed `1/5/2026`, and a `TimeOnly` item `08:03` where it printed `8:03 AM`.
- Under Native AOT a `KeyValuePair` prints its key and value, where it printed `<threw NullReferenceException>`, and a tuple or a `DictionaryEntry` prints its items, where it printed its type name and `{ }`.

These still follow the machine culture, among others: `Quaternion`, `Plane`, `Matrix3x2`, `Matrix4x4`, `Vector<T>`, `CLong`, `System.Drawing.Point`, `PointF`, `Size` and `Rectangle`, the minus sign of an enum that holds an undefined negative value, and a type of your own whose `ToString` follows it.

### Changed

- Only `ValueTask` and `ValueTask<T>` are treated as value tasks. Before, any type in namespace `System.Threading.Tasks` whose name starts with "ValueTask" and that has a public `IsCompleted` property was printed with `IsCompleted` alone and compared with `Equals`. Such a type is now printed and compared like any other type (#52).
- `BeEquivalentTo` creates its table of compared pairs only when it is needed (#48). One record allocates 960 B, down from 1,600 B, and 100 reordered records 87,648 B, down from 165,312 B. The comparison keeps a count of its work: one for each object, collection and dictionary it walks, one for each item and entry, one for every 8 members of an object and one for every 256 characters of a string. An equal pair that counts 16 or more is recorded when it is first compared. A smaller one is recorded when it is reached again while it is the one pair the comparison keeps. Once that happens, or once the count reaches 1,024, every equal pair is recorded, as all of them were before this change. A pair first compared before that point has no record, so after it the pair can be compared again once for each greater depth it is reached at. The work added over recording every pair is bounded for a given depth limit, by about 1,024 of the count for each depth, whatever the size of the graph. That is the price of the smaller figures: a list or a set of rows with fewer than 1,022 items that goes round 91 or more small shared objects reads up to 3.5 times as many members as before, and from 1,022 items it reads the same. 7 members or a string of 255 characters add nothing to the count. The result and the failure message do not change.
- A tuple or `DictionaryEntry` item that can hold other values (a collection, a pair, a record or another object) is written by the formatter, so the depth limit reaches it. `(new List<int> { 1, 2 }, "a")` prints `([1, 2], a)` where it printed the list's type name. A pair inside a tuple prints `(["k"] = 1)` where it printed `([k, 1])`. A record item prints its text members quoted, `(Row { Code = "BBB", Qty = 2 })`. A `Lazy<T>` or `Task` item prints as it does outside a tuple, `(Lazy<Int32> { IsValueCreated = false })`. Text, enum, `Guid`, `TimeSpan` and null items print as before: `(1, a)`, `(1, )`.
- Each tuple item that prints as one text (a string, a number, or a value that prints its own `ToString`) is cut at 200 characters. An item the formatter writes (a collection, a pair, a record or another tuple) is not cut as a whole: each string in it is cut at 200 and a collection stops after `MaxItems`, as they do outside a tuple. `ValueTuple.Create(new List<string> { a, b })` with two strings of 150 characters prints both in full, 308 characters for the item. Before, the whole tuple was cut at 200.
- A tuple item that throws while it is written prints `<threw X>` in its own place, `(<threw InvalidOperationException>, 1)`. Before, the whole tuple printed `<threw InvalidOperationException>`. An item whose `ToString` returns null prints `null` where it printed nothing.
- A `System.Tuple` with eight or more items counts each `Rest` as one level. At the default `MaxDepth` it prints up to 28 items and then `...`, and one that sits exactly at `MaxDepth` prints 7 items and then `...`. A `ValueTuple` of any length prints every item, as before.
- A class that derives from `System.Tuple` and answers `ITuple` itself is read through its own indexer. Before, `Tuple.ToString` read the fields.
- A `ValueTuple` with eight type arguments whose `Rest` is the empty `ValueTuple` prints `(1, 2, 3, 4, 5, 6, 7)` where it printed `(1, 2, 3, 4, 5, 6, 7, )`.
- In a trimmed or Native AOT app an object inside a tuple prints the way an object prints there on its own, which can be without its members: `({ })` for an anonymous type in a trimmed app, where the tuple printed `({ Id = 1 })`.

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
