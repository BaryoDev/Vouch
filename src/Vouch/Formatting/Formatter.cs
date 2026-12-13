using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Vouch.Sdk;

namespace Vouch;

internal static class Formatter
{
    private const int HardDepthLimit = FormattingOptions.HardMaxDepth;

    public static int MaxDepth => Math.Min(VouchConfiguration.Formatting.MaxDepth, HardDepthLimit);
    public static int MaxItems => VouchConfiguration.Formatting.MaxItems;
    public const int MaxStringLength = 200;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string FormatList<T>(T[] values) =>
        "[" + string.Join(", ", values.Select(v => Format(v))) + "]";

    public static string Format(object? value)
    {
        var sb = new StringBuilder();
        try
        {
            Write(sb, value, 0, new FormatState());
        }
        catch (Exception ex)
        {
            return $"<threw {ex.GetType().Name}>";
        }

        return LimitLines(sb.ToString());
    }

    internal static void WriteNested(StringBuilder sb, object? value, int depth, FormatState state) =>
        Write(sb, value, depth, state);

    /// <summary>Per top-level Format call: cycle path, values with a running custom formatter, and a call budget.</summary>
    internal sealed class FormatState
    {
        private const int CustomCallBudget = 10_000;

        public HashSet<object> Path { get; } = new(ReferenceEqualityComparer.Instance);
        public HashSet<object> Active { get; } = new(ReferenceEqualityComparer.Instance);
        public int Budget = CustomCallBudget;
    }

    private static string LimitLines(string text)
    {
        var max = VouchConfiguration.Formatting.MaxLines;
        if (max == int.MaxValue)
        {
            return text;
        }

        var breaks = 0;
        foreach (var ch in text)
        {
            if (ch == '\n')
            {
                breaks++;
            }
        }

        // A trailing newline ends the last line, it does not start another one. "\r\n" counts once.
        var total = text.EndsWith('\n') ? breaks : breaks + 1;
        if (total <= max)
        {
            return text;
        }

        var seen = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n' && ++seen == max)
            {
                var cut = i > 0 && text[i - 1] == '\r' ? i - 1 : i;
                return text.Substring(0, cut) + "\n... (" + (total - max) + " more lines)";
            }
        }

        return text;
    }

    private static void AppendCapped(StringBuilder sb, string text)
    {
        if (text.Length > MaxStringLength)
        {
            var cut = CutLength(text);
            sb.Append(text, 0, cut).Append("... (").Append(text.Length - cut).Append(" more chars)");
        }
        else
        {
            sb.Append(text);
        }
    }

    private static bool TryWriteCustom(StringBuilder sb, object? value, int depth, FormatState state)
    {
        var formatters = VouchConfiguration.Formatters.Snapshot;
        if (formatters.Length == 0 || depth > MaxDepth || state.Budget <= 0)
        {
            return false;
        }

        // A formatter that formats its own value again must not recurse forever: the second visit skips custom formatters.
        // This set is separate from the cycle path, so the built-in rules do not mistake it for a real cycle.
        var tracked = value is not null && !value.GetType().IsValueType;
        if (tracked && !state.Active.Add(value!))
        {
            return false;
        }

        try
        {
            foreach (var formatter in formatters)
            {
                try
                {
                    if (!formatter.CanHandle(value))
                    {
                        continue;
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    continue;
                }

                state.Budget--;
                try
                {
                    AppendCapped(sb, formatter.Format(value, new FormattingContext(depth, state)) ?? "null");
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    sb.Append("<threw ").Append(ex.GetType().Name).Append('>');
                }

                return true;
            }

            return false;
        }
        finally
        {
            if (tracked)
            {
                state.Active.Remove(value!);
            }
        }
    }

    private static void Write(StringBuilder sb, object? value, int depth, FormatState state)
    {
        if (TryWriteCustom(sb, value, depth, state))
        {
            return;
        }

        switch (value)
        {
            case null: sb.Append("null"); return;
            case string s: WriteString(sb, s); return;
            case bool b: sb.Append(b ? "true" : "false"); return;
            case char c: sb.Append('\'').Append(c == '\'' ? "\\'" : Escape(c.ToString())).Append('\''); return;
            case decimal m: sb.Append(m.ToString(Invariant)).Append('m'); return;
            case double d: sb.Append(d.ToString("R", Invariant)); return;
            case float f: sb.Append(f.ToString("R", Invariant)).Append('f'); return;
            case long l: sb.Append(l.ToString(Invariant)).Append('L'); return;
            case int or short or byte or sbyte or ushort or uint or ulong:
                sb.Append(((IFormattable)value).ToString(null, Invariant)); return;
            case Half or Int128 or UInt128 or nint or nuint or NFloat:
                sb.Append(((IFormattable)value).ToString(null, Invariant)); return;
            case BigInteger or Complex or Vector2 or Vector3 or Vector4:
                AppendCapped(sb, ((IFormattable)value).ToString(null, Invariant)); return;
            case DateTime or DateTimeOffset or DateOnly or TimeOnly: WriteDate(sb, value); return;
            case TimeSpan ts: sb.Append(ts.ToString("c", Invariant)); return;
            case Guid g: sb.Append(g.ToString("D", Invariant)); return;
            case Enum e: sb.Append(TypeName(e.GetType())).Append('.').Append(e.ToString()); return;
            case Type t: sb.Append(TypeName(t)); return;
        }

        var type = value.GetType();
        var isReference = !type.IsValueType;
        if (isReference && !state.Path.Add(value))
        {
            sb.Append("<cycle ").Append(TypeName(type)).Append('>');
            return;
        }

        try
        {
            if (value is IDictionary dictionary)
            {
                WriteDictionary(sb, dictionary, depth, state);
            }
            else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
            {
                WriteKeyValuePair(sb, value, type, depth, state);
            }
            else if (value is ITuple tuple && PrintedTuple(type) is { } tupleType)
            {
                WriteTuple(sb, tuple, tupleType, depth, state);
            }
            else if (value is DictionaryEntry entry)
            {
                WriteEntry(sb, entry, depth, state);
            }
            else if (value is IEnumerable enumerable)
            {
                WriteSequence(sb, enumerable, depth, state);
            }
            else if (SafeMember(type) is not null)
            {
                if (PrintSafeMembers(type) is { } safe)
                {
                    WriteObject(sb, value, type, depth, state, safe);
                }
                else
                {
                    // The safe member is gone (trimming). The other members can block or run a factory, so none is read.
                    sb.Append(TypeName(type));
                }
            }
            else if (!PrintIsRecord(type) && !IsAnonymous(type) && OverridesToString(type))
            {
                WriteToString(sb, value);
            }
            else
            {
                WriteObject(sb, value, type, depth, state);
            }
        }
        finally
        {
            if (isReference)
            {
                state.Path.Remove(value);
            }
        }
    }

    private static void WriteString(StringBuilder sb, string s)
    {
        sb.Append('"');
        if (s.Length > MaxStringLength)
        {
            var cut = CutLength(s);
            sb.Append(Escape(s.Substring(0, cut)));
            sb.Append("... (").Append(s.Length - cut).Append(" more chars)");
        }
        else
        {
            sb.Append(Escape(s));
        }

        sb.Append('"');
    }

    private static int CutLength(string s) =>
        char.IsHighSurrogate(s[MaxStringLength - 1]) ? MaxStringLength - 1 : MaxStringLength;

    private static string Escape(string s)
    {
        StringBuilder? sb = null;
        for (var i = 0; i < s.Length; i++)
        {
            var replacement = s[i] switch
            {
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '"' => "\\\"",
                '\\' => "\\\\",
                _ => null,
            };

            if (replacement is null)
            {
                sb?.Append(s[i]);
                continue;
            }

            sb ??= new StringBuilder(s.Length + 8).Append(s, 0, i);
            sb.Append(replacement);
        }

        return sb?.ToString() ?? s;
    }

    private static void WriteSequence(StringBuilder sb, IEnumerable sequence, int depth, FormatState state)
    {
        if (depth >= MaxDepth)
        {
            sb.Append("[...]");
            return;
        }

        sb.Append('[');
        try
        {
            var enumerator = sequence.GetEnumerator();
            try
            {
                var count = 0;
                while (count < MaxItems && enumerator.MoveNext())
                {
                    if (count > 0)
                    {
                        sb.Append(", ");
                    }

                    Write(sb, enumerator.Current, depth + 1, state);
                    count++;
                }

                WriteRemainder(sb, enumerator, sequence, count);
            }
            finally
            {
                (enumerator as IDisposable)?.Dispose();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            sb.Append("<threw ").Append(ex.GetType().Name).Append('>');
        }

        sb.Append(']');
    }

    private static void WriteDictionary(StringBuilder sb, IDictionary dictionary, int depth, FormatState state)
    {
        if (depth >= MaxDepth)
        {
            sb.Append("{...}");
            return;
        }

        sb.Append('{');
        try
        {
            var enumerator = dictionary.GetEnumerator();
            try
            {
                var count = 0;
                while (count < MaxItems && enumerator.MoveNext())
                {
                    if (count > 0)
                    {
                        sb.Append(", ");
                    }

                    sb.Append('[');
                    Write(sb, enumerator.Key, depth + 1, state);
                    sb.Append("] = ");
                    Write(sb, enumerator.Value, depth + 1, state);
                    count++;
                }

                WriteRemainder(sb, enumerator, dictionary, count);
            }
            finally
            {
                (enumerator as IDisposable)?.Dispose();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            sb.Append("<threw ").Append(ex.GetType().Name).Append('>');
        }

        sb.Append('}');
    }

    // A pair, a tuple or an entry sitting exactly at MaxDepth still prints, so a message can show what differs there.
    // Whatever it holds that can hold more prints its own marker one level down, which is where nesting stops.
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Only runs while writing a failure message. The DynamicDependency attributes keep Key and Value; if one is missing anyway the formatter prints '<trimmed>' in its place. It never changes whether an assertion passes.")]
    [DynamicDependency("Key", typeof(KeyValuePair<,>))]
    [DynamicDependency("Value", typeof(KeyValuePair<,>))]
    private static void WriteKeyValuePair(StringBuilder sb, object pair, Type type, int depth, FormatState state)
    {
        if (depth > MaxDepth)
        {
            sb.Append("{...}");
            return;
        }

        sb.Append('[');
        WritePairPart(sb, pair, type.GetProperty("Key"), depth, state);
        sb.Append("] = ");
        WritePairPart(sb, pair, type.GetProperty("Value"), depth, state);
    }

    private static void WritePairPart(StringBuilder sb, object pair, PropertyInfo? part, int depth, FormatState state)
    {
        if (part is null)
        {
            sb.Append("<trimmed>");
            return;
        }

        Write(sb, part.GetValue(pair), depth + 1, state);
    }

    // System.Tuple or System.ValueTuple, or the one a class derives from. Null for any other ITuple.
    private static Type? BaseTuple(Type type)
    {
        var candidate = type;
        while (candidate is not null && candidate.Assembly != typeof(ITuple).Assembly)
        {
            candidate = candidate.BaseType;
        }

        return candidate is not null && typeof(ITuple).IsAssignableFrom(candidate) ? candidate : null;
    }

    // The tuple type a value is printed as. A subclass that overrides ToString keeps its own text, and gives null here.
    // One that only hides ToString, or has a generic or static one, still answers with Tuple's nested ToString, so it
    // prints as a tuple.
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Looks for an override of ToString() on the classes between the value's type and the tuple. If trimming removed it, or the lookup finds nothing, the value prints as a tuple.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "Same lookup, on a base type.")]
    private static Type? PrintedTuple(Type type)
    {
        var tuple = BaseTuple(type);
        for (var declaring = type; tuple is not null && declaring is not null && declaring != tuple; declaring = declaring.BaseType)
        {
            foreach (var method in declaring.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (method.Name == nameof(ToString) && method.GetBaseDefinition().DeclaringType == typeof(object))
                {
                    return null;
                }
            }
        }

        return tuple;
    }

    // System.Tuple and System.ValueTuple. Their own ToString makes one nested call per level, so it is not used.
    private static void WriteTuple(StringBuilder sb, ITuple tuple, Type type, int depth, FormatState state)
    {
        if (depth > MaxDepth)
        {
            sb.Append("(...)");
            return;
        }

        sb.Append('(');
        WriteTupleItems(sb, tuple, type, depth, state);
        sb.Append(')');
    }

    // A System.Tuple with eight type arguments keeps items 8 and up in Rest, itself a tuple, and a Rest typed as object
    // can chain without end. Its Length and its indexer follow that chain by recursion, and a subclass can answer them
    // with anything, so the item count comes from the type and each Rest counts as one level.
    // A ValueTuple nests only as deep as its type and cannot be derived from, so it is read whole.
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Only runs while writing a failure message. The DynamicDependency keeps Rest; if it is missing anyway the formatter prints '...' for items 8 and up. It never changes whether an assertion passes.")]
    [DynamicDependency("Rest", typeof(Tuple<,,,,,,,>))]
    private static void WriteTupleItems(StringBuilder sb, ITuple tuple, Type type, int depth, FormatState state)
    {
        var arity = type.GetGenericArguments().Length;
        var chained = !type.IsValueType && arity == 8;
        var count = type.IsValueType ? tuple.Length : chained ? 7 : arity;
        for (var i = 0; i < count; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            try
            {
                WriteUnquoted(sb, tuple[i], depth, state);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                sb.Append("<threw ").Append(ex.GetType().Name).Append('>');
            }
        }

        if (!chained)
        {
            return;
        }

        sb.Append(", ");
        if (depth + 1 <= MaxDepth
            && type.GetProperty("Rest")?.GetValue(tuple) is ITuple rest
            && BaseTuple(rest.GetType()) is { } restType)
        {
            WriteTupleItems(sb, rest, restType, depth + 1, state);
        }
        else
        {
            sb.Append("...");
        }
    }

    // DictionaryEntry keeps the "[key, value]" text its own ToString gave it, with the depth limit.
    private static void WriteEntry(StringBuilder sb, DictionaryEntry entry, int depth, FormatState state)
    {
        if (depth > MaxDepth)
        {
            sb.Append("[...]");
            return;
        }

        sb.Append('[');
        WriteUnquoted(sb, entry.Key, depth, state);
        sb.Append(", ");
        WriteUnquoted(sb, entry.Value, depth, state);
        sb.Append(']');
    }

    // One item of a tuple or a DictionaryEntry. It keeps the plain text the value's own ToString gave it ("(1, a)",
    // nothing for null, "True"), because people and tests match on messages. A number gets that text with the
    // invariant culture. A date prints as it does on its own. Anything that can hold other values goes through Write one level down, so MaxDepth reaches it.
    // That includes a formattable class that derives from System.Tuple and keeps Tuple's ToString.
    private static void WriteUnquoted(StringBuilder sb, object? item, int depth, FormatState state)
    {
        // The invariant default text drops the fraction of a second, and a TimeOnly's seconds, so two items that
        // differ only there printed the same.
        if (item is DateTime or DateTimeOffset or DateOnly or TimeOnly)
        {
            WriteDate(sb, item);
        }
        else if (IsNumberOrDate(item))
        {
            AppendCapped(sb, ((IFormattable)item).ToString(null, Invariant));
        }
        else if (item is string or bool or char or Type
            || (item is IFormattable && !(item is ITuple && PrintedTuple(item.GetType()) is not null)))
        {
            WriteToString(sb, item);
        }
        else if (item is not null)
        {
            Write(sb, item, depth + 1, state);
        }
    }

    private static void WriteDate(StringBuilder sb, object value)
    {
        switch (value)
        {
            case DateTime dt: sb.Append(dt.ToString("o", Invariant)); break;
            case DateTimeOffset dto: sb.Append(dto.ToString("o", Invariant)); break;
            case DateOnly dateOnly: sb.Append(dateOnly.ToString("yyyy-MM-dd", Invariant)); break;
            case TimeOnly timeOnly: sb.Append(timeOnly.ToString("o", Invariant)); break;
        }
    }

    // The types whose own ToString follows the machine culture and that Write prints with the invariant one.
    private static bool IsNumberOrDate([NotNullWhen(true)] object? item) =>
        item is decimal or double or float or long or int or short or byte or sbyte or ushort or uint or ulong
            or Half or Int128 or UInt128 or nint or nuint or NFloat or BigInteger or Complex or Vector2 or Vector3 or Vector4
            or DateTime or DateTimeOffset or DateOnly or TimeOnly;

    private static void WriteRemainder(StringBuilder sb, IEnumerator enumerator, object source, int shown)
    {
        if (shown < MaxItems)
        {
            return;
        }

        if (KnownCount(source) is { } total)
        {
            if (total > shown)
            {
                sb.Append(", ... (").Append(total - shown).Append(" more)");
            }

            return;
        }

        if (enumerator.MoveNext())
        {
            sb.Append(", ... (more)");
        }
    }

    // Only collections that already know their size are counted. Anything else is not walked to find out.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "Only runs while writing a failure message. A missing interface or Count property gives null, and the formatter then prints no count.")]
    private static int? KnownCount(object source)
    {
        if (source is ICollection collection)
        {
            return collection.Count;
        }

        foreach (var contract in source.GetType().GetInterfaces())
        {
            if (contract.IsGenericType
                && contract.GetGenericTypeDefinition() is var definition
                && (definition == typeof(IReadOnlyCollection<>) || definition == typeof(ICollection<>))
                && contract.GetProperty("Count")?.GetValue(source) is int count)
            {
                return count;
            }
        }

        return null;
    }

    private static void WriteToString(StringBuilder sb, object value)
    {
        try
        {
            var text = value.ToString() ?? "null";
            if (text.Length > MaxStringLength)
            {
                var cut = CutLength(text);
                sb.Append(text, 0, cut).Append("... (").Append(text.Length - cut).Append(" more chars)");
            }
            else
            {
                sb.Append(text);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            sb.Append("<threw ").Append(ex.GetType().Name).Append('>');
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Only runs while writing a failure message. Members removed by trimming are left out of the printed object; it never changes whether an assertion passes.")]
    private static void WriteObject(StringBuilder sb, object value, Type type, int depth, FormatState state, MemberGetter[]? only = null)
    {
        var anonymous = IsAnonymous(type);
        if (!anonymous)
        {
            sb.Append(TypeName(type)).Append(' ');
        }

        if (depth >= MaxDepth)
        {
            sb.Append("{ ... }");
            return;
        }

        var members = only ?? MemberCache.For(type);
        if (members.Length == 0)
        {
            sb.Append("{ }");
            return;
        }

        sb.Append("{ ");
        for (var i = 0; i < members.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(members[i].Name).Append(" = ");
            object? memberValue;
            try
            {
                memberValue = members[i].Get(value);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                var inner = ex is TargetInvocationException { InnerException: { } cause } ? cause : ex;
                sb.Append("<threw ").Append(inner.GetType().Name).Append('>');
                continue;
            }

            if (only is not null && memberValue is Enum enumValue)
            {
                sb.Append(enumValue.ToString());
                continue;
            }

            Write(sb, memberValue, depth + 1, state);
        }

        sb.Append(" }");
    }

    // The one member that is safe to read on a type whose other members block (Task<T>.Result) or run code (Lazy<T>.Value),
    // and the type that declares it. Only the type of a value can match: a Task, ValueTask, ValueTask<T>, or a Lazy<T>,
    // and subclasses of Task and Lazy<T>. Arrays, pointers, by-ref types, open generic types and generic parameters never do.
    private static (Type Declaring, string Name)? SafeMember(Type type)
    {
        if (type.HasElementType || type.ContainsGenericParameters)
        {
            return null;
        }

        if (typeof(Task).IsAssignableFrom(type))
        {
            return (typeof(Task), nameof(Task.Status));
        }

        if (type == typeof(ValueTask) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>)))
        {
            return (type, nameof(ValueTask.IsCompleted));
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Lazy<>))
            {
                return (current, "IsValueCreated");
            }
        }

        return null;
    }

    /// <summary>
    /// For tests only: makes the lookup in <see cref="SafeMembers"/> find nothing on the current thread,
    /// which is what trimming does when it removes the safe member.
    /// </summary>
    [ThreadStatic]
    internal static bool SafeMemberLookupFails;

    // The member is looked up on the type that declares it, so a subclass that hides it with another member does not matter.
    [RequiresUnreferencedCode(TrimMessages.Members)]
    [DynamicDependency(nameof(Task.Status), typeof(Task))]
    [DynamicDependency(nameof(ValueTask.IsCompleted), typeof(ValueTask))]
    [DynamicDependency(nameof(ValueTask.IsCompleted), typeof(ValueTask<>))]
    [DynamicDependency("IsValueCreated", typeof(Lazy<>))]
    private static MemberGetter[]? SafeMembers(Type type)
    {
        if (SafeMember(type) is not { } member || SafeMemberLookupFails)
        {
            return null;
        }

        var property = member.Declaring.GetProperty(member.Name, BindingFlags.Public | BindingFlags.Instance);
        return property is null ? null : [new MemberGetter(property)];
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Used only while writing a failure message, to pick how a value prints. SafeMembers keeps the members it looks up; if one is missing anyway the value prints as its type name. It is not used to decide whether an assertion passes.")]
    private static MemberGetter[]? PrintSafeMembers(Type type) => SafeMembers(type);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Used only while writing a failure message, to pick how a value prints. A member removed by trimming makes the value print as a plain object. It is not used to decide whether an assertion passes.")]
    private static bool PrintIsRecord(Type type) => IsRecord(type);

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Looks up ToString(), which every type has, and only reads its declaring type.")]
    private static bool OverridesToString(Type type)
    {
        // Zero generic parameters: a generic ToString<T>() next to the override would make the lookup ambiguous.
        var declaring = type.GetMethod(nameof(ToString), 0, Type.EmptyTypes)?.DeclaringType;
        return declaring is not null && declaring != typeof(object) && declaring != typeof(ValueType);
    }

    // By type alone, so equivalency classifies these the same way whether or not trimming left the safe member.
    internal static bool IsSafeOnly(Type type) => SafeMember(type) is not null;

    internal static bool IsAnonymous(Type type) =>
        type.IsDefined(typeof(CompilerGeneratedAttribute), false) && type.Name.Contains("AnonymousType", StringComparison.Ordinal);

    [RequiresUnreferencedCode(TrimMessages.Members)]
    internal static bool IsRecord(Type type)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return type.GetProperty("EqualityContract", all) is not null
            || type.GetMethod("<Clone>$", all) is not null
            || (type.IsValueType && type.GetMethod("PrintMembers", 0, all, null, [typeof(StringBuilder)], null) is not null);
    }

    internal static string TypeName(Type type)
    {
        if (type.IsArray)
        {
            return TypeName(type.GetElementType()!) + "[]";
        }

        var name = type.Name;
        if (!type.IsGenericType)
        {
            return name;
        }

        var tick = name.IndexOf('`');
        if (tick >= 0)
        {
            name = name.Substring(0, tick);
        }

        return name + "<" + string.Join(", ", type.GetGenericArguments().Select(TypeName)) + ">";
    }
}
