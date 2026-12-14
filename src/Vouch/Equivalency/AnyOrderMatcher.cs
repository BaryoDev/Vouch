using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Vouch;

internal sealed class AnyOrderMatcher
{
    private const int IndexThreshold = 16;

    private readonly Comparison _run;
    private readonly object?[] _subject;
    private readonly bool[] _used;
    private Indexes? _indexes;
    private bool _cheap;
    private int _firstUnused;
    private bool _exactNumbers;

    private AnyOrderMatcher(Comparison run, object?[] subject)
    {
        _run = run;
        _subject = subject;

        // A negative assertion keeps a second flag per subject item after the used ones: it was cut short with no
        // difference, so it may still have a match. Fields would grow every matcher, and a positive assertion has no use for them.
        _used = new bool[run.IsNegative ? subject.Length * 2 : subject.Length];
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    public static void Run(Comparison run, object?[] subject, object?[] expected)
    {
        var matcher = new AnyOrderMatcher(run, subject) { _exactNumbers = SingleNumericType(subject, expected) };
        var outerList = run.BeginList();
        List<int>? open = null;
        for (var i = 0; i < expected.Length && !run.Stop; i++)
        {
            var item = expected[i];
            run.StartItem();
            matcher._cheap = run.CapReached;
            var match = i < subject.Length && !matcher._used[i] && matcher.Try(i, item, i)
                ? i
                : run.ItemIsOpen() ? -1 : matcher.Find(item, i);
            if (match < 0)
            {
                if (run.ReportNotFound(i, item))
                {
                    (open ??= new List<int>()).Add(i);
                }
            }
            else
            {
                matcher._used[match] = true;
            }
        }

        if (open is not null && !run.Stop)
        {
            matcher.ProveUnmatched(expected, open);
        }

        run.EndList(outerList);
    }

    // For a negative assertion. Some expected items may match a pair that was cut short. A subject item left over that
    // differs from every one of them has nothing to match, so the lists differ whatever the cut pairs turn out to be.
    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private void ProveUnmatched(object?[] expected, List<int> open)
    {
        for (var j = 0; j < _subject.Length; j++)
        {
            if (_used[j] || _used[_subject.Length + j])
            {
                continue;
            }

            var unmatched = true;
            foreach (var i in open)
            {
                if (_run.Probe(_subject[j], expected[i], i) || _run.LastProbeInconclusive)
                {
                    unmatched = false;
                    break;
                }
            }

            if (unmatched)
            {
                _run.StartItem();
                _run.ReportNotFound(open[0], expected[open[0]]);
                return;
            }
        }
    }

    // Probes one pair and notes a subject item that was cut short with no difference, so it may still have a match.
    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private bool Try(int node, object? item, int index)
    {
        if (_run.Probe(_subject[node], item, index))
        {
            return true;
        }

        if (_run.LastProbeInconclusive)
        {
            _used[_subject.Length + node] = true;
        }

        return false;
    }

    private static bool SingleNumericType(object?[] subject, object?[] expected)
    {
        Type? type = null;
        foreach (var items in new[] { subject, expected })
        {
            foreach (var item in items)
            {
                if (item is null || !(item is Enum || Numbers.IsNumber(item)))
                {
                    continue;
                }

                var current = item.GetType();
                if (type is null)
                {
                    type = current;
                }
                else if (type != current)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static int TopLevelHash(object value, bool exactNumbers)
    {
        if (!exactNumbers)
        {
            return ScalarHash(value);
        }

        switch (value)
        {
            case double d:
                return double.IsNaN(d) ? 1 : d == 0 ? 0 : d.GetHashCode();
            case float f:
                return float.IsNaN(f) ? 1 : f == 0 ? 0 : f.GetHashCode();
            default:
                return value.GetHashCode();
        }
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private static bool TrySequenceHash(Comparison run, object? item, out int hash)
    {
        hash = 0;
        if (item is null)
        {
            return false;
        }

        try
        {
            if (MemberCache.ShapeOf(item.GetType()).Kind != TypeKind.Sequence)
            {
                return false;
            }

            var elements = run.Elements(item);
            var sum = 0;
            foreach (var element in elements)
            {
                if (element is not null && MemberCache.IsScalarType(element.GetType()))
                {
                    sum = unchecked(sum + ScalarHash(element));
                }
            }

            hash = HashCode.Combine(elements.Length, sum);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private static bool TryHash(object? item, MemberGetter[] keys, out int hash)
    {
        hash = 0;
        if (item is null)
        {
            return false;
        }

        var shape = MemberCache.ShapeOf(item.GetType());
        if (shape.Kind == TypeKind.Scalar)
        {
            return false;
        }

        var code = new HashCode();
        try
        {
            for (var i = 0; i < keys.Length; i++)
            {
                var member = shape.Find(keys[i].Name);
                if (member is null)
                {
                    return false;
                }

                var value = member.Get(item);
                if (value is null)
                {
                    code.Add(0);
                }
                else if (MemberCache.IsScalarType(value.GetType()))
                {
                    code.Add(ScalarHash(value));
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }

        hash = code.ToHashCode();
        return true;
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private static bool TryHashEquatable(object? item, out int hash)
    {
        hash = 0;
        if (item is null)
        {
            return false;
        }

        try
        {
            if (MemberCache.ShapeOf(item.GetType()).Kind != TypeKind.Equatable)
            {
                return false;
            }

            hash = item.GetHashCode();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    private static int ScalarHash(object value)
    {
        if (value is Enum e)
        {
            var bits = ((IConvertible)e).GetTypeCode() == TypeCode.UInt64 ? unchecked((long)Convert.ToUInt64(e)) : Convert.ToInt64(e);
            return bits.GetHashCode();
        }

        return Numbers.IsNumber(value) ? Numbers.Hash(value) : value.GetHashCode();
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private int Find(object? item, int index)
    {
        HashIndex? hashIndex = null;
        var hash = 0;
        var equatable = false;
        if (item is not null && _subject.Length >= IndexThreshold && !_run.Options.HasTypeRules && !_run.Options.HasPathRules)
        {
            TypeShape? shape = null;
            try
            {
                shape = MemberCache.ShapeOf(item.GetType());
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
            }

            if (shape is null)
            {
                return _cheap ? -1 : Scan(item, index);
            }

            if (shape.Kind == TypeKind.Sequence)
            {
                if (TrySequenceHash(_run, item, out hash))
                {
                    hashIndex = (_indexes ??= new Indexes()).Sequences ??= HashIndex.Build(_run, _subject, null, sequences: true, false);
                }
            }
            else if (shape.Kind == TypeKind.Scalar)
            {
                hash = TopLevelHash(item, _exactNumbers);
                hashIndex = (_indexes ??= new Indexes()).Scalars ??= HashIndex.Build(_run, _subject, null, sequences: false, _exactNumbers);
            }
            else if (shape.Kind == TypeKind.Equatable && TryHashEquatable(item, out hash))
            {
                equatable = true;
                hashIndex = (_indexes ??= new Indexes()).Equatables ??= HashIndex.Build(_run, _subject, null, sequences: false, false, equatables: true);
            }
            else if (shape.Kind == TypeKind.Members && shape.Members.Length > 0 && TryHash(item, shape.Members, out hash))
            {
                var byType = (_indexes ??= new Indexes()).ByType ??= new Dictionary<Type, HashIndex?>();
                var type = item.GetType();
                if (!byType.TryGetValue(type, out hashIndex))
                {
                    hashIndex = HashIndex.Build(_run, _subject, shape.Members, sequences: false, false);
                    byType[type] = hashIndex;
                }
            }
        }

        if (hashIndex is null)
        {
            return _cheap && _subject.Length >= IndexThreshold && !_run.Options.HasTypeRules && !_run.Options.HasPathRules ? -1 : Scan(item, index);
        }

        if (hashIndex.Buckets.TryGetValue(hash, out var bucket))
        {
            var match = Walk(ref hashIndex.Heads[bucket], hashIndex.Next, item, index);
            if (match >= 0 || _run.ItemIsOpen())
            {
                return match;
            }
        }

        if (_cheap)
        {
            return -1;
        }

        var wild = Walk(ref hashIndex.WildcardHead, hashIndex.Next, item, index);
        return wild >= 0 || !equatable ? wild : Scan(item, index);
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private int Walk(ref int head, int[] next, object? item, int index)
    {
        var previous = -1;
        var node = head;
        while (node >= 0)
        {
            var following = next[node];
            if (_used[node])
            {
                if (previous < 0)
                {
                    head = following;
                }
                else
                {
                    next[previous] = following;
                }
            }
            else
            {
                if (Try(node, item, index))
                {
                    return node;
                }

                if (_run.ItemIsOpen())
                {
                    return -1;
                }

                previous = node;
            }

            node = following;
        }

        return -1;
    }

    [RequiresUnreferencedCode(TrimMessages.Equivalency)]
    private int Scan(object? item, int index)
    {
        while (_firstUnused < _subject.Length && _used[_firstUnused])
        {
            _firstUnused++;
        }

        for (var j = _firstUnused; j < _subject.Length; j++)
        {
            if (!_used[j] && Try(j, item, index))
            {
                return j;
            }

            if (_run.ItemIsOpen())
            {
                return -1;
            }
        }

        return -1;
    }

    // Built only when a probe in place misses on a collection of IndexThreshold items or more,
    // so the fields are kept off the matcher, which every unordered comparison allocates.
    private sealed class Indexes
    {
        public HashIndex? Scalars;
        public HashIndex? Sequences;
        public HashIndex? Equatables;
        public Dictionary<Type, HashIndex?>? ByType;
    }

    private sealed class HashIndex
    {
        public readonly Dictionary<int, int> Buckets = new();
        public int[] Heads = [];
        public int[] Next = [];
        public int WildcardHead = -1;

        [RequiresUnreferencedCode(TrimMessages.Equivalency)]
        public static HashIndex Build(Comparison run, object?[] subject, MemberGetter[]? keys, bool sequences, bool exactNumbers, bool equatables = false)
        {
            var index = new HashIndex { Next = new int[subject.Length], Heads = new int[subject.Length] };
            var buckets = 0;
            for (var j = subject.Length - 1; j >= 0; j--)
            {
                int hash;
                var hashed = sequences ? TrySequenceHash(run, subject[j], out hash)
                    : equatables ? TryHashEquatable(subject[j], out hash)
                    : keys is null ? TryHashScalar(subject[j], exactNumbers, out hash) : TryHash(subject[j], keys, out hash);
                if (!hashed)
                {
                    index.Next[j] = index.WildcardHead;
                    index.WildcardHead = j;
                    continue;
                }

                ref var bucket = ref CollectionsMarshal.GetValueRefOrAddDefault(index.Buckets, hash, out var exists);
                if (!exists)
                {
                    bucket = buckets++;
                    index.Heads[bucket] = -1;
                }

                index.Next[j] = index.Heads[bucket];
                index.Heads[bucket] = j;
            }

            return index;
        }

        private static bool TryHashScalar(object? item, bool exactNumbers, out int hash)
        {
            if (item is not null && MemberCache.IsScalarType(item.GetType()))
            {
                hash = TopLevelHash(item, exactNumbers);
                return true;
            }

            hash = 0;
            return false;
        }
    }
}
