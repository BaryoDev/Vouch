using System.Diagnostics.CodeAnalysis;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Vouch;

internal static class Equivalency
{
    internal const int MaxDepth = 10;
    internal const int MaxListed = 10;
    internal const int MaxItems = 1_000_000;

    // An equal pair that took less work than this is not put in the settled-pair dictionary unless it is reached again.
    // Work is one for each object, collection or dictionary walked, plus one for each item and entry in them,
    // one for every 8 members of an object and one for every 256 characters of a string.
    internal const int MemoMinWork = 16;

    // How many other small equal pairs a kept pair outlives before the next one replaces it. The first
    // MemoShortStays kept pairs stay for MemoKeepShort, which finds a pair that neighbours share. Later ones stay
    // for MemoKeepLong, which finds one of many lookup objects. Each stay plus one is prime (17 and 181), and 181
    // is one more than a multiple of 60, so with rows of 2 to 6 small pairs each turnover lands on the next pair of the row.
    internal const int MemoKeepShort = 16;
    internal const int MemoShortStays = 2;
    internal const int MemoKeepLong = 180;

    // Once a comparison has done this much work, or has found a kept pair shared, every equal pair is settled,
    // as it was before the kept pair existed. A pair first walked before that point has no entry, so after it
    // the pair can be walked again once for each greater depth it is reached at. The work added over settling
    // every pair is bounded for a given depth limit, by about this much for each depth. The 100 reordered records
    // of the benchmark count 951 and have to stay under it to allocate no dictionary.
    internal const int MemoAllWork = 1024;

    // The shifts that turn a member count and a string length into work.
    internal const int MemberWorkShift = 3;
    internal const int StringWorkShift = 8;

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static bool AreEquivalent(object? subject, object? expectation, EquivalencyOptions options)
    {
        var run = new Comparison(options, collect: false, 0, stopOnFirst: true);
        run.CompareValues(subject, expectation);
        return run.Total == 0;
    }

    // For a negative assertion. A cut (a cyclic reference, the depth limit, the item cap, something that threw, an item
    // whose match could not be told) is not a difference, and the walk goes on past it. True means the two are
    // equivalent. False with a text in unfinished means no difference was found and something could not be compared
    // to the end. False with no text is a difference.
    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static bool AreEquivalent(object? subject, object? expectation, EquivalencyOptions options, out string? unfinished)
    {
        var run = new Comparison(options, collect: false, 0, stopOnFirst: true, noteUnfinished: true);
        run.CompareValues(subject, expectation);
        unfinished = run.Total == 0 ? run.Cut : null;
        return run.Total == 0 && unfinished is null;
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static void Require<TSubject, TExpectation>(TSubject subject, TExpectation expectation, Type expectedType, EquivalencyOptions options, string name)
    {
        if (typeof(TSubject) == typeof(TExpectation)
            && ScalarType<TSubject>.Is
            && !options.HasTypeRules
            && EqualityComparer<TSubject>.Default.Equals(subject, Unsafe.As<TExpectation, TSubject>(ref expectation)))
        {
            return;
        }

        Require((object?)subject, (object?)expectation, expectedType, options, name);
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static void Require(object? subject, object? expectation, Type expectedType, EquivalencyOptions options, string name)
    {
        if (subject is not null
            && expectation is not null
            && !options.HasTypeRules
            && MemberCache.ShapeOf(expectation.GetType()).Kind == TypeKind.Scalar
            && Comparison.ScalarEquals(subject, expectation))
        {
            return;
        }

        var run = new Comparison(options, collect: true, MaxListed, stopOnFirst: false);
        run.CompareValues(subject, expectation);
        if (run.Total > 0)
        {
            Fail.With(Message(name, expectation?.GetType() ?? expectedType, run.Differences, run.Total));
        }
    }

    internal static object?[] Snapshot(IEnumerable sequence)
    {
        var items = new List<object?>();
        foreach (var item in sequence)
        {
            if (items.Count == MaxItems)
            {
                throw new TooManyItemsException();
            }

            items.Add(item);
        }

        return items.ToArray();
    }

    private static class ScalarType<T>
    {
        public static readonly bool Is = MemberCache.IsScalarType(typeof(T));
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static bool IsCollection(Type type) =>
        MemberCache.ShapeOf(type).Kind is TypeKind.Sequence or TypeKind.Dictionary;

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static bool ElementsAreCollections(Type sequence)
    {
        foreach (var contract in sequence.GetInterfaces())
        {
            if (contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                return IsCollection(contract.GetGenericArguments()[0]);
            }
        }

        return false;
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static bool IsDictionary(object value) =>
        MemberCache.ShapeOf(value.GetType()).Kind == TypeKind.Dictionary;

    public static EquivalencyOptions Options<TExpectation>(Func<EquivalencyOptions<TExpectation>, EquivalencyOptions<TExpectation>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return EquivalencyOptions<TExpectation>.Resolve(configure);
    }

    private static string Message(string name, Type expectedType, List<Difference> differences, int total)
    {
        var sb = new StringBuilder("Expected ").Append(name).Append(" to be equivalent to the expected ")
            .Append(Formatter.IsAnonymous(expectedType) ? "anonymous type" : Formatter.TypeName(expectedType)).Append(", but:");
        for (var i = 0; i < differences.Count; i++)
        {
            sb.Append("\n  ");
            if (differences[i].Path.Length > 0)
            {
                sb.Append(differences[i].Path).Append(' ');
            }

            sb.Append(differences[i].Description).Append('.');
        }

        if (total > differences.Count)
        {
            var more = total - differences.Count;
            sb.Append("\n  ... and ").Append(more).Append(more == 1 ? " more difference" : " more differences");
        }

        return sb.ToString();
    }
}

internal sealed class TooManyItemsException : Exception
{
}

internal sealed class Comparison
{
    private enum Segment : byte
    {
        Member,
        Index,
        Key,
    }

    private enum Kind : byte
    {
        Mismatch,
        NotFound,
        Count,
        NoMember,
        NoKey,
        UnexpectedKey,
        Cycle,
        Depth,
        Threw,
        TooMany,
        NoMembers,
        NoneSelected,
        Shape,
    }

    // What Add keeps: nothing, every difference up to the cap, or, for a negative assertion, no difference text but the
    // first cut. A cut is counted apart from Total.
    private enum Keep : byte
    {
        Nothing,
        Differences,
        Unfinished,
    }

    private struct Step
    {
        public Segment Kind;
        public string? Name;
        public int Index;
        public object? Key;
    }

    private readonly struct PairKey : IEquatable<PairKey>
    {
        private readonly object _subject;
        private readonly object _expectation;
        private readonly EquivalencyOptions _options;

        public PairKey(object subject, object expectation, EquivalencyOptions options)
        {
            _subject = subject;
            _expectation = expectation;
            _options = options;
        }

        public bool Equals(PairKey other) =>
            ReferenceEquals(_subject, other._subject) && ReferenceEquals(_expectation, other._expectation) && ReferenceEquals(_options, other._options);

        public override bool Equals(object? obj) => obj is PairKey other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(_subject), RuntimeHelpers.GetHashCode(_expectation), RuntimeHelpers.GetHashCode(_options));
    }

    // A pair already walked to the end. Failures 0: equal at Depth or less. Failures above 0: that many differences
    // at Depth. Failures below 0: a stop-on-first walk found the pair different under frame -Failures (see _frame),
    // and Depth is the depth it is known equal at, 0 for none.
    private readonly record struct Settled(int Depth, int Failures);

    // For a negative assertion: a pair walked to the end except for something that could not be compared, and the first
    // such cut inside it. Reaching it again at Depth or deeper counts that cut again, so it is never taken for equal and
    // not walked again. Reached shallower, it is walked again: the depth limit may have cut it short.
    private readonly record struct SettledCut(int Depth, string Cut);

    // Created with the first of them. Most comparisons need none, so they cost one field, not three.
    private sealed class Caches
    {
        public Dictionary<object, object?[]>? Arrays;
        public Dictionary<object, DictionaryView>? Views;
        public Dictionary<PairKey, Settled>? Settled;

        // Only a negative assertion (Keep.Unfinished) has these, so the others pay nothing for them.
        public Dictionary<PairKey, SettledCut>? SettledCuts;
        public string? Cut;
        public string? Inconclusive;
        public int Cuts;

        // The cut count when the list being matched started.
        public int ListCutsBefore;
    }

    private static readonly List<Difference> NoDifferences = new();

    private readonly Keep _keep;
    private readonly int _maxListed;
    private List<Difference>? _differences;
    private Caches? _caches;
    private readonly List<Step> _path = new();
    private readonly List<object> _pairs = new();
    private int _ignoredCycles;
    private int _work;

    // Each pair entered gets a new frame number, so one number stands for one exact stack of pairs and one depth.
    // A difference found by a probe is reused only under the frame it was found in: the any-order matcher does not
    // rematch, so under another depth limit or other pairs above it (a cycle, or one that is ignored) a pair that
    // failed can match.
    private int _frame;
    private int _frames;

    // One equal pair that was too small for the dictionary, the depth it was proven at, and an age that counts
    // the other small pairs finished since. The age runs on through the short stays and then round the long one.
    private object? _keptSubject;
    private object? _keptExpectation;
    private int _keptDepth;
    private byte _keptAge;

    private bool _quiet;
    private bool _stopOnFirst;

    public Comparison(EquivalencyOptions options, bool collect, int maxListed, bool stopOnFirst, bool noteUnfinished = false)
    {
        Options = options;
        _keep = collect ? Keep.Differences : noteUnfinished ? Keep.Unfinished : Keep.Nothing;
        _maxListed = maxListed;
        _stopOnFirst = stopOnFirst;
        _quiet = !collect;
        if (_keep == Keep.Unfinished)
        {
            _caches = new Caches();
        }
    }

    public List<Difference> Differences => _differences ?? NoDifferences;

    public bool CapReached => !_quiet && _differences is not null && _differences.Count >= _maxListed;

    public object?[] Elements(object sequence)
    {
        if (sequence is object?[] direct)
        {
            return direct;
        }

        // CopyTo cannot fill an object[] from an array with more than one dimension, and a few collections
        // (BitArray) refuse that target. Those are read by enumeration below.
        if (sequence is ICollection collection && sequence is not Array { Rank: > 1 })
        {
            if (collection.Count > Equivalency.MaxItems)
            {
                throw new TooManyItemsException();
            }

            var copy = new object?[collection.Count];
            try
            {
                collection.CopyTo(copy, 0);
                return copy;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidCastException or ArrayTypeMismatchException)
            {
            }
        }

        var arrays = (_caches ??= new Caches()).Arrays ??= new Dictionary<object, object?[]>(ReferenceEqualityComparer.Instance);
        if (!arrays.TryGetValue(sequence, out var items))
        {
            items = Equivalency.Snapshot((IEnumerable)sequence);
            arrays[sequence] = items;
        }

        return items;
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private DictionaryView View(object dictionary)
    {
        if (dictionary is IDictionary)
        {
            return DictionaryView.Of(dictionary);
        }

        var views = (_caches ??= new Caches()).Views ??= new Dictionary<object, DictionaryView>(ReferenceEqualityComparer.Instance);
        if (!views.TryGetValue(dictionary, out var view))
        {
            view = DictionaryView.Of(dictionary);
            views[dictionary] = view;
        }

        return view;
    }

    public EquivalencyOptions Options { get; }

    public int Total { get; private set; }

    // For a negative assertion: the first thing the walk could not compare to the end.
    public string? Cut => _caches?.Cut;

    private int Cuts => _keep == Keep.Unfinished ? _caches!.Cuts : 0;

    public bool Stop => _stopOnFirst && Total > 0;

    private bool Counting => !_stopOnFirst && (_quiet || (_differences is not null && _differences.Count >= _maxListed));

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public void CompareValues(object? subject, object? expectation)
    {
        if (expectation is null)
        {
            if (subject is not null)
            {
                Add(Kind.Mismatch, subject, expectation);
            }

            return;
        }

        if (subject is null)
        {
            Add(Kind.Mismatch, subject, expectation);
            return;
        }

        if (ReferenceEquals(subject, expectation))
        {
            return;
        }

        if (Options.HasTypeRules && Options.TypeComparers.TryGetValue(EquivalencyOptions.KeyOf(expectation.GetType()), out var comparer))
        {
            CompareWith(subject, expectation, comparer);
            return;
        }

        try
        {
            var shape = ShapeFor(expectation.GetType());
            switch (shape.Kind)
            {
                case TypeKind.Scalar:
                    if (expectation is string text)
                    {
                        _work += text.Length >> Equivalency.StringWorkShift;
                    }

                    if (!ScalarEquals(subject, expectation))
                    {
                        Add(Kind.Mismatch, subject, expectation);
                    }

                    return;
                case TypeKind.Equatable:
                    CompareEquatable(subject, expectation);
                    return;
                default:
                    if (!Compatible(subject, shape.Kind))
                    {
                        Add(Kind.Mismatch, subject, expectation);
                        return;
                    }

                    CompareStructure(subject, expectation, shape);
                    return;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AddThrew(ex);
        }
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public bool Probe(object? subject, object? expectation, int index)
    {
        var total = Total;
        var state = _keep == Keep.Unfinished ? _caches : null;
        var cuts = state?.Cuts ?? 0;
        var cut = state?.Cut;
        var inconclusive = state?.Inconclusive;
        var quiet = _quiet;
        var stop = _stopOnFirst;
        var pathCount = _path.Count;
        var pairCount = _pairs.Count;
        var cycles = _ignoredCycles;
        _quiet = true;
        _stopOnFirst = true;
        Total = 0;
        if (state is not null)
        {
            state.Cuts = 0;
            state.Cut = null;
            state.Inconclusive = null;
        }

        Push(index);
        CompareValues(subject, expectation);
        var equivalent = Total == 0 && (state is null || state.Cuts == 0);
        LastProbeInconclusive = Total == 0 && !equivalent;
        Restore(pathCount, pairCount);
        if (state is not null)
        {
            // A pair that was cut short and shows no difference is not known to differ. It is no match, and the item
            // it was tried for cannot be reported as not found.
            state.Inconclusive = inconclusive ?? (Total == 0 ? state.Cut : null);
            state.Cuts = cuts;
            state.Cut = cut;
        }

        Total = total;
        _quiet = quiet;
        _stopOnFirst = stop;
        if (!stop && !Options.IgnoreCycles)
        {
            // A cycle that failed the probe was counted so that no pair inside it was settled as different.
            // Outside the probe it means nothing, and the walk that does not stop settles as it did before.
            _ignoredCycles = cycles;
        }

        return equivalent;
    }

    // For a negative assertion: the last probe found no difference but was cut short.
    public bool LastProbeInconclusive { get; private set; }

    public bool IsNegative => _keep == Keep.Unfinished;

    // The any-order matcher notes where its list started, and gives back the outer list's mark. The mark lives here, in
    // the state a negative assertion has, because a field on the matcher would cost every positive assertion.
    public int BeginList()
    {
        if (_keep != Keep.Unfinished)
        {
            return 0;
        }

        var outer = _caches!.ListCutsBefore;
        _caches.ListCutsBefore = _caches.Cuts;
        return outer;
    }

    public void EndList(int outer)
    {
        if (_keep == Keep.Unfinished)
        {
            _caches!.ListCutsBefore = outer;
        }
    }

    // For a negative assertion: an earlier item of this list was left open, so the list can no longer be equivalent, and
    // the current item has a pair it may match. Looking on for a match it can walk to the end costs time for every item.
    // It can miss a difference that such a match would show, and then the assertion fails as unfinished.
    public bool ItemIsOpen() => _keep == Keep.Unfinished && _caches!.Cuts > _caches.ListCutsBefore && _caches.Inconclusive is not null;

    // The matcher starts each expected item here, so one item's cut probes are not held against the next.
    public void StartItem()
    {
        if (_keep == Keep.Unfinished)
        {
            _caches!.Inconclusive = null;
        }
    }

    // True when the item may still have a match: a pair it was tried against could not be compared to the end.
    public bool ReportNotFound(int index, object? expected)
    {
        if (_keep == Keep.Unfinished && _caches!.Inconclusive is { } unknown)
        {
            _caches.Inconclusive = null;
            NoteCut(unknown);
            return true;
        }

        Push(index);
        Add(Kind.NotFound, null, expected);
        _path.RemoveAt(_path.Count - 1);
        return false;
    }

    // The one place that decides how a type is compared; options can override the classification.
    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private TypeShape ShapeFor(Type type)
    {
        if (Options.HasTypeRules && Options.KindOverrides.TryGetValue(EquivalencyOptions.KeyOf(type), out var byValue))
        {
            return MemberCache.ShapeOf(type, byValue ? TypeKind.Equatable : TypeKind.Members);
        }

        return MemberCache.ShapeOf(type);
    }

    private void CompareWith(object subject, object expectation, Func<object, object, bool> comparer)
    {
        try
        {
            if (!comparer(subject, expectation))
            {
                Add(Kind.Mismatch, subject, expectation);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AddThrew(ex);
        }
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private bool Compatible(object subject, TypeKind expected)
    {
        var actual = ShapeFor(subject.GetType()).Kind;
        return expected switch
        {
            TypeKind.Dictionary => actual == TypeKind.Dictionary,
            TypeKind.Sequence => actual == TypeKind.Sequence,
            _ => actual != TypeKind.Scalar,
        };
    }

    private void CompareEquatable(object subject, object expectation)
    {
        try
        {
            if (!subject.Equals(expectation))
            {
                Add(Kind.Mismatch, subject, expectation);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AddThrew(ex);
        }
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private void CompareStructure(object subject, object expectation, TypeShape shape)
    {
        var pathCount = _path.Count;
        var pairCount = _pairs.Count;
        try
        {
            if (pathCount > Options.MaxDepth)
            {
                Add(Kind.Depth, null, null);
                return;
            }

            for (var i = 0; i < pairCount; i += 2)
            {
                if (ReferenceEquals(_pairs[i], subject) && ReferenceEquals(_pairs[i + 1], expectation))
                {
                    if (!Options.IgnoreCycles)
                    {
                        Add(Kind.Cycle, null, null);
                    }

                    // Counted when it is ignored, and when it fails a stop-on-first walk: either way what the pairs
                    // above it come to depends on where they were reached from, so they are not settled. A negative
                    // assertion counts the cycle as a cut, not a difference, and settles the pairs above it as cut.
                    if (Options.IgnoreCycles || (_stopOnFirst && _keep != Keep.Unfinished))
                    {
                        _ignoredCycles++;
                    }

                    return;
                }
            }

            // The root pair is compared once, so it is not worth a dictionary.
            // With path rules the same pair can differ by member path, so it is not memoized.
            var memoize = pathCount > 0
                && !Options.HasPathRules
                && !subject.GetType().IsValueType && !expectation.GetType().IsValueType;
            var key = default(PairKey);
            if (memoize)
            {
                key = new PairKey(subject, expectation, Options);
                if (_keep == Keep.Unfinished
                    && _caches!.SettledCuts is { } settledCuts
                    && settledCuts.TryGetValue(key, out var knownCut)
                    && pathCount >= knownCut.Depth)
                {
                    NoteCut(knownCut.Cut);
                    return;
                }

                var settled = _caches?.Settled;
                if (settled is not null && settled.TryGetValue(key, out var known))
                {
                    if (known.Failures <= 0 && pathCount <= known.Depth)
                    {
                        return;
                    }

                    // Stop-on-first is always quiet, so the difference is only counted.
                    if (known.Failures < 0 && _stopOnFirst && -known.Failures == _frame)
                    {
                        Total++;
                        return;
                    }

                    if (known.Failures > 0 && pathCount == known.Depth && Counting)
                    {
                        Total = (int)Math.Min((long)Total + known.Failures, int.MaxValue);
                        return;
                    }
                }

                // The kept pair is reached again: several members, items or rows hold these two objects.
                // That shows the graph shares small pairs, so from here on every equal pair is settled.
                if (ReferenceEquals(subject, _keptSubject) && ReferenceEquals(expectation, _keptExpectation))
                {
                    _keptSubject = null;
                    _keptExpectation = null;
                    _work = Math.Max(_work, Equivalency.MemoAllWork);
                    if (pathCount <= _keptDepth)
                    {
                        Settle(key, _keptDepth, 0);
                        return;
                    }
                }
            }

            var before = Total;
            var cutsBefore = Cuts;
            var cyclesBefore = _ignoredCycles;
            var workBefore = _work++;
            _pairs.Add(subject);
            _pairs.Add(expectation);
            var frame = _frame;
            _frame = _frames == int.MaxValue ? 0 : ++_frames;
            try
            {
                switch (shape.Kind)
                {
                    case TypeKind.Dictionary:
                        CompareDictionaries(subject, expectation);
                        break;
                    case TypeKind.Sequence:
                        CompareSequences(subject, expectation);
                        break;
                    default:
                        CompareMembers(subject, expectation, shape);
                        break;
                }
            }
            finally
            {
                _frame = frame;
            }

            // A subtree that hit an ignored cycle depends on the pairs above it, so it is not settled.
            if (memoize && _ignoredCycles == cyclesBefore)
            {
                if (Total != before)
                {
                    if (!_stopOnFirst)
                    {
                        Settle(key, pathCount, Total - before);
                    }
                    else if (_work - workBefore >= Equivalency.MemoMinWork && frame != 0)
                    {
                        // A probe that failed is asked again for every unused item of every level above it.
                        // Without this entry each level multiplies the work of the one below.
                        SettleDifferent(key, frame);
                    }
                }
                else if (Cuts != cutsBefore)
                {
                    // Walked to the end except for something that could not be compared. It is never taken for equal.
                    var settledCuts = _caches!.SettledCuts ??= new Dictionary<PairKey, SettledCut>();
                    settledCuts[key] = new SettledCut(pathCount, _caches.Cut!);
                }
                else if (_work - workBefore >= Equivalency.MemoMinWork || _work >= Equivalency.MemoAllWork)
                {
                    Settle(key, pathCount, 0);
                }
                else if (_keptSubject is null || KeptStayIsOver())
                {
                    // Too small to be worth a dictionary entry unless it turns out to be shared, so a small graph
                    // that shares nothing never creates the dictionary.
                    _keptSubject = subject;
                    _keptExpectation = expectation;
                    _keptDepth = pathCount;
                }
            }
        }
        catch (TooManyItemsException)
        {
            Restore(pathCount, pairCount);
            Add(Kind.TooMany, null, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Restore(pathCount, pairCount);
            AddThrew(ex);
        }
        finally
        {
            if (_pairs.Count > pairCount)
            {
                _pairs.RemoveRange(pairCount, _pairs.Count - pairCount);
            }
        }
    }

    // Counts one more small pair against the kept one and says whether it now gives way.
    private bool KeptStayIsOver()
    {
        const int LongFrom = Equivalency.MemoShortStays * (Equivalency.MemoKeepShort + 1);
        if (_keptAge < LongFrom)
        {
            return _keptAge++ % (Equivalency.MemoKeepShort + 1) == Equivalency.MemoKeepShort;
        }

        if (_keptAge < LongFrom + Equivalency.MemoKeepLong)
        {
            _keptAge++;
            return false;
        }

        _keptAge = LongFrom;
        return true;
    }

    private void Settle(PairKey key, int depth, int failures)
    {
        var settled = (_caches ??= new Caches()).Settled ??= new Dictionary<PairKey, Settled>();
        if (settled.TryGetValue(key, out var old) && old.Failures <= 0)
        {
            if (failures == 0)
            {
                if (depth > old.Depth)
                {
                    settled[key] = new Settled(depth, old.Failures);
                }

                return;
            }

            // A pair known equal at some depth keeps that over a difference count.
            if (old.Failures == 0 || old.Depth > 0)
            {
                return;
            }
        }

        settled[key] = new Settled(depth, failures);
    }

    // Records that a stop-on-first walk found the pair different under this frame. What is known about the depths
    // it is equal at stays. A difference count from a walk that does not stop gives way: it is counted again if needed.
    private void SettleDifferent(PairKey key, int frame)
    {
        var settled = (_caches ??= new Caches()).Settled ??= new Dictionary<PairKey, Settled>();
        var known = settled.TryGetValue(key, out var old) && old.Failures <= 0 ? old.Depth : 0;
        settled[key] = new Settled(known, -frame);
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private void CompareMembers(object subject, object expectation, TypeShape shape)
    {
        var subjectShape = MemberCache.ShapeOf(subject.GetType());
        var members = shape.Members;
        if (members.Length == 0)
        {
            Add(Kind.NoMembers, null, null);
            return;
        }

        _work += members.Length >> Equivalency.MemberWorkShift;
        var selected = 0;

        // A negative assertion reads the scalar members first. A difference there settles the pair before a cycle
        // or a large graph under another member is walked, which NotContainEquivalentOf does again for every item.
        var scalarsFirst = _keep == Keep.Unfinished;
        for (var i = 0; i < members.Length * (scalarsFirst ? 2 : 1) && !Stop; i++)
        {
            var member = members[i % members.Length];
            if (scalarsFirst && MemberCache.IsScalarType(member.Type) != i < members.Length)
            {
                continue;
            }

            var subjectName = member.Name;
            var isMapped = false;
            Func<object, object, bool>? memberComparer = null;
            if (Options.HasPathRules)
            {
                var memberPath = MemberPath(member.Name);
                if (!Options.IsSelected(memberPath))
                {
                    continue;
                }

                if (Options.Mappings.TryGetValue(memberPath, out var mapped))
                {
                    subjectName = mapped;
                    isMapped = true;
                }

                Options.PathComparers.TryGetValue(memberPath, out memberComparer);
            }

            selected++;

            var counterpart = subjectShape.Find(subjectName);
            if (counterpart is null)
            {
                if (Options.SkipMissingMembers && !isMapped)
                {
                    continue;
                }

                Add(Kind.NoMember, null, null, subjectName);
                continue;
            }

            var pathCount = _path.Count;
            _path.Add(new Step { Kind = Segment.Member, Name = member.Name });
            try
            {
                var actual = counterpart.Get(subject);
                var expected = member.Get(expectation);
                if (memberComparer is not null && actual is not null && expected is not null)
                {
                    CompareWith(actual, expected, memberComparer);
                }
                else
                {
                    CompareValues(actual, expected);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                AddThrew(ex);
            }

            _path.RemoveRange(pathCount, _path.Count - pathCount);
        }

        // Excluding or Including left nothing to compare at the root, as AwesomeAssertions reports. A nested object
        // whose members are all excluded passes there too. Skipping members the subject lacks does not count.
        if (selected == 0 && _path.Count == 0 && !Stop)
        {
            Add(Kind.NoneSelected, null, null);
        }
    }

    // Dot-joined member names down to this member; index and key steps are left out.
    private string MemberPath(string name)
    {
        var sb = new StringBuilder();
        foreach (var step in _path)
        {
            if (step.Kind == Segment.Member)
            {
                sb.Append(step.Name).Append('.');
            }
        }

        return sb.Append(name).ToString();
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private void CompareSequences(object subject, object expectation)
    {
        // The items of an array with more than one dimension are read in one run, so 2 by 2 and 1 by 4 would
        // look the same from here on.
        if (expectation is Array { Rank: > 1 } grid && !SameShape(subject, grid))
        {
            Add(Kind.Shape, subject, expectation);
            return;
        }

        var actual = Elements(subject);
        var expected = Elements(expectation);
        _work += expected.Length;
        if (actual.Length != expected.Length)
        {
            Add(Kind.Count, actual.Length, expected.Length);
            return;
        }

        if (Options.StrictOrdering)
        {
            for (var i = 0; i < expected.Length && !Stop; i++)
            {
                var pathCount = _path.Count;
                Push(i);
                CompareValues(actual[i], expected[i]);
                _path.RemoveRange(pathCount, _path.Count - pathCount);
            }

            return;
        }

        AnyOrderMatcher.Run(this, actual, expected);
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private void CompareDictionaries(object subject, object expectation)
    {
        var actual = View(subject);
        var expected = View(expectation);
        _work += expected.Count;
        var missing = false;
        foreach (var entry in expected.Entries())
        {
            if (Stop)
            {
                return;
            }

            if (!actual.TryGetValue(entry.Key, out var value))
            {
                missing = true;
                Add(Kind.NoKey, entry.Key, null);
                continue;
            }

            var pathCount = _path.Count;
            _path.Add(new Step { Kind = Segment.Key, Key = entry.Key });
            CompareValues(value, entry.Value);
            _path.RemoveRange(pathCount, _path.Count - pathCount);
        }

        if (missing || actual.Count > expected.Count)
        {
            foreach (var entry in actual.Entries())
            {
                if (Stop)
                {
                    return;
                }

                if (!expected.TryGetValue(entry.Key, out _))
                {
                    Add(Kind.UnexpectedKey, entry.Key, null);
                }
            }
        }
        else if (actual.Count == expected.Count)
        {
            var rules = KeyRules(subject);
            if (rules is null || !rules.Equals(KeyRules(expectation)))
            {
                ReportKeysNeverAskedFor(actual, expected, rules);
            }
        }
    }

    // Every expected key was found and the counts agree. A subject that treats two expected keys as one (an
    // ignore-case dictionary asked for "a" and "A") still has a key of its own that no expected key asked for.
    // With the subject's comparer the answer is exact. Without one, a key the expectation does not hold is reported.
    // A comparer that only implements the generic interfaces cannot be asked, so the check is skipped.
    private void ReportKeysNeverAskedFor(DictionaryView actual, DictionaryView expected, object? rules)
    {
        if (rules is not null and not IEqualityComparer and not IComparer)
        {
            return;
        }

        ISet<object>? asked = null;
        foreach (var entry in actual.Entries())
        {
            if (Stop)
            {
                return;
            }

            if (expected.TryGetValue(entry.Key, out _))
            {
                continue;
            }

            try
            {
                asked ??= AskedKeys(expected, rules);
                if (asked is not null && asked.Contains(entry.Key))
                {
                    continue;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // The comparer could not take these keys. The key counts as not asked for.
            }

            Add(Kind.UnexpectedKey, entry.Key, null);
        }
    }

    // The comparer a dictionary looks its keys up with, where it says so in a public Comparer or KeyComparer property.
    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private static object? KeyRules(object dictionary)
    {
        try
        {
            var shape = MemberCache.ShapeOf(dictionary.GetType());
            return (shape.Find("Comparer") ?? shape.Find("KeyComparer"))?.Get(dictionary);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    // The expected keys in a set that treats keys the way the subject does, or null when its comparer cannot be used here.
    private static ISet<object>? AskedKeys(DictionaryView expected, object? rules)
    {
        ISet<object> keys;
        if (rules is IEqualityComparer equality)
        {
            keys = new HashSet<object>(new KeyEquality(equality));
        }
        else if (rules is IComparer order)
        {
            keys = new SortedSet<object>(Comparer<object>.Create(order.Compare));
        }
        else
        {
            return null;
        }

        foreach (var entry in expected.Entries())
        {
            keys.Add(entry.Key);
        }

        return keys;
    }

    private sealed class KeyEquality(IEqualityComparer inner) : IEqualityComparer<object>
    {
        public new bool Equals(object? x, object? y) => inner.Equals(x, y);

        public int GetHashCode(object obj) => inner.GetHashCode(obj);
    }

    private static bool SameShape(object subject, Array expected)
    {
        if (subject is not Array actual || actual.Rank != expected.Rank)
        {
            return false;
        }

        for (var d = 0; d < expected.Rank; d++)
        {
            if (actual.GetLength(d) != expected.GetLength(d))
            {
                return false;
            }
        }

        return true;
    }

    private static string ShapeText(object? value)
    {
        if (value is not Array array)
        {
            return "not an array";
        }

        var sb = new StringBuilder("an array of ");
        for (var d = 0; d < array.Rank; d++)
        {
            if (d > 0)
            {
                sb.Append(" by ");
            }

            sb.Append(array.GetLength(d));
        }

        return sb.ToString();
    }

    internal static bool ScalarEquals(object subject, object expectation)
    {
        if (subject.Equals(expectation) || Numbers.Equal(subject, expectation))
        {
            return true;
        }

        if (subject is Enum a && expectation is Enum b && a.GetType() != b.GetType())
        {
            return Convert.ToDecimal(a) == Convert.ToDecimal(b);
        }

        return false;
    }

    private void Push(int index) => _path.Add(new Step { Kind = Segment.Index, Index = index });

    private void Restore(int pathCount, int pairCount)
    {
        if (_path.Count > pathCount)
        {
            _path.RemoveRange(pathCount, _path.Count - pathCount);
        }

        if (_pairs.Count > pairCount)
        {
            _pairs.RemoveRange(pairCount, _pairs.Count - pairCount);
        }
    }

    private void NoteCut(string cut)
    {
        var state = _caches!;
        if (state.Cuts != int.MaxValue)
        {
            state.Cuts++;
        }

        state.Cut ??= cut;
    }

    private void AddThrew(Exception ex) => Add(Kind.Threw, ex is TargetInvocationException { InnerException: { } inner } ? inner : ex, null);

    private void Add(Kind kind, object? actual, object? expected, string? name = null)
    {
        // A pair that could not be walked to the end is not known to differ, so it is not counted as a difference.
        if (_keep == Keep.Unfinished && kind is Kind.Cycle or Kind.Depth or Kind.Threw or Kind.TooMany)
        {
            var path = PathText();
            var text = Describe(kind, actual, expected, name);
            NoteCut(path.Length > 0 ? path + " " + text : text);
            return;
        }

        // The count stops at the cap. One more would wrap it below zero, and the assertion would pass.
        if (Total != int.MaxValue)
        {
            Total++;
        }

        if (_keep == Keep.Unfinished)
        {
            return;
        }

        if (_quiet || _keep == Keep.Nothing || (_differences is not null && _differences.Count >= _maxListed))
        {
            return;
        }

        (_differences ??= new List<Difference>()).Add(new Difference(PathText(), Describe(kind, actual, expected, name)));
    }

    private string Describe(Kind kind, object? actual, object? expected, string? name) => kind switch
    {
        Kind.Mismatch => $"was {Formatter.Format(actual)}, expected {Formatter.Format(expected)}",
        Kind.NotFound => $"expected {Formatter.Format(expected)} was not found",
        Kind.Count => $"has {Items((int)actual!)}, expected {Items((int)expected!)}",
        Kind.NoMember => $"has no member {name}",
        Kind.NoKey => $"has no key {Formatter.Format(actual)}",
        Kind.UnexpectedKey => $"has unexpected key {Formatter.Format(actual)}",
        Kind.Cycle => "is a cyclic reference",
        Kind.Depth => $"is nested deeper than {Options.MaxDepth} levels",
        Kind.TooMany => $"has more than {Equivalency.MaxItems} items, not compared",
        Kind.NoMembers => "has no members to compare",
        Kind.NoneSelected => "has no members found for comparison, all were excluded",
        Kind.Shape => $"is {ShapeText(actual)}, expected {ShapeText(expected)}",
        _ => $"threw {actual!.GetType().Name}: {((Exception)actual).Message}",
    };

    private static string Items(int count) => count == 1 ? "1 item" : $"{count} items";

    private string PathText()
    {
        if (_path.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (var step in _path)
        {
            switch (step.Kind)
            {
                case Segment.Member:
                    if (sb.Length > 0)
                    {
                        sb.Append('.');
                    }

                    sb.Append(step.Name);
                    break;
                case Segment.Index:
                    sb.Append('[').Append(step.Index).Append(']');
                    break;
                default:
                    sb.Append('[').Append(Formatter.Format(step.Key)).Append(']');
                    break;
            }
        }

        return sb.ToString();
    }
}
