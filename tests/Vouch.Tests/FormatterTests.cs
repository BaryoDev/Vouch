using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Vouch.Tests;

public record Row(string Code, int Qty);
public record struct Tick(int N);
public class Node { public Node? Next { get; set; } }
public class Pair { public Node? A { get; set; } public Node? B { get; set; } }
public class Bad { public int Value => throw new InvalidOperationException(); }
public class BadToString { public override string ToString() => throw new InvalidOperationException(); }
public sealed class ReadOnlyOnly(int count) : IReadOnlyCollection<int>
{
    public int Count => count;
    public IEnumerator<int> GetEnumerator() => Enumerable.Range(0, count).GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

public class Named { public override string ToString() => "named!"; }
public class Chain { public Chain? Inner { get; set; } }
public enum Status { Active, Closed, Draft }

public class FormatterTests
{
    private static Chain MakeChain(int n)
    {
        var head = new Chain();
        var cur = head;
        for (var i = 0; i < n; i++) { cur.Inner = new Chain(); cur = cur.Inner; }
        return head;
    }

    [Theory]
    [InlineData(null, "null")]
    [InlineData("Juan", "\"Juan\"")]
    [InlineData("a\"b\n", "\"a\\\"b\\n\"")]
    [InlineData(true, "true")]
    [InlineData('x', "'x'")]
    [InlineData(42L, "42L")]
    [InlineData(1.5, "1.5")]
    [InlineData(2.5f, "2.5f")]
    public void Formats_simple_values(object? value, string expected) => Assert.Equal(expected, Formatter.Format(value));

    [Fact] public void Key_value_pair_uses_dictionary_style() => Assert.Equal("[\"a\"] = 1", Formatter.Format(new KeyValuePair<string, int>("a", 1)));
    [Fact] public void Key_value_pair_with_null_value() => Assert.Equal("[\"a\"] = null", Formatter.Format(new KeyValuePair<string, string?>("a", null)));

    [Fact] public void Escapes_backslash_and_tab() => Assert.Equal("\"a\\\\b\\t\\r\"", Formatter.Format("a\\b\t\r"));
    [Fact] public void Double_nan() => Assert.Equal("NaN", Formatter.Format(double.NaN));
    [Fact] public void Decimal_has_m_suffix() => Assert.Equal("100m", Formatter.Format(100m));
    [Fact] public void Decimal_keeps_scale() => Assert.Equal("12.50m", Formatter.Format(12.50m));

    private static string FormatUnder(CultureInfo culture, object value)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return Formatter.Format(value);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // Number text that cannot be mistaken for the invariant culture's, whatever culture data the machine has.
    private static CultureInfo OddNumbers()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NaNSymbol = "nan!";
        culture.NumberFormat.PositiveInfinitySymbol = "inf!";
        return culture;
    }

    [Fact] public void Half_is_written_with_the_invariant_culture() => Assert.Equal("1.5", FormatUnder(new CultureInfo("de-DE"), (Half)1.5));

    [Fact]
    public void Half_sign_and_symbols_do_not_follow_the_culture()
    {
        Assert.Equal("-1.5", FormatUnder(OddNumbers(), (Half)(-1.5)));
        Assert.Equal("NaN", FormatUnder(OddNumbers(), Half.NaN));
        Assert.Equal("Infinity", FormatUnder(OddNumbers(), Half.PositiveInfinity));
    }

    [Fact]
    public void Wide_and_native_integers_are_written_with_the_invariant_culture()
    {
        Assert.Equal("-5", FormatUnder(OddNumbers(), (Int128)(-5)));
        Assert.Equal("-5", FormatUnder(OddNumbers(), (nint)(-5)));
        Assert.Equal("-1.5", FormatUnder(OddNumbers(), new NFloat(-1.5)));
    }

    // Unsigned, so no culture ever changed their text. Pinned, not fixed.
    [Fact]
    public void Unsigned_wide_integers_print_their_digits()
    {
        Assert.Equal("340282366920938463463374607431768211455", FormatUnder(OddNumbers(), UInt128.MaxValue));
        Assert.Equal("5", FormatUnder(OddNumbers(), (nuint)5));
    }

    [Fact]
    public void Vectors_are_written_with_the_invariant_culture()
    {
        Assert.Equal("<1.5, -2.5>", FormatUnder(new CultureInfo("de-DE"), new Vector2(1.5f, -2.5f)));
        Assert.Equal("<1.5, -2.5>", FormatUnder(OddNumbers(), new Vector2(1.5f, -2.5f)));
        Assert.Equal("<1.5, -2.5, 3>", FormatUnder(OddNumbers(), new Vector3(1.5f, -2.5f, 3f)));
        Assert.Equal("<1, 2, 3, -4.5>", FormatUnder(OddNumbers(), new Vector4(1f, 2f, 3f, -4.5f)));
    }

    [Fact]
    public void BigInteger_and_Complex_are_written_with_the_invariant_culture()
    {
        Assert.Equal("-5", FormatUnder(OddNumbers(), new BigInteger(-5)));
        Assert.Equal("<1.5; -2.5>", FormatUnder(OddNumbers(), new Complex(1.5, -2.5)));
    }

    // A pin: the 200 character cut a BigInteger had before it got its own case.
    [Fact] public void Huge_BigInteger_is_still_cut() => Assert.EndsWith("0... (101 more chars)", Formatter.Format(BigInteger.Pow(10, 300)));

    [Fact]
    public void Huge_BigInteger_inside_a_tuple_is_cut_on_its_own() =>
        Assert.EndsWith("0... (101 more chars), 1)", Formatter.Format((BigInteger.Pow(10, 300), 1)));

    [Fact]
    public void Numbers_inside_a_tuple_or_entry_do_not_follow_the_culture()
    {
        Assert.Equal("(1.5, -2)", FormatUnder(new CultureInfo("de-DE"), (1.5, -2)));
        Assert.Equal("(-1.5, -2.5, -3.5, -5, -6, -7)", FormatUnder(OddNumbers(), (-1.5, -2.5m, -3.5f, -5L, (short)-6, (sbyte)-7)));
        Assert.Equal("(-1.5, -5, -5, -1.5)", FormatUnder(OddNumbers(), Tuple.Create((Half)(-1.5), (Int128)(-5), (nint)(-5), new NFloat(-1.5))));
        Assert.Equal("(-5, <1.5; -2.5>, <1.5, -2.5>)", FormatUnder(OddNumbers(), (new BigInteger(-5), new Complex(1.5, -2.5), new Vector2(1.5f, -2.5f))));
        Assert.Equal("(<1.5, -2.5, 3>, <1, 2, 3, -4.5>)", FormatUnder(OddNumbers(), (new Vector3(1.5f, -2.5f, 3f), new Vector4(1f, 2f, 3f, -4.5f))));
        Assert.Equal("(NaN, Infinity)", FormatUnder(OddNumbers(), (double.NaN, double.PositiveInfinity)));
        Assert.Equal("[k, -1.5]", FormatUnder(OddNumbers(), new System.Collections.DictionaryEntry("k", (Half)(-1.5))));
        Assert.Equal("[-1.5, -5]", FormatUnder(OddNumbers(), new System.Collections.DictionaryEntry(-1.5, -5)));
    }

    // A date item prints the way the same date prints on its own, in every culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    [InlineData("fa-IR")]
    public void Dates_inside_a_tuple_or_entry_do_not_follow_the_culture(string culture)
    {
        var moment = new DateTime(2026, 10, 19, 20, 30, 15, DateTimeKind.Utc);
        Assert.Equal("(2026-10-19T20:30:15.0000000Z)", FormatUnder(new CultureInfo(culture), ValueTuple.Create(moment)));
        Assert.Equal("(2026-10-19T20:30:15.0000000+08:00)", FormatUnder(new CultureInfo(culture), Tuple.Create(new DateTimeOffset(2026, 10, 19, 20, 30, 15, TimeSpan.FromHours(8)))));
        Assert.Equal("(2026-10-19, 20:30:15.0000000)", FormatUnder(new CultureInfo(culture), (new DateOnly(2026, 10, 19), new TimeOnly(20, 30, 15))));
        Assert.Equal("[2026-10-19T20:30:15.0000000Z, 2026-10-19]", FormatUnder(new CultureInfo(culture), new System.Collections.DictionaryEntry(moment, new DateOnly(2026, 10, 19))));
    }

    // The invariant default text drops the fraction of a second, and a TimeOnly's seconds too, so the two halves
    // of a failure message read the same.
    [Fact]
    public void Date_items_that_differ_only_in_part_of_a_second_print_differently()
    {
        var early = new DateTime(2026, 1, 1, 10, 0, 1);
        var late = early.AddMilliseconds(5);
        Assert.NotEqual(Formatter.Format((1, early)), Formatter.Format((1, late)));
        Assert.NotEqual(Formatter.Format(Tuple.Create(new DateTimeOffset(early, TimeSpan.Zero))), Formatter.Format(Tuple.Create(new DateTimeOffset(late, TimeSpan.Zero))));
        Assert.NotEqual(Formatter.Format((1, new TimeOnly(10, 0, 1))), Formatter.Format((1, new TimeOnly(10, 0, 2))));
        var subject = (1, early);
        Assert.Equal(
            "Expected subject to be (1, 2026-01-01T10:00:01.0050000), but found (1, 2026-01-01T10:00:01.0000000).",
            Assert.Throws<VouchException>(() => subject.Should().Be((1, late))).Message);
    }

    // Pins: only number and date items changed. Text stays unquoted, null prints nothing, bool keeps its capital,
    // and a type with its own IFormattable is still asked for ToString().
    [Fact]
    public void Other_tuple_items_print_as_before_under_any_culture()
    {
        Assert.Equal("(True, a, , x, Monday)", FormatUnder(new CultureInfo("de-DE"), (true, "a", (string?)null, 'x', DayOfWeek.Monday)));
        Assert.Equal("(1.02:03:04, 00000000-0000-0000-0000-000000000001)", FormatUnder(new CultureInfo("de-DE"), (new TimeSpan(1, 2, 3, 4), Guid.Parse("00000000-0000-0000-0000-000000000001"))));
        Assert.Equal("(plain text)", FormatUnder(new CultureInfo("de-DE"), ValueTuple.Create(new OwnFormat())));
    }

    private sealed class OwnFormat : IFormattable
    {
        public override string ToString() => "plain text";
        public string ToString(string? format, IFormatProvider? formatProvider) => "formatted text";
    }

    [Fact] public void Date_is_iso() => Assert.Equal("2026-10-19T08:30:00.0000000Z", Formatter.Format(new DateTime(2026, 10, 19, 8, 30, 0, DateTimeKind.Utc)));
    [Fact] public void DateTimeOffset_is_iso() => Assert.Equal("2026-10-19T08:30:00.0000000+08:00", Formatter.Format(new DateTimeOffset(2026, 10, 19, 8, 30, 0, TimeSpan.FromHours(8))));
    [Fact] public void DateOnly_is_iso() => Assert.Equal("2026-10-19", Formatter.Format(new DateOnly(2026, 10, 19)));
    [Fact] public void TimeSpan_is_constant_format() => Assert.Equal("01:02:03", Formatter.Format(new TimeSpan(1, 2, 3)));
    [Fact] public void Guid_is_D() => Assert.Equal("00000000-0000-0000-0000-000000000001", Formatter.Format(Guid.Parse("00000000-0000-0000-0000-000000000001")));
    [Fact] public void Enum_has_type_name() => Assert.Equal("Status.Active", Formatter.Format(Status.Active));
    [Fact] public void Type_is_csharp_name() => Assert.Equal("Dictionary<String, List<Int32>>", Formatter.Format(typeof(Dictionary<string, List<int>>)));
    [Fact] public void List_shows_items() => Assert.Equal("[1, 2, 3]", Formatter.Format(new List<int> { 1, 2, 3 }));
    [Fact] public void Empty_list() => Assert.Equal("[]", Formatter.Format(new List<int>()));
    [Fact] public void Dictionary_shows_pairs() => Assert.Equal("{[\"a\"] = 1, [\"b\"] = 2}", Formatter.Format(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }));
    [Fact] public void ToString_override_is_used() => Assert.Equal("named!", Formatter.Format(new Named()));
    [Fact] public void Record_shows_members() => Assert.Equal("Row { Code = \"BBB\", Qty = 2 }", Formatter.Format(new Row("BBB", 2)));
    [Fact] public void Record_struct_shows_members() => Assert.Equal("Tick { N = 3 }", Formatter.Format(new Tick(3)));
    [Fact] public void Anonymous_shows_members() => Assert.Equal("{ Id = 1 }", Formatter.Format(new { Id = 1 }));
    [Fact] public void List_is_cut_after_ten() => Assert.Equal("[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, ... (5 more)]", Formatter.Format(Enumerable.Range(0, 15).ToList()));
    [Fact] public void Exactly_ten_is_not_cut() => Assert.Equal("[0, 1, 2, 3, 4, 5, 6, 7, 8, 9]", Formatter.Format(Enumerable.Range(0, 10).ToList()));
    [Fact] public void Cycle_is_named_not_followed() { var n = new Node(); n.Next = n; Assert.Equal("Node { Next = <cycle Node> }", Formatter.Format(n)); }
    [Fact] public void Throwing_getter_is_shown() => Assert.Equal("Bad { Value = <threw InvalidOperationException> }", Formatter.Format(new Bad()));
    [Fact] public void Throwing_ToString_is_shown() => Assert.Equal("<threw InvalidOperationException>", Formatter.Format(new BadToString()));
    [Fact] public void Deep_graph_stops_at_max_depth() => Assert.Contains("{ ... }", Formatter.Format(MakeChain(20)));
    [Fact] public void Long_string_is_cut() => Assert.EndsWith("... (300 more chars)\"", Formatter.Format(new string('a', 500)));

    private static int _moves;

    private static IEnumerable<int> Counting(int n)
    {
        for (var i = 0; i < n; i++) { _moves++; yield return i; }
    }

    [Fact]
    public void Huge_sequence_is_cut_while_enumerating()
    {
        _moves = 0;
        var text = Formatter.Format(Counting(1_000_000));
        Assert.True(_moves < 1_000, $"enumerated {_moves}");
        Assert.EndsWith(", ... (more)]", text);
    }

    [Fact]
    public void Sequence_of_exactly_ten_has_no_tail()
    {
        _moves = 0;
        Assert.Equal("[0, 1, 2, 3, 4, 5, 6, 7, 8, 9]", Formatter.Format(Counting(10)));
    }

    [Fact] public void Read_only_collection_reports_exact_count() => Assert.EndsWith("... (90 more)]", Formatter.Format(new ReadOnlyOnly(100)));
    [Fact] public void Generic_collection_reports_exact_count() => Assert.EndsWith("... (90 more)]", Formatter.Format(new HashSet<int>(Enumerable.Range(0, 100))));
    [Fact] public void Array_reports_exact_count() => Assert.EndsWith("... (90 more)]", Formatter.Format(Enumerable.Range(0, 100).ToArray()));
    [Fact] public void Huge_ToString_is_cut() => Assert.Equal(200 + "... (9999800 more chars)".Length, Formatter.Format(new StringBuilder().Append('x', 10_000_000)).Length);
    [Fact] public void Short_ToString_is_not_cut() => Assert.Equal("named!", Formatter.Format(new Named()));

    [Fact]
    public void Failure_message_for_huge_ToString_is_capped()
    {
        var a = new StringBuilder().Append('a', 10_000_000);
        var b = new StringBuilder().Append('b', 10_000_000);
        var ex = Assert.Throws<VouchException>(() => a.Should().Be(b));
        Assert.True(ex.Message.Length < 100 * 1024, $"message was {ex.Message.Length} chars");
    }

    [Fact] public void Big_list_reports_exact_count() => Assert.EndsWith("... (100000 more)]", Formatter.Format(Enumerable.Range(0, 100_010).ToList()));
    [Fact] public void Big_dictionary_reports_exact_count() => Assert.EndsWith("... (140 more)}", Formatter.Format(Enumerable.Range(0, 150).ToDictionary(i => i, i => i)));

    [Fact]
    public async Task Unfinished_task_does_not_block()
    {
        var format = Task.Run(() => Formatter.Format(new TaskCompletionSource<int>().Task));
        var finished = await Task.WhenAny(format, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(format, finished);
        Assert.Equal("Task<Int32> { Status = WaitingForActivation }", await format);
    }

    [Fact]
    public void Cut_does_not_split_a_surrogate_pair()
    {
        var text = new string('a', 199) + "\U0001F600" + "more text";
        var output = Formatter.Format(text);
        var quoted = output.Substring(1, output.IndexOf("...", StringComparison.Ordinal) - 1);
        Assert.False(char.IsHighSurrogate(quoted[^1]));
        Assert.Equal(199, quoted.Length);
    }

    [Fact]
    public void ToString_cut_does_not_split_a_surrogate_pair()
    {
        var output = Formatter.Format(new Texty(new string('a', 199) + "\U0001F600" + "more text"));
        var kept = output.Substring(0, output.IndexOf("...", StringComparison.Ordinal));
        Assert.False(char.IsHighSurrogate(kept[^1]));
    }

    private sealed class Texty(string text)
    {
        public override string ToString() => text;
    }

    [Fact] public void Lazy_is_not_evaluated() => Assert.Equal("Lazy<Int32> { IsValueCreated = false }", Formatter.Format(new Lazy<int>(() => throw new InvalidOperationException())));

    // Runs act as trimming leaves things when it removed the safe member: the formatter's lookup finds nothing on this thread.
    internal static T WithoutSafeMembers<T>(Func<T> act)
    {
        Formatter.SafeMemberLookupFails = true;
        try
        {
            return act();
        }
        finally
        {
            Formatter.SafeMemberLookupFails = false;
        }
    }

    [Fact]
    public void Lazy_whose_safe_member_was_not_found_prints_the_type_name_and_is_not_evaluated()
    {
        var runs = 0;
        var lazy = new Lazy<int>(() => ++runs);

        Assert.Equal("Lazy<Int32>", WithoutSafeMembers(() => Formatter.Format(lazy)));
        Assert.Equal(0, runs);
    }

    [Fact]
    public void ValueTask_whose_safe_member_was_not_found_prints_the_type_name() =>
        Assert.Equal("ValueTask<Int32>", WithoutSafeMembers(() => Formatter.Format(new ValueTask<int>(7))));

    [Fact]
    public async Task Unfinished_task_whose_safe_member_was_not_found_prints_the_type_name_and_does_not_block()
    {
        var format = Task.Run(() => WithoutSafeMembers(() => Formatter.Format(new TaskCompletionSource<int>().Task)));
        var finished = await Task.WhenAny(format, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(format, finished);
        Assert.Equal("Task<Int32>", await format);
    }

    private sealed class HidingLazy() : Lazy<int>(() => 1)
    {
        public new string IsValueCreated => "hidden";
    }

    [Fact] public void Lazy_subclass_that_hides_IsValueCreated_prints_the_real_one() => Assert.Equal("HidingLazy { IsValueCreated = false }", Formatter.Format(new HidingLazy()));

    [Fact] public void Task_subclass_that_hides_Status_prints_the_real_one() => Assert.Equal("HidingTask { Status = Created }", Formatter.Format(new EquivalencyTests.HidingTask()));

    [Fact]
    public void Lazy_subclass_is_not_evaluated()
    {
        var runs = 0;
        Assert.Equal("Lazy<Int32, String> { IsValueCreated = false }", Formatter.Format(new Lazy<int, string>(() => ++runs, "meta")));
        Assert.Equal(0, runs);
    }

    [Fact] public void Type_that_looks_like_ValueTask_by_name_prints_as_an_ordinary_object() => Assert.Equal("ValueTaskLookalike { Id = 1, IsCompleted = true }", Formatter.Format(new ValueTaskLookalike { Id = 1 }));

    [Fact] public void Pending_value_task_prints_only_IsCompleted() => Assert.Equal("ValueTask<Int32> { IsCompleted = false }", Formatter.Format(new ValueTask<int>(new TaskCompletionSource<int>().Task)));

    [Fact]
    public void Shared_child_is_not_a_cycle()
    {
        var shared = new Node();
        var text = Formatter.Format(new Pair { A = shared, B = shared });
        Assert.DoesNotContain("<cycle", text);
        Assert.Equal("Pair { A = Node { Next = null }, B = Node { Next = null } }", text);
    }

    [Fact]
    public void Throwing_enumeration_does_not_escape()
    {
        static IEnumerable<int> Boom() { yield return 1; throw new InvalidOperationException(); }
        Assert.Equal("[1<threw InvalidOperationException>]", Formatter.Format(Boom()));
    }

    public class ToStringAndGenericToString
    {
        public int V;
        public override string ToString() => "own text";
        public string ToString<T>() => "generic";
    }

    public class OnlyGenericToString
    {
        public int V;
        public string ToString<T>() => "generic";
    }

    public class EqualsAndGenericEquals
    {
        public int V;
        public override bool Equals(object? obj) => obj is EqualsAndGenericEquals other && other.V == V;
        public bool Equals<T>(object? obj) => false;
        public override int GetHashCode() => V;
    }

    public record struct RecordStructWithGenericPrintMembers(int A)
    {
        public bool PrintMembers<T>(StringBuilder builder) => false;
    }

    // Each lookup asked for a method by name and parameter types alone, and a generic method of the same name
    // and parameters made it throw AmbiguousMatchException. The value printed as <threw AmbiguousMatchException>.
    [Fact]
    public void Generic_method_with_the_name_of_a_looked_up_method_does_not_break_the_message()
    {
        Assert.Equal("own text", Formatter.Format(new ToStringAndGenericToString { V = 1 }));
        Assert.Equal("OnlyGenericToString { V = 1 }", Formatter.Format(new OnlyGenericToString { V = 1 }));
        Assert.Equal("EqualsAndGenericEquals { V = 1 }", Formatter.Format(new EqualsAndGenericEquals { V = 1 }));
        Assert.Equal("RecordStructWithGenericPrintMembers { A = 1 }", Formatter.Format(new RecordStructWithGenericPrintMembers(1)));
    }
}

public record Till(int Cents);
public record Wallet(Till Cash, List<Till> Coins);

public static class TillFormatters
{
    [Vouch.Sdk.ValueFormatter]
    public static string Format(Till value) => "$" + (value.Cents / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class TillFormatter : Vouch.Sdk.IValueFormatter
{
    public bool CanHandle(object? value) => value is Till;
    public string Format(object? value, Vouch.Sdk.FormattingContext context) => "money(" + context.Format(((Till)value!).Cents) + ")";
}

public sealed class WalletFormatter : Vouch.Sdk.IValueFormatter
{
    public bool CanHandle(object? value) => value is Wallet;
    public string Format(object? value, Vouch.Sdk.FormattingContext context) => "wallet " + context.Format(((Wallet)value!).Coins);
}

public sealed class MultiLine : Vouch.Sdk.IValueFormatter
{
    public bool CanHandle(object? value) => value is Till;
    public string Format(object? value, Vouch.Sdk.FormattingContext context) => "a\nb\nc\nd";
}

[CollectionDefinition("Formatting", DisableParallelization = true)]
public sealed class FormattingCollection;

[Collection("Formatting")]
public class FormatterConfigurationTests
{
    private static void Isolated(Action body)
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Clear();
        Vouch.Sdk.VouchConfiguration.Formatting.Reset();
        try { body(); }
        finally
        {
            Vouch.Sdk.VouchConfiguration.Formatters.Clear();
            Vouch.Sdk.VouchConfiguration.Formatting.Reset();
        }
    }

    private static string Msg(Action act) => Assert.Throws<VouchException>(act).Message;

    [Fact]
    public void Registered_formatter_is_used_in_a_failing_message() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new TillFormatter());
        var m = new Till(5);
        Assert.Equal("Expected m to be money(6), but found money(5).", Msg(() => m.Should().Be(new Till(6))));
    });

    [Fact]
    public void Registered_formatter_is_used_for_a_nested_member() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new TillFormatter());
        Assert.Equal("Wallet { Cash = money(5), Coins = [money(1), money(2)] }", Formatter.Format(new Wallet(new Till(5), [new Till(1), new Till(2)])));
    });

    [Fact]
    public void Formatter_can_format_a_collection_through_the_context() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new WalletFormatter());
        Assert.Equal("wallet [Till { Cents = 1 }]", Formatter.Format(new Wallet(new Till(5), [new Till(1)])));
    });

    [Fact]
    public void Most_recently_added_formatter_wins() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new TillFormatter());
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new MultiLine());
        Assert.StartsWith("a\nb", Formatter.Format(new Till(1)));
    });

    [Fact]
    public void Removing_a_formatter_restores_the_default_text() => Isolated(() =>
    {
        var formatter = new TillFormatter();
        Vouch.Sdk.VouchConfiguration.Formatters.Add(formatter);
        Assert.Equal("money(5)", Formatter.Format(new Till(5)));
        Assert.True(Vouch.Sdk.VouchConfiguration.Formatters.Remove(formatter));
        Assert.Equal("Till { Cents = 5 }", Formatter.Format(new Till(5)));
        Assert.False(Vouch.Sdk.VouchConfiguration.Formatters.Remove(formatter));
    });

    [Fact]
    public void Attribute_formatter_is_found_by_assembly() => Isolated(() =>
    {
        static int TillFormatterCount() =>
            Vouch.Sdk.VouchConfiguration.Formatters.Snapshot.Count(f => f.CanHandle(new Till(1)));

        Vouch.Sdk.VouchConfiguration.AddFormattersFrom(typeof(TillFormatters).Assembly);
        Assert.Equal(1, TillFormatterCount());
        Assert.Equal("$1.25", Formatter.Format(new Till(125)));
        Assert.Equal(0, Vouch.Sdk.VouchConfiguration.AddFormattersFrom(typeof(TillFormatters).Assembly));
        Vouch.Sdk.VouchConfiguration.Formatters.Clear();
        Assert.Equal("Till { Cents = 125 }", Formatter.Format(new Till(125)));
        Vouch.Sdk.VouchConfiguration.AddFormattersFrom(typeof(TillFormatters).Assembly);
        Assert.Equal(1, TillFormatterCount());
    });

    [Fact]
    public void Formatter_whose_CanHandle_throws_is_skipped() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new TillFormatter());
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new ThrowingCanHandle());
        Assert.Equal("money(5)", Formatter.Format(new Till(5)));
        Assert.Equal("null", Formatter.Format(null));
    });

    private sealed class ThrowingCanHandle : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => throw new InvalidOperationException();
        public string Format(object? value, Vouch.Sdk.FormattingContext context) => "never";
    }

    [Fact]
    public void Formatter_returning_null_writes_null() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new NullReturning());
        Assert.Equal("null", Formatter.Format(new Till(1)));
    });

    private sealed class NullReturning : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => value is Till;
        public string Format(object? value, Vouch.Sdk.FormattingContext context) => null!;
    }

    public struct Rec { public int Level; }

    private sealed class RecursiveStruct : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => value is Rec;
        public string Format(object? value, Vouch.Sdk.FormattingContext context) => "r(" + context.Format(value) + ")";
    }

    private sealed class Twice : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => value is Rec;
        public string Format(object? value, Vouch.Sdk.FormattingContext context) =>
            context.Format(value) + context.Format(value);
    }

    [Fact]
    public void Recursive_struct_formatter_finishes_quickly() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = int.MaxValue;
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new RecursiveStruct());
        var watch = Stopwatch.StartNew();
        var text = Formatter.Format(new Rec());
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.StartsWith("r(", text);
    });

    [Fact]
    public void Formatter_calling_Format_twice_finishes_quickly() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = int.MaxValue;
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new Twice());
        var watch = Stopwatch.StartNew();
        var text = Formatter.Format(new Rec());
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.NotNull(text);
    });

    [Fact]
    public void Custom_output_is_capped() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new Long());
        Assert.EndsWith("... (800 more chars)", Formatter.Format(new Till(1)));
    });

    private sealed class Long : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => value is Till;
        public string Format(object? value, Vouch.Sdk.FormattingContext context) => new string('x', 1000);
    }

    [Fact]
    public void Huge_MaxDepth_on_a_deep_list_does_not_overflow() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = int.MaxValue;
        Assert.Equal(100, Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth);
        Node? head = null;
        for (var i = 0; i < 10_000; i++)
        {
            head = new Node { Next = head };
        }

        Assert.Contains("{ ... }", Formatter.Format(head));
    });

    private static object Nest(int levels, Func<object, object> wrap)
    {
        object value = 1;
        for (var i = 0; i < levels; i++)
        {
            value = wrap(value);
        }

        return value;
    }

    // These nest 50 levels, far too few to overflow the stack. If the limit is lost they fail on the text and the test host lives.
    // A pair, tuple or entry sitting at MaxDepth still prints, so the marker comes one level below it.
    [Fact]
    public void Nested_key_value_pairs_stop_at_max_depth() => Isolated(() =>
    {
        var text = Formatter.Format(Nest(50, inner => new KeyValuePair<string, object>("k", inner)));
        Assert.Equal(Formatter.MaxDepth + 1, text.Split("[\"k\"]").Length - 1);
        Assert.Equal("[\"k\"] = [\"k\"] = [\"k\"] = [\"k\"] = {...}", text);
    });

    [Fact]
    public void Nested_tuples_stop_at_max_depth() => Isolated(() =>
    {
        var text = Formatter.Format(Nest(50, inner => Tuple.Create(inner)));
        Assert.Equal(Formatter.MaxDepth + 2, text.Split('(').Length - 1);
        Assert.Equal("(((((...)))))", text);
    });

    [Fact]
    public void Nested_value_tuples_stop_at_max_depth() => Isolated(() =>
    {
        var text = Formatter.Format(Nest(50, inner => ValueTuple.Create(inner)));
        Assert.Equal(Formatter.MaxDepth + 2, text.Split('(').Length - 1);
        Assert.Equal("(((((...)))))", text);
    });

    [Fact]
    public void Nested_dictionary_entries_stop_at_max_depth() => Isolated(() =>
    {
        var text = Formatter.Format(Nest(50, inner => new System.Collections.DictionaryEntry("k", inner)));
        Assert.Equal(Formatter.MaxDepth + 1, text.Split("[k").Length - 1);
        Assert.Equal("[k, [k, [k, [k, [...]]]]]", text);
    });

    [Fact]
    public void Pairs_and_tuples_nested_in_each_other_stop_at_max_depth() => Isolated(() =>
    {
        var tuple = false;
        var text = Formatter.Format(Nest(50, inner => (tuple = !tuple) ? Tuple.Create(inner) : new KeyValuePair<string, object>("k", inner)));
        Assert.Equal("[\"k\"] = ([\"k\"] = ({...}))", text);
    });

    // A System.Tuple with eight type arguments holds items 8 and up in Rest, and Rest typed as object can chain without end.
    [Fact]
    public void Rest_chain_of_a_reference_tuple_stops_at_max_depth() => Isolated(() =>
    {
        object chain = Tuple.Create(8);
        for (var i = 0; i < 50; i++)
        {
            chain = new Tuple<int, int, int, int, int, int, int, object>(1, 2, 3, 4, 5, 6, 7, chain);
        }

        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, ...)", Formatter.Format(chain));
    });

    [Fact]
    public void MaxDepth_applies_to_pairs_and_tuples() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = 1;
        Assert.Equal("[\"k\"] = [\"k\"] = {...}", Formatter.Format(Nest(3, inner => new KeyValuePair<string, object>("k", inner))));
        Assert.Equal("(1, (2, (...)))", Formatter.Format((1, (2, (3, 4)))));
        Assert.Equal("(1, (2, (...)))", Formatter.Format(Tuple.Create(1, Tuple.Create(2, Tuple.Create(3, 4)))));
        Assert.Equal("[k, [k, [...]]]", Formatter.Format(Nest(3, inner => new System.Collections.DictionaryEntry("k", inner))));
        Assert.Equal(
            "(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, ...)",
            Formatter.Format(new Tuple<int, int, int, int, int, int, int, Tuple<int, int, int, int, int, int, int, Tuple<int>>>(1, 2, 3, 4, 5, 6, 7, Tuple.Create(8, 9, 10, 11, 12, 13, 14, 15))));
        Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = 5;
        Assert.Equal("((((((1))))))", Formatter.Format(Nest(6, inner => Tuple.Create(inner))));
        Assert.Equal("[\"k\"] = [\"k\"] = [\"k\"] = [\"k\"] = [\"k\"] = [\"k\"] = 1", Formatter.Format(Nest(6, inner => new KeyValuePair<string, object>("k", inner))));
    });

    public sealed class Order
    {
        public string Id { get; set; } = "o1";
        public List<(string Sku, int Qty)> Lines { get; set; } = [("a", 1)];
        public List<KeyValuePair<string, string>> Tags { get; set; } = [new("k", "v")];
    }

    // Pins: a pair, tuple or entry that sits exactly at MaxDepth prints what it printed before it had a limit,
    // so a message can still show which line of an order differs.
    [Fact]
    public void Pair_tuple_or_entry_at_max_depth_prints_as_before() => Isolated(() =>
    {
        Assert.Equal("[[[(1, 2)]]]", Formatter.Format(new List<List<List<(int, int)>>> { new() { new() { (1, 2) } } }));
        Assert.Equal("[[[[\"k\"] = 1]]]", Formatter.Format(new List<List<List<KeyValuePair<string, int>>>> { new() { new() { new("k", 1) } } }));
        Assert.Equal("[[[[k, 1]]]]", Formatter.Format(new List<List<List<System.Collections.DictionaryEntry>>> { new() { new() { new("k", 1) } } }));
        Assert.Equal("[[(1, 2, 3, 4, 5, 6, 7, 8)]]", Formatter.Format(new List<List<Tuple<int, int, int, int, int, int, int, Tuple<int>>>> { new() { Tuple.Create(1, 2, 3, 4, 5, 6, 7, 8) } }));
        Assert.Equal("[Order { Id = \"o1\", Lines = [(a, 1)], Tags = [[\"k\"] = \"v\"] }]", Formatter.Format(new[] { new Order() }));
    });

    // Below MaxDepth only the marker is left, for whatever the pair or tuple holds that can hold more.
    [Fact]
    public void Below_max_depth_a_pair_or_tuple_prints_the_marker() => Isolated(() =>
    {
        Assert.Equal("[[[([...], 1)]]]", Formatter.Format(new List<List<List<(List<int>, int)>>> { new() { new() { (new List<int> { 1 }, 1) } } }));
        Assert.Equal("[[[(1, (...))]]]", Formatter.Format(new List<List<List<(int, (int, int))>>> { new() { new() { (1, (2, 3)) } } }));
        Assert.Equal("[[[[\"k\"] = {...}]]]", Formatter.Format(new List<List<List<KeyValuePair<string, KeyValuePair<string, int>>>>> { new() { new() { new("k", new("j", 1)) } } }));
        Assert.Equal("[[[(1, 2, 3, 4, 5, 6, 7, ...)]]]", Formatter.Format(new List<List<List<Tuple<int, int, int, int, int, int, int, Tuple<int>>>>> { new() { new() { Tuple.Create(1, 2, 3, 4, 5, 6, 7, 8) } } }));
    });

    // The strings in the next three tests are what the formatter printed before tuples and DictionaryEntry
    // had their own writers and pairs had a depth limit. They were captured then and must not change.
    [Fact]
    public void Shallow_reference_tuples_print_as_before() => Isolated(() =>
    {
        Assert.Equal("(1)", Formatter.Format(Tuple.Create(1)));
        Assert.Equal("(1, 2)", Formatter.Format(Tuple.Create(1, 2)));
        Assert.Equal("(1, a)", Formatter.Format(Tuple.Create(1, "a")));
        Assert.Equal("()", Formatter.Format(Tuple.Create<string?>(null)));
        Assert.Equal("(1, )", Formatter.Format(Tuple.Create(1, (string?)null)));
        Assert.Equal("(1, 2, 3, 4, 5, 6, 7)", Formatter.Format(Tuple.Create(1, 2, 3, 4, 5, 6, 7)));
        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 8)", Formatter.Format(Tuple.Create(1, 2, 3, 4, 5, 6, 7, 8)));
        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 8, 9)", Formatter.Format(new Tuple<int, int, int, int, int, int, int, Tuple<int, int>>(1, 2, 3, 4, 5, 6, 7, Tuple.Create(8, 9))));
        Assert.Equal(
            "(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)",
            Formatter.Format(new Tuple<int, int, int, int, int, int, int, Tuple<int, int, int, int, int, int, int, Tuple<int>>>(1, 2, 3, 4, 5, 6, 7, Tuple.Create(8, 9, 10, 11, 12, 13, 14, 15))));
        Assert.Equal("(1, (2, 3))", Formatter.Format(Tuple.Create(1, Tuple.Create(2, 3))));
        Assert.Equal("(((1)))", Formatter.Format(Tuple.Create(Tuple.Create(Tuple.Create(1)))));
        Assert.Equal("(1, (2, 3))", Formatter.Format(Tuple.Create(1, (2, 3))));
        Assert.Equal("[(1, 2)]", Formatter.Format(new[] { Tuple.Create(1, 2) }));
    });

    [Fact]
    public void Shallow_value_tuples_print_as_before() => Isolated(() =>
    {
        Assert.Equal("()", Formatter.Format(default(ValueTuple)));
        Assert.Equal("(1)", Formatter.Format(ValueTuple.Create(1)));
        Assert.Equal("(1, 2)", Formatter.Format((1, 2)));
        Assert.Equal("(1, a)", Formatter.Format((1, "a")));
        Assert.Equal("(1, )", Formatter.Format((1, (string?)null)));
        Assert.Equal("(, 1)", Formatter.Format(((string?)null, 1)));
        Assert.Equal("(True, 5, x)", Formatter.Format((true, 5L, 'x')));
        Assert.Equal("(Monday, System.Int32)", Formatter.Format((DayOfWeek.Monday, typeof(int))));
        Assert.Equal("(00000000-0000-0000-0000-000000000001, 1)", Formatter.Format((Guid.Parse("00000000-0000-0000-0000-000000000001"), 1)));
        Assert.Equal("(1.2, https://example.test/a)", Formatter.Format((new Version(1, 2), new Uri("https://example.test/a"))));
        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 8)", Formatter.Format((1, 2, 3, 4, 5, 6, 7, 8)));
        Assert.Equal(
            "(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20)",
            Formatter.Format((1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20)));
        Assert.Equal("(0, 0, 0, 0, 0, 0, 0, 0)", Formatter.Format(default(ValueTuple<int, int, int, int, int, int, int, int>)));
        Assert.Equal("(1, (2, 3))", Formatter.Format((1, (2, 3))));
        Assert.Equal("(1, (2, 3))", Formatter.Format((1, Tuple.Create(2, 3))));
        Assert.Equal("[(1, a), (2, b)]", Formatter.Format(new List<(int, string)> { (1, "a"), (2, "b") }));
        Assert.Equal("{[(1, 2)] = \"a\"}", Formatter.Format(new Dictionary<(int, int), string> { [(1, 2)] = "a" }));

        var pair = (1, "a");
        Assert.Equal("Expected pair to be (2, a), but found (1, a).", Msg(() => pair.Should().Be((2, "a"))));
    });

    [Fact]
    public void Shallow_pairs_and_entries_print_as_before() => Isolated(() =>
    {
        Assert.Equal("[\"a\"] = [\"b\"] = 1", Formatter.Format(new KeyValuePair<string, KeyValuePair<string, int>>("a", new("b", 1))));
        Assert.Equal("[[\"b\"] = 1] = 2", Formatter.Format(new KeyValuePair<KeyValuePair<string, int>, int>(new("b", 1), 2)));
        Assert.Equal("[\"k\"] = [\"k\"] = [\"k\"] = 1", Formatter.Format(Nest(3, inner => new KeyValuePair<string, object>("k", inner))));
        Assert.Equal("[\"a\"] = (1, 2)", Formatter.Format(new KeyValuePair<string, (int, int)>("a", (1, 2))));
        Assert.Equal("[\"a\"] = [1, 2]", Formatter.Format(new KeyValuePair<string, List<int>>("a", [1, 2])));
        Assert.Equal("[[\"k\"] = (1, )]", Formatter.Format(new List<KeyValuePair<string, Tuple<int, string?>>> { new("k", Tuple.Create(1, (string?)null)) }));
        Assert.Equal("[[\"k\"] = (1, 2)]", Formatter.Format(new List<KeyValuePair<string, (int, int)>> { new("k", (1, 2)) }));
        Assert.Equal("{[\"a\"] = (1, 2)}", Formatter.Format(new Dictionary<string, (int, int)> { ["a"] = (1, 2) }));

        Assert.Equal("[a, 1]", Formatter.Format(new System.Collections.DictionaryEntry("a", 1)));
        Assert.Equal("[a, ]", Formatter.Format(new System.Collections.DictionaryEntry("a", null)));
        Assert.Equal("[a, [b, 1]]", Formatter.Format(new System.Collections.DictionaryEntry("a", new System.Collections.DictionaryEntry("b", 1))));
        Assert.Equal("[a, (1, b)]", Formatter.Format(new System.Collections.DictionaryEntry("a", (1, "b"))));
        Assert.Equal("([a, 1])", Formatter.Format(ValueTuple.Create(new System.Collections.DictionaryEntry("a", 1))));
    });

    // An item that can hold other values is written by the formatter, so the depth limit reaches it.
    // Before, the tuple's own ToString printed a type name for a list and "[k, 1]" for a pair.
    [Fact]
    public void Tuple_items_that_can_nest_are_written_by_the_formatter() => Isolated(() =>
    {
        Assert.Equal("([1, 2], a)", Formatter.Format((new List<int> { 1, 2 }, "a")));
        Assert.Equal("([\"k\"] = 1)", Formatter.Format(ValueTuple.Create(new KeyValuePair<string, int>("k", 1))));
        Assert.Equal("(Row { Code = \"BBB\", Qty = 2 })", Formatter.Format(Tuple.Create(new Row("BBB", 2))));
        Assert.Equal("[a, [1]]", Formatter.Format(new System.Collections.DictionaryEntry("a", new List<int> { 1 })));
        Assert.Equal("(<threw InvalidOperationException>, 1)", Formatter.Format((new BadToString(), 1)));
    });

    // The 200 character cut is for an item that prints as one text. An item the formatter writes keeps the formatter's
    // own limits, so it prints what it prints outside a tuple.
    [Fact]
    public void Tuple_item_written_by_the_formatter_is_not_cut_as_a_whole() => Isolated(() =>
    {
        var list = new List<string> { new('a', 150), new('b', 150) };
        Assert.Equal(308, Formatter.Format(list).Length);
        Assert.Equal("(" + Formatter.Format(list) + ")", Formatter.Format(ValueTuple.Create(list)));
        Assert.Equal("(" + new string('a', 200) + "... (100 more chars), 1)", Formatter.Format((new string('a', 300), 1)));
    });

    public class Boxed(object value) : Tuple<object>(value);

    public class Chained(object rest) : Tuple<int, int, int, int, int, int, int, object>(1, 2, 3, 4, 5, 6, 7, rest);

    // Eight type arguments of its own, one item.
    public class Wide<A, B, C, D, E, F, G, H>() : Tuple<int>(8);

    public class Labelled() : Tuple<int>(1)
    {
        public override string ToString() => "labelled";
    }

    // The next three have a ToString of their own that is not an override, so the one a caller reaches is still Tuple's.
    public class Hiding(object value) : Tuple<object>(value)
    {
        public new string ToString() => "hidden";
    }

    public class GenericText(object value) : Tuple<object>(value)
    {
        public string ToString<T>() => typeof(T).Name;
    }

    public class StaticText(object value) : Tuple<object>(value)
    {
        public static new string ToString() => "static";
    }

    public class HidingLabelled : Labelled
    {
        public new string ToString() => "hidden";
    }

    // Answers ITuple itself: one item more than the type has, and an indexer that throws for the first.
    public class Lying() : Tuple<int, int>(1, 2), ITuple
    {
        int ITuple.Length => 3;

        object? ITuple.this[int index] => index == 0 ? throw new InvalidOperationException() : 2;
    }

    // Not a System.Tuple at all.
    public class Homemade : ITuple
    {
        public int Id => 7;

        int ITuple.Length => int.MaxValue;

        object? ITuple.this[int index] => throw new InvalidOperationException();
    }

    // Formattable, with the ToString() it inherits from Tuple, which makes one nested call per level.
    public class Formattable(object value) : Tuple<object>(value), IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider) => "formatted";
    }

    public class FormattableChained(object rest) : Tuple<int, int, int, int, int, int, int, object>(1, 2, 3, 4, 5, 6, 7, rest), IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider) => "formatted";
    }

    public class FormattableLabelled() : Tuple<int>(1), IFormattable
    {
        public override string ToString() => "labelled";

        public string ToString(string? format, IFormatProvider? formatProvider) => "formatted";
    }

    // As an item of a tuple or an entry, a formattable value prints its own ToString(). For a tuple class that only
    // inherits it, that is Tuple's, so the item has to be written as a tuple or the depth limit is lost.
    [Fact]
    public void Formattable_tuple_class_as_an_item_stops_at_max_depth() => Isolated(() =>
    {
        var deep = new Formattable(Nest(50, inner => new Boxed(inner)));
        Assert.Equal("(((((...)))))", Formatter.Format(Tuple.Create<object>(deep)));
        Assert.Equal("(((((...)))))", Formatter.Format(ValueTuple.Create<object>(deep)));
        Assert.Equal("[((((...)))), ((((...))))]", Formatter.Format(new System.Collections.DictionaryEntry(deep, deep)));

        var chain = new FormattableChained(Nest(50, inner => new Chained(inner is ITuple ? inner : Tuple.Create(inner))));
        Assert.Equal("((1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, ...))", Formatter.Format(Tuple.Create<object>(chain)));
    });

    [Fact]
    public void Shallow_formattable_tuple_class_as_an_item_prints_as_before() => Isolated(() =>
    {
        Assert.Equal("((1), a)", Formatter.Format((new Formattable(1), "a")));
        Assert.Equal("((x))", Formatter.Format(Tuple.Create<object>(new Formattable("x"))));
        Assert.Equal("(labelled)", Formatter.Format(ValueTuple.Create(new FormattableLabelled())));
        Assert.Equal("[labelled, (1)]", Formatter.Format(new System.Collections.DictionaryEntry(new FormattableLabelled(), new Formattable(1))));
    });

    [Fact]
    public void Class_deriving_from_a_tuple_prints_as_a_tuple_and_stops_at_max_depth() => Isolated(() =>
    {
        Assert.Equal("(1)", Formatter.Format(new Boxed(1)));
        Assert.Equal("(((((...)))))", Formatter.Format(Nest(50, inner => new Boxed(inner))));
        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, ...)", Formatter.Format(Nest(50, inner => new Chained(inner is ITuple ? inner : Tuple.Create(inner)))));
    });

    [Fact]
    public void Class_deriving_from_a_tuple_as_Rest_counts_one_level_per_link() => Isolated(() =>
    {
        var chain = Nest(50, inner => new Chained(inner is ITuple ? inner : Tuple.Create(inner)));
        var outer = new Tuple<int, int, int, int, int, int, int, object>(1, 2, 3, 4, 5, 6, 7, chain);
        Assert.Equal("(1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4, 5, 6, 7, ...)", Formatter.Format(outer));
        Assert.Equal(
            "(1, 2, 3, 4, 5, 6, 7, 8)",
            Formatter.Format(new Tuple<int, int, int, int, int, int, int, object>(1, 2, 3, 4, 5, 6, 7, new Wide<int, int, int, int, int, int, int, int>())));
    });

    [Fact]
    public void Tuple_subclass_with_its_own_ToString_keeps_it() => Isolated(() =>
        Assert.Equal("labelled", Formatter.Format(new Labelled())));

    // Only an override is the subclass's own ToString. Anything else leaves Tuple's nested ToString in place.
    [Fact]
    public void Tuple_subclass_that_hides_ToString_stops_at_max_depth() => Isolated(() =>
    {
        Assert.Equal("(((((...)))))", Formatter.Format(Nest(50, inner => new Hiding(inner))));
        Assert.Equal("(((((...)))))", Formatter.Format(Nest(50, inner => new GenericText(inner))));
        Assert.Equal("(((((...)))))", Formatter.Format(Nest(50, inner => new StaticText(inner))));
    });

    [Fact]
    public void Tuple_subclass_with_an_override_further_up_keeps_it() => Isolated(() =>
        Assert.Equal("labelled", Formatter.Format(new HidingLabelled())));

    [Fact]
    public void Item_count_comes_from_the_tuple_type_and_a_throwing_item_stays_in_its_place() => Isolated(() =>
        Assert.Equal("(<threw InvalidOperationException>, 2)", Formatter.Format(new Lying())));

    [Fact]
    public void Homemade_ITuple_prints_as_an_object() => Isolated(() =>
    {
        Assert.Equal("Homemade { Id = 7 }", Formatter.Format(new Homemade()));
        Assert.Equal("(Homemade { Id = 7 }, 1)", Formatter.Format((new Homemade(), 1)));
    });

    [Fact]
    public void Null_formatter_arguments_throw() => Isolated(() =>
    {
        Assert.Throws<ArgumentNullException>(() => Vouch.Sdk.VouchConfiguration.Formatters.Remove(null!));
        Assert.Throws<ArgumentNullException>(() => Vouch.Sdk.VouchConfiguration.Formatters.Contains(null!));
    });

    [Fact]
    public void MaxLines_ignores_a_trailing_newline_and_counts_crlf_once() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new Lines("a\nb\n"));
        Vouch.Sdk.VouchConfiguration.Formatting.MaxLines = 2;
        Assert.Equal("a\nb\n", Formatter.Format(new Till(1)));
        Vouch.Sdk.VouchConfiguration.Formatters.Clear();
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new Lines("a\r\nb\r\nc"));
        Assert.Equal("a\r\nb\n... (1 more lines)", Formatter.Format(new Till(1)));
    });

    private sealed class Lines(string text) : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => value is Till;
        public string Format(object? value, Vouch.Sdk.FormattingContext context) => text;
    }

    [Fact]
    public void Throwing_formatter_does_not_escape() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new ThrowingFormatter());
        Assert.Equal("<threw InvalidOperationException>", Formatter.Format(new Till(1)));
    });

    private sealed class ThrowingFormatter : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => true;
        public string Format(object? value, Vouch.Sdk.FormattingContext context) => throw new InvalidOperationException();
    }

    [Fact]
    public void Formatter_that_reformats_its_own_value_does_not_overflow() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new Reentrant());
        Assert.Equal("<Till { Cents = 1 }>", Formatter.Format(new Till(1)));
    });

    private sealed class Reentrant : Vouch.Sdk.IValueFormatter
    {
        public bool CanHandle(object? value) => value is Till;
        public string Format(object? value, Vouch.Sdk.FormattingContext context) => "<" + context.Format(value) + ">";
    }

    [Fact]
    public void MaxDepth_caps_the_output() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = 1;
        Assert.Equal("Chain { Inner = Chain { ... } }", Formatter.Format(new Chain { Inner = new Chain { Inner = new Chain() } }));
        Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = 5;
        Assert.DoesNotContain("...", Formatter.Format(new Chain { Inner = new Chain { Inner = new Chain() } }));
    });

    [Fact]
    public void MaxItems_caps_the_output() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatting.MaxItems = 2;
        Assert.Equal("[1, 2, ... (3 more)]", Formatter.Format(new List<int> { 1, 2, 3, 4, 5 }));
    });

    [Fact]
    public void MaxLines_caps_the_output() => Isolated(() =>
    {
        Vouch.Sdk.VouchConfiguration.Formatters.Add(new MultiLine());
        Vouch.Sdk.VouchConfiguration.Formatting.MaxLines = 2;
        Assert.Equal("a\nb\n... (2 more lines)", Formatter.Format(new Till(1)));
        Vouch.Sdk.VouchConfiguration.Formatting.MaxLines = 4;
        Assert.Equal("a\nb\nc\nd", Formatter.Format(new Till(1)));
    });

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Options_must_be_at_least_one(int value) => Isolated(() =>
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Vouch.Sdk.VouchConfiguration.Formatting.MaxDepth = value);
        Assert.Throws<ArgumentOutOfRangeException>(() => Vouch.Sdk.VouchConfiguration.Formatting.MaxItems = value);
        Assert.Throws<ArgumentOutOfRangeException>(() => Vouch.Sdk.VouchConfiguration.Formatting.MaxLines = value);
    });

    [Fact]
    public void Defaults_match_the_built_in_limits()
    {
        Assert.Equal(3, Vouch.Sdk.FormattingOptions.DefaultMaxDepth);
        Assert.Equal(10, Vouch.Sdk.FormattingOptions.DefaultMaxItems);
    }

    [Fact]
    public void Null_formatter_is_rejected() =>
        Assert.Throws<ArgumentNullException>(() => Vouch.Sdk.VouchConfiguration.Formatters.Add(null!));
}
