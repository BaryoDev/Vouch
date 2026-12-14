using System.Collections;
using System.Diagnostics;
using Xunit;

namespace Vouch.Tests;

public class EquivalencyTests
{
    public record Bundle(string Name, string[] Tests);

    public record struct Point(int X, int Y);

    public class EqPerson { public int Id { get; set; } public string? Name { get; set; } public int Extra { get; set; } }

    public class EqNode { public EqNode? Next { get; set; } public int Value { get; set; } }

    public class ThrowingGetter { public int Value => throw new InvalidOperationException("nope"); }

    public class WithIndexer
    {
        public int Id { get; set; }
        public int this[int i] => throw new InvalidOperationException("indexer read");
    }

    public class WithStatic
    {
        public static int Counter { get; set; }
        public int Id { get; set; }
    }

    public class Holder { public IEnumerable<int>? Items { get; set; } }

    public class Wrapper { public EqPerson? Inner { get; set; } }

    public class OtherWrapper { public object? Inner { get; set; } }

    public class Money : IEquatable<Money>
    {
        public Money(decimal amount) => Amount = amount;
        public decimal Amount { get; }
        public int Hidden { get; set; }
        public bool Equals(Money? other) => other is not null && other.Amount == Amount;
        public override bool Equals(object? obj) => Equals(obj as Money);
        public override int GetHashCode() => Amount.GetHashCode();
    }

    public enum Color { Red, Green }

    public enum Shade { Red, Green }

    public class Tagged { public Color Color { get; set; } public string? Tag { get; set; } }

    public class OptAddress { public string? City { get; set; } public string? Zip { get; set; } }

    public class OptCustomer { public string? Name { get; set; } public OptAddress? Address { get; set; } }

    public class OptTitled { public int Id { get; set; } public string? Title { get; set; } public int Extra { get; set; } }

    public class OptOrder { public string? Code { get; set; } public List<EqPerson> People { get; set; } = new(); }

    public class OptTitledOrder { public string? Code { get; set; } public List<OptTitled> People { get; set; } = new(); }

    private static OptCustomer Customer(string name, string city, string zip) =>
        new() { Name = name, Address = new OptAddress { City = city, Zip = zip } };

    private static OptOrder Order(params EqPerson[] people) => new() { Code = "o", People = people.ToList() };

    private const string CustomerHead = "Expected subject to be equivalent to the expected OptCustomer, but:";

    // Excluding

    [Fact]
    public void Excluding_skips_the_member() =>
        new EqPerson { Id = 1, Name = "A", Extra = 5 }.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "A", Extra = 9 }, o => o.Excluding(x => x.Extra));

    [Fact]
    public void Excluding_still_reports_other_members()
    {
        var subject = new EqPerson { Id = 1, Name = "A", Extra = 5 };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "B", Extra = 9 }, o => o.Excluding(x => x.Extra)));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Name was \"A\", expected \"B\".", msg);
    }

    [Fact]
    public void Excluding_nested_path_skips_that_member() =>
        Customer("n", "X", "1").Should().BeEquivalentTo(Customer("n", "Y", "1"), o => o.Excluding(x => x.Address!.City));

    [Fact]
    public void Excluding_nested_path_keeps_siblings()
    {
        var subject = Customer("n", "X", "1");
        var msg = Message(() => subject.Should().BeEquivalentTo(Customer("n", "Y", "2"), o => o.Excluding(x => x.Address!.City)));
        Assert.Equal(CustomerHead + "\n  Address.Zip was \"1\", expected \"2\".", msg);
    }

    [Fact]
    public void Excluding_a_collection_member_skips_the_whole_collection() =>
        Order(new EqPerson { Id = 1 }).Should().BeEquivalentTo(Order(new EqPerson { Id = 2 }, new EqPerson { Id = 3 }), o => o.Excluding(x => x.People));

    [Fact]
    public void Excluding_an_element_member_applies_to_every_element() =>
        Order(new EqPerson { Id = 1, Name = "A" }, new EqPerson { Id = 2, Name = "B" })
            .Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "x" }, new EqPerson { Id = 2, Name = "y" }), o => o.WithStrictOrdering().Excluding(x => x.People[0].Name));

    [Fact]
    public void Excluding_an_element_member_still_reports_other_element_members()
    {
        var subject = Order(new EqPerson { Id = 1, Name = "A" }, new EqPerson { Id = 2, Name = "B" });
        var msg = Message(() => subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "x" }, new EqPerson { Id = 3, Name = "y" }), o => o.WithStrictOrdering().Excluding(x => x.People[0].Name)));
        Assert.Equal("Expected subject to be equivalent to the expected OptOrder, but:\n  People[1].Id was 2, expected 3.", msg);
    }

    [Fact]
    public void Excluding_on_the_element_type_of_a_root_collection() =>
        new[] { new EqPerson { Id = 1, Name = "A" } }.Should().BeEquivalentTo(new[] { new EqPerson { Id = 1, Name = "B" } }, o => o.Excluding(x => x.Name));

    // Including

    [Fact]
    public void Including_compares_only_the_included_member() =>
        new EqPerson { Id = 1, Name = "A", Extra = 5 }.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "B", Extra = 9 }, o => o.Including(x => x.Id));

    [Fact]
    public void Including_fails_on_the_included_member()
    {
        var subject = new EqPerson { Id = 1, Name = "A" };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 2, Name = "B" }, o => o.Including(x => x.Id)));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Id was 1, expected 2.", msg);
    }

    [Fact]
    public void Including_two_members_compares_both()
    {
        var subject = new EqPerson { Id = 1, Name = "A", Extra = 5 };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 2, Name = "B", Extra = 9 }, o => o.Including(x => x.Id).Including(x => x.Name)));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Id was 1, expected 2.\n  Name was \"A\", expected \"B\".", msg);
    }

    [Fact]
    public void Including_nested_path_keeps_its_parent_reachable() =>
        Customer("n", "X", "1").Should().BeEquivalentTo(Customer("m", "X", "2"), o => o.Including(x => x.Address!.City));

    [Fact]
    public void Including_nested_path_fails_on_that_member_only()
    {
        var subject = Customer("n", "X", "1");
        var msg = Message(() => subject.Should().BeEquivalentTo(Customer("m", "Y", "2"), o => o.Including(x => x.Address!.City)));
        Assert.Equal(CustomerHead + "\n  Address.City was \"X\", expected \"Y\".", msg);
    }

    [Fact]
    public void Including_a_parent_compares_everything_below_it()
    {
        var subject = Customer("n", "X", "1");
        var msg = Message(() => subject.Should().BeEquivalentTo(Customer("m", "Y", "2"), o => o.Including(x => x.Address)));
        Assert.Equal(CustomerHead + "\n  Address.City was \"X\", expected \"Y\".\n  Address.Zip was \"1\", expected \"2\".", msg);
    }

    [Fact]
    public void Including_an_element_member_passes_when_it_matches() =>
        Order(new EqPerson { Id = 1, Name = "A" }).Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "B" }), o => o.WithStrictOrdering().Including(x => x.People[0].Id));

    [Fact]
    public void Including_an_element_member_fails_on_that_member()
    {
        var subject = Order(new EqPerson { Id = 1, Name = "A" }, new EqPerson { Id = 2 });
        var msg = Message(() => subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "B" }, new EqPerson { Id = 4 }), o => o.WithStrictOrdering().Including(x => x.People[0].Id)));
        Assert.Equal("Expected subject to be equivalent to the expected OptOrder, but:\n  People[1].Id was 2, expected 4.", msg);
    }

    // ExcludingMissingMembers

    [Fact]
    public void Missing_member_is_reported_by_default_and_skipped_when_asked()
    {
        var subject = new { Id = 1 };
        var expected = new EqPerson { Id = 1, Name = "A" };
        Assert.Contains("has no member Name", Message(() => subject.Should().BeEquivalentTo(expected)));
        subject.Should().BeEquivalentTo(expected, o => o.ExcludingMissingMembers());
    }

    [Fact]
    public void ExcludingMissingMembers_still_reports_members_that_differ()
    {
        var subject = new { Id = 2 };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "A" }, o => o.ExcludingMissingMembers()));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Id was 2, expected 1.", msg);
    }

    [Fact]
    public void ExcludingMissingMembers_applies_to_nested_objects() =>
        new { Name = "n", Address = new { City = "X" } }.Should().BeEquivalentTo(Customer("n", "X", "1"), o => o.ExcludingMissingMembers());

    [Fact]
    public void ExcludingMissingMembers_applies_to_collection_elements() =>
        new[] { new { Id = 1 } }.Should().BeEquivalentTo(new[] { new EqPerson { Id = 1, Name = "A" } }, o => o.ExcludingMissingMembers());

    [Fact]
    public void ExcludingMissingMembers_in_a_collection_still_fails_on_differences()
    {
        var subject = new[] { new { Id = 1 } };
        var msg = Message(() => subject.Should().BeEquivalentTo(new[] { new EqPerson { Id = 2, Name = "A" } }, o => o.ExcludingMissingMembers().WithStrictOrdering()));
        Assert.Contains("[0].Id was 1, expected 2.", msg);
    }

    // WithMapping

    [Fact]
    public void WithMapping_compares_against_the_renamed_member() =>
        new OptTitled { Id = 1, Title = "A", Extra = 0 }.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "A" }, o => o.WithMapping(x => x.Name, "Title"));

    [Fact]
    public void WithMapping_fails_with_the_expectation_path()
    {
        var subject = new OptTitled { Id = 1, Title = "A" };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "B" }, o => o.WithMapping(x => x.Name, "Title")));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Name was \"A\", expected \"B\".", msg);
    }

    [Fact]
    public void WithMapping_to_a_missing_subject_member_reports_it()
    {
        var subject = new OptTitled { Id = 1, Title = "A" };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "A" }, o => o.WithMapping(x => x.Name, "Nope")));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  has no member Nope.", msg);
    }

    [Fact]
    public void WithMapping_nested_path_maps_on_the_nested_object() =>
        new { Name = "n", Address = new { Town = "X", Zip = "1" } }.Should().BeEquivalentTo(Customer("n", "X", "1"), o => o.WithMapping(x => x.Address!.City, "Town"));

    [Fact]
    public void WithMapping_nested_path_fails_on_the_nested_member()
    {
        var subject = new { Name = "n", Address = new { Town = "X", Zip = "1" } };
        var msg = Message(() => subject.Should().BeEquivalentTo(Customer("n", "Y", "1"), o => o.WithMapping(x => x.Address!.City, "Town")));
        Assert.Equal(CustomerHead + "\n  Address.City was \"X\", expected \"Y\".", msg);
    }

    [Fact]
    public void WithMapping_applies_to_every_collection_element() =>
        new OptTitledOrder { Code = "o", People = { new OptTitled { Id = 1, Title = "A" }, new OptTitled { Id = 2, Title = "B" } } }
            .Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "A" }, new EqPerson { Id = 2, Name = "B" }), o => o.WithStrictOrdering().WithMapping(x => x.People[0].Name, "Title"));

    [Fact]
    public void WithMapping_in_a_collection_fails_on_the_mapped_member()
    {
        var subject = new OptTitledOrder { Code = "o", People = { new OptTitled { Id = 1, Title = "A" }, new OptTitled { Id = 2, Title = "B" } } };
        var msg = Message(() => subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "A" }, new EqPerson { Id = 2, Name = "Z" }), o => o.WithStrictOrdering().WithMapping(x => x.People[0].Name, "Title")));
        Assert.Equal("Expected subject to be equivalent to the expected OptOrder, but:\n  People[1].Name was \"B\", expected \"Z\".", msg);
    }

    // Immutability and bad input

    [Fact]
    public void Options_calls_on_one_base_do_not_share_state()
    {
        EquivalencyOptions<EqPerson>? withoutName = null;
        EquivalencyOptions<EqPerson>? withoutExtra = null;
        EquivalencyOptions<EqPerson>? both = null;
        var nameDiffers = new EqPerson { Id = 1, Name = "A", Extra = 1 };
        var nameExpected = new EqPerson { Id = 1, Name = "B", Extra = 1 };
        var extraDiffers = new EqPerson { Id = 1, Name = "A", Extra = 1 };
        var extraExpected = new EqPerson { Id = 1, Name = "A", Extra = 2 };

        nameDiffers.Should().BeEquivalentTo(nameExpected, o =>
        {
            withoutName = o.Excluding(x => x.Name);
            withoutExtra = o.Excluding(x => x.Extra);
            both = withoutName.Excluding(x => x.Extra);
            return withoutName;
        });

        nameDiffers.Should().BeEquivalentTo(nameExpected, _ => withoutName!);
        Assert.Throws<VouchException>(() => nameDiffers.Should().BeEquivalentTo(nameExpected, _ => withoutExtra!));
        extraDiffers.Should().BeEquivalentTo(extraExpected, _ => withoutExtra!);
        Assert.Throws<VouchException>(() => extraDiffers.Should().BeEquivalentTo(extraExpected, _ => withoutName!));
        Assert.Throws<VouchException>(() => nameDiffers.Should().BeEquivalentTo(nameExpected, o => o));
        nameDiffers.Should().BeEquivalentTo(nameExpected, _ => both!);
        extraDiffers.Should().BeEquivalentTo(extraExpected, _ => both!);
    }

    [Fact]
    public void Including_on_one_base_does_not_change_another()
    {
        EquivalencyOptions<EqPerson>? onlyId = null;
        var subject = new EqPerson { Id = 1, Name = "A" };
        var expected = new EqPerson { Id = 1, Name = "B" };
        subject.Should().BeEquivalentTo(expected, o => onlyId = o.Including(x => x.Id));
        Assert.Throws<VouchException>(() => subject.Should().BeEquivalentTo(expected, o => o.Excluding(x => x.Id)));
        subject.Should().BeEquivalentTo(expected, _ => onlyId!);
    }

    [Fact]
    public void Expressions_that_are_not_member_accesses_throw()
    {
        var excluding = Assert.Throws<ArgumentException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).Excluding(x => x.Id + 1));
        Assert.StartsWith("Excluding needs a member access such as x => x.Name or x => x.Address.City, but got '", excluding.Message);
        Assert.Equal("member", excluding.ParamName);
        Assert.Throws<ArgumentException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).Including(x => x.ToString()));
        Assert.Throws<ArgumentException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).WithMapping(x => x, "Title"));
        Assert.Throws<ArgumentException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).WithMapping(x => x.Name, ""));
        Assert.Throws<ArgumentNullException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).Excluding(null!));
    }

    [Fact]
    public void Default_options_carry_no_path_rules()
    {
        Assert.False(EquivalencyOptions.Default.HasPathRules);
        Assert.False(new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).WithStrictOrdering().State.HasPathRules);
        Assert.False(new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).ExcludingMissingMembers().State.HasPathRules);
        Assert.True(new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).Excluding(x => x.Id).State.HasPathRules);
    }

    // Using, ComparingByMembers, ComparingByValue, WithoutStrictOrdering, IgnoringCyclicReferences, WithMaxDepth, RespectingRuntimeTypes

    public class OptPriced { public Money? Price { get; set; } }

    private const string OrderHead = "Expected subject to be equivalent to the expected OptOrder, but:";

    [Fact]
    public void Using_comparer_replaces_the_structural_rules_for_that_type() =>
        new EqPerson { Id = 1, Name = "A" }.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "a" }, o => o.Using<string>(StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void Using_comparer_fails_when_the_comparer_says_unequal()
    {
        var subject = new EqPerson { Id = 1, Name = "A" };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "b" }, o => o.Using<string>(StringComparer.OrdinalIgnoreCase)));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Name was \"A\", expected \"b\".", msg);
    }

    [Fact]
    public void Using_comparer_leaves_other_types_structural()
    {
        var subject = new EqPerson { Id = 1, Name = "A" };
        var msg = Message(() => subject.Should().BeEquivalentTo(new EqPerson { Id = 2, Name = "a" }, o => o.Using<string>(StringComparer.OrdinalIgnoreCase)));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Id was 1, expected 2.", msg);
    }

    [Fact]
    public void Using_comparer_applies_inside_collections_and_nested_objects()
    {
        var subject = Order(new EqPerson { Id = 1, Name = "A" });
        subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "a" }), o => o.Using<string>(StringComparer.OrdinalIgnoreCase));
        var msg = Message(() => subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "b" }), o => o.WithStrictOrdering().Using<string>(StringComparer.OrdinalIgnoreCase)));
        Assert.Equal(OrderHead + "\n  People[0].Name was \"A\", expected \"b\".", msg);
    }

    [Fact]
    public void Using_comparer_applies_to_a_root_scalar() =>
        ((object)"A").Should().BeEquivalentTo("a", o => o.Using<string>(StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void Using_comparer_for_a_nullable_type_matches_the_underlying_type() =>
        new { V = 1 }.Should().BeEquivalentTo(new { V = 2 }, o => o.Using<int?>(new AlwaysEqualInts()));

    private sealed class AlwaysEqualInts : IEqualityComparer<int?>
    {
        public bool Equals(int? x, int? y) => true;
        public int GetHashCode(int? obj) => 0;
    }

    [Fact]
    public void Using_member_comparer_applies_to_that_member_only()
    {
        Customer("n", "X", "1").Should().BeEquivalentTo(Customer("n", "x", "1"), o => o.Using<string?>(x => x.Address!.City, StringComparer.OrdinalIgnoreCase));
        var subject = Customer("n", "X", "1");
        var msg = Message(() => subject.Should().BeEquivalentTo(Customer("m", "y", "1"), o => o.Using<string?>(x => x.Address!.City, StringComparer.OrdinalIgnoreCase)));
        Assert.Equal(CustomerHead + "\n  Name was \"n\", expected \"m\".\n  Address.City was \"X\", expected \"y\".", msg);
    }

    [Fact]
    public void Using_member_comparer_applies_to_every_collection_element()
    {
        var subject = Order(new EqPerson { Id = 1, Name = "A" }, new EqPerson { Id = 2, Name = "B" });
        subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "a" }, new EqPerson { Id = 2, Name = "b" }), o => o.WithStrictOrdering().Using<string?>(x => x.People[0].Name, StringComparer.OrdinalIgnoreCase));
        var msg = Message(() => subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1, Name = "a" }, new EqPerson { Id = 2, Name = "c" }), o => o.WithStrictOrdering().Using<string?>(x => x.People[0].Name, StringComparer.OrdinalIgnoreCase)));
        Assert.Equal(OrderHead + "\n  People[1].Name was \"B\", expected \"c\".", msg);
    }

    [Fact]
    public void Using_rejects_null_comparers_and_bad_members()
    {
        Assert.Throws<ArgumentNullException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).Using<string>(null!));
        Assert.Throws<ArgumentException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).Using<int>(x => x.Id + 1, EqualityComparer<int>.Default));
    }

    [Fact]
    public void Using_on_one_instance_does_not_affect_another_built_from_the_same_base()
    {
        var baseOptions = new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).WithStrictOrdering();
        var lenient = baseOptions.Using<string>(StringComparer.OrdinalIgnoreCase);
        var other = baseOptions.ComparingByMembers<Money>();
        Assert.False(baseOptions.State.HasTypeRules);
        Assert.True(lenient.State.HasTypeRules);
        Assert.Empty(other.State.TypeComparers);
        Assert.Empty(baseOptions.State.TypeComparers);
        Assert.Single(lenient.State.TypeComparers);
        Assert.Empty(lenient.State.KindOverrides);
        Assert.False(EquivalencyOptions.Default.HasTypeRules);

        var subject = new EqPerson { Name = "A" };
        subject.Should().BeEquivalentTo(new EqPerson { Name = "a" }, _ => lenient);
        Assert.Throws<VouchException>(() => subject.Should().BeEquivalentTo(new EqPerson { Name = "a" }, _ => other));
    }

    [Fact]
    public void ComparingByMembers_ignores_an_equals_override()
    {
        new Money(1m) { Hidden = 1 }.Should().BeEquivalentTo(new Money(1m) { Hidden = 1 }, o => o.ComparingByMembers<Money>());
        var subject = new Money(1m) { Hidden = 1 };
        var msg = Message(() => subject.Should().BeEquivalentTo(new Money(1m) { Hidden = 2 }, o => o.ComparingByMembers<Money>()));
        Assert.Equal("Expected subject to be equivalent to the expected Money, but:\n  Hidden was 1, expected 2.", msg);
    }

    [Fact]
    public void ComparingByMembers_applies_to_nested_objects_and_collection_elements()
    {
        var subject = new OptPriced { Price = new Money(1m) { Hidden = 1 } };
        var msg = Message(() => subject.Should().BeEquivalentTo(new OptPriced { Price = new Money(1m) { Hidden = 2 } }, o => o.ComparingByMembers<Money>()));
        Assert.Equal("Expected subject to be equivalent to the expected OptPriced, but:\n  Price.Hidden was 1, expected 2.", msg);

        var items = new[] { new Money(1m) { Hidden = 1 } };
        Assert.Contains("[0].Hidden was 1, expected 2.", Message(() => items.Should().BeEquivalentTo(new[] { new Money(1m) { Hidden = 2 } }, o => o.ComparingByMembers<Money>().WithStrictOrdering())));
        items.Should().BeEquivalentTo(new[] { new Money(1m) { Hidden = 2 } });
    }

    [Fact]
    public void ComparingByValue_uses_equals_even_when_the_type_has_members()
    {
        var shared = new ByRef(1, 1);
        new OptByRef { Item = shared }.Should().BeEquivalentTo(new OptByRef { Item = shared }, o => o.ComparingByValue<ByRef>());
        Assert.Throws<VouchException>(() => new OptByRef { Item = new ByRef(1, 1) }.Should().BeEquivalentTo(new OptByRef { Item = new ByRef(1, 1) }, o => o.ComparingByValue<ByRef>()));
        new OptByRef { Item = new ByRef(1, 1) }.Should().BeEquivalentTo(new OptByRef { Item = new ByRef(1, 1) });
    }

    // Does not override Equals: by default compared by members, by value means reference equality.
    public sealed class ByRef
    {
        public ByRef(int key, int other) { Key = key; Other = other; }
        public int Key { get; }
        public int Other { get; }
    }

    public class OptByRef { public ByRef? Item { get; set; } }

    [Fact]
    public void ComparingByValue_fails_with_the_equals_result()
    {
        var subject = new OptPlain { Item = new Plain(1) };
        var expected = new OptPlain { Item = new Plain(1) };
        var msg = Message(() => subject.Should().BeEquivalentTo(expected, o => o.ComparingByValue<Plain>()));
        Assert.Equal($"Expected subject to be equivalent to the expected OptPlain, but:\n  Item was {Formatter.Format(subject.Item)}, expected {Formatter.Format(expected.Item)}.", msg);
        subject.Should().BeEquivalentTo(expected);
    }

    public sealed class Plain { public Plain(int value) => Value = value; public int Value { get; } }

    public class OptPlain { public Plain? Item { get; set; } }

    [Fact]
    public void ComparingByValue_applies_to_collection_elements()
    {
        var item = new ByRef(1, 1);
        var items = new[] { item };
        items.Should().BeEquivalentTo(new[] { item }, o => o.ComparingByValue<ByRef>().WithStrictOrdering());
        Assert.Throws<VouchException>(() => items.Should().BeEquivalentTo(new[] { new ByRef(1, 1) }, o => o.ComparingByValue<ByRef>()));
    }

    [Fact]
    public void ComparingByMembers_and_ByValue_for_the_same_type_let_the_last_call_win()
    {
        var a = new Money(1m) { Hidden = 1 };
        var b = new Money(1m) { Hidden = 2 };
        a.Should().BeEquivalentTo(b, o => o.ComparingByMembers<Money>().ComparingByValue<Money>());
        Assert.Throws<VouchException>(() => a.Should().BeEquivalentTo(b, o => o.ComparingByValue<Money>().ComparingByMembers<Money>()));
    }

    [Fact]
    public void WithoutStrictOrdering_restores_order_insensitive_matching()
    {
        new[] { 1, 2 }.Should().BeEquivalentTo(new[] { 2, 1 }, o => o.WithStrictOrdering().WithoutStrictOrdering());
        Assert.Throws<VouchException>(() => new[] { 1, 2 }.Should().BeEquivalentTo(new[] { 2, 1 }, o => o.WithoutStrictOrdering().WithStrictOrdering()));
    }

    [Fact]
    public void WithoutStrictOrdering_still_fails_on_a_missing_item()
    {
        var subject = Order(new EqPerson { Id = 1 }, new EqPerson { Id = 2 });
        var missing = new EqPerson { Id = 3 };
        var msg = Message(() => subject.Should().BeEquivalentTo(Order(new EqPerson { Id = 1 }, missing), o => o.WithStrictOrdering().WithoutStrictOrdering()));
        Assert.Equal(OrderHead + $"\n  People[1] expected {Formatter.Format(missing)} was not found.", msg);
    }

    [Fact]
    public void WithoutStrictOrdering_applies_to_nested_collections() =>
        Order(new EqPerson { Id = 1 }, new EqPerson { Id = 2 }).Should().BeEquivalentTo(Order(new EqPerson { Id = 2 }, new EqPerson { Id = 1 }), o => o.WithStrictOrdering().WithoutStrictOrdering());

    [Fact]
    public void IgnoringCyclicReferences_treats_a_revisited_pair_as_equal()
    {
        var a = new EqNode(); a.Next = a;
        var b = new EqNode(); b.Next = b;
        a.Should().BeEquivalentTo(b, o => o.IgnoringCyclicReferences());
        Assert.Contains("cyclic reference", Message(() => a.Should().BeEquivalentTo(b)));
    }

    [Fact]
    public void IgnoringCyclicReferences_still_reports_other_differences()
    {
        var a = new EqNode { Value = 1 }; a.Next = a;
        var b = new EqNode { Value = 2 }; b.Next = b;
        var msg = Message(() => a.Should().BeEquivalentTo(b, o => o.IgnoringCyclicReferences()));
        Assert.Equal("Expected a to be equivalent to the expected EqNode, but:\n  Value was 1, expected 2.", msg);
    }

    [Fact]
    public void IgnoringCyclicReferences_applies_inside_collections()
    {
        EqNode Ring() { var x = new EqNode(); var y = new EqNode { Next = x }; x.Next = y; return x; }
        new[] { Ring() }.Should().BeEquivalentTo(new[] { Ring() }, o => o.IgnoringCyclicReferences());
        Assert.Throws<VouchException>(() => new[] { Ring() }.Should().BeEquivalentTo(new[] { Ring() }));
    }

    [Fact]
    public void WithMaxDepth_raises_the_limit() => Chain(50).Should().BeEquivalentTo(Chain(50), o => o.WithMaxDepth(60));

    [Fact]
    public void WithMaxDepth_lowers_the_limit_and_reports_it()
    {
        var a = Chain(10);
        var b = Chain(10);
        var msg = Message(() => a.Should().BeEquivalentTo(b, o => o.WithMaxDepth(3)));
        Assert.Equal("Expected a to be equivalent to the expected EqNode, but:\n  Next.Next.Next.Next is nested deeper than 3 levels.", msg);
    }

    [Fact]
    public void WithMaxDepth_applies_inside_collections()
    {
        Assert.Contains("deeper than 3 levels", Message(() => new[] { Chain(10) }.Should().BeEquivalentTo(new[] { Chain(10) }, o => o.WithMaxDepth(3).WithStrictOrdering())));
        new[] { Chain(10) }.Should().BeEquivalentTo(new[] { Chain(10) }, o => o.WithMaxDepth(20));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void WithMaxDepth_below_one_throws(int depth) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).WithMaxDepth(depth));

    [Fact]
    public void WithMaxDepth_one_is_accepted_and_defaults_are_unchanged()
    {
        Assert.Equal(1, new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default).WithMaxDepth(1).State.MaxDepth);
        Assert.Equal(Equivalency.MaxDepth, EquivalencyOptions.Default.MaxDepth);
        Assert.False(EquivalencyOptions.Default.IgnoreCycles);
    }

    [Fact]
    public void RespectingRuntimeTypes_compares_members_of_the_runtime_type()
    {
        object subject = new EqPerson { Id = 1, Name = "A", Extra = 1 };
        object same = new EqPerson { Id = 1, Name = "A", Extra = 1 };
        subject.Should().BeEquivalentTo(same, o => o.RespectingRuntimeTypes());
        object other = new EqPerson { Id = 1, Name = "A", Extra = 2 };
        var msg = Message(() => subject.Should().BeEquivalentTo(other, o => o.RespectingRuntimeTypes()));
        Assert.Equal("Expected subject to be equivalent to the expected EqPerson, but:\n  Extra was 1, expected 2.", msg);
    }

    [Fact]
    public void RespectingRuntimeTypes_applies_to_members_declared_as_object() =>
        Assert.Contains("Inner.Id was 1, expected 2.", Message(() =>
            new OtherWrapper { Inner = new EqPerson { Id = 1 } }.Should().BeEquivalentTo(new OtherWrapper { Inner = new EqPerson { Id = 2 } }, o => o.RespectingRuntimeTypes())));

    private static string Message(Action act) => Assert.Throws<VouchException>(act).Message;

    private static EqNode Chain(int n)
    {
        var head = new EqNode();
        var cur = head;
        for (var i = 0; i < n; i++) { cur.Next = new EqNode(); cur = cur.Next; }
        return head;
    }

    // from the brief

    [Fact]
    public void Records_compare_by_members_and_list_paths()
    {
        var package = new Bundle("Alpha", new[] { "BBB", "DDD" });
        var msg = Message(() => package.Should().BeEquivalentTo(new Bundle("Alpha basic", new[] { "BBB", "AAA" })));
        Assert.Equal("Expected package to be equivalent to the expected Bundle, but:\n  Name was \"Alpha\", expected \"Alpha basic\".\n  Tests[1] expected \"AAA\" was not found.", msg);
    }

    [Fact] public void Anonymous_expectation_against_class() => new EqPerson { Id = 1, Name = "A", Extra = 9 }.Should().BeEquivalentTo(new { Id = 1, Name = "A" });

    [Fact] public void Missing_member_is_a_difference() => Assert.Contains("has no member Age", Message(() => new EqPerson().Should().BeEquivalentTo(new { Age = 3 })));

    [Fact] public void Any_order_by_default() => new[] { 1, 2, 3 }.Should().BeEquivalentTo([3, 1, 2]);

    [Fact] public void Strict_ordering_fails_on_order() => Assert.Throws<VouchException>(() => new[] { 1, 2 }.Should().BeEquivalentTo(new[] { 2, 1 }, o => o.WithStrictOrdering()));

    [Fact] public void Params_form() => new List<string> { "a", "b" }.Should().BeEquivalentTo("b", "a");

    [Fact] public void Tuples_by_members() => (1, "a").Should().BeEquivalentTo((1, "a"));

    [Fact] public void Nested_collections_any_order() => new[] { new[] { 1, 2 } }.Should().BeEquivalentTo(new[] { new[] { 2, 1 } });

    [Fact]
    public void Null_on_either_side()
    {
        EqPerson? p = null;
        Assert.Throws<VouchException>(() => p.Should().BeEquivalentTo(new EqPerson()));
        Assert.Throws<VouchException>(() => new EqPerson().Should().BeEquivalentTo<EqPerson?>(null));
    }

    [Fact]
    public void Cycle_fails_with_message()
    {
        var a = new EqNode(); a.Next = a;
        var b = new EqNode(); b.Next = b;
        Assert.Contains("cyclic reference", Message(() => a.Should().BeEquivalentTo(b)));
    }

    [Fact] public void Depth_limit_fails_with_message() => Assert.Contains("deeper than 10 levels", Message(() => Chain(50).Should().BeEquivalentTo(Chain(50))));

    [Fact] public void Throwing_getter_is_a_difference() => Assert.Contains("Value threw InvalidOperationException", Message(() => new ThrowingGetter().Should().BeEquivalentTo(new { Value = 1 })));

    [Fact]
    public void Lists_at_most_ten_differences()
    {
        var a = Enumerable.Range(0, 30).ToArray();
        var b = Enumerable.Range(100, 30).ToArray();
        Assert.Contains("... and 20 more differences", Message(() => a.Should().BeEquivalentTo(b, o => o.WithStrictOrdering())));
    }

    [Fact]
    public void Large_any_order_list_is_quick()
    {
        var a = Enumerable.Range(0, 5_000).Select(i => new Row($"C{i}", i)).ToList();
        var b = a.AsEnumerable().Reverse().ToList();
        var sw = Stopwatch.StartNew();
        a.Should().BeEquivalentTo(b);
        Assert.True(sw.ElapsedMilliseconds < 2_000);
    }

    [Fact] public void NotContainEquivalentOf_fails_when_present() => Assert.Throws<VouchException>(() => new[] { new Row("A", 1) }.Should().NotContainEquivalentOf(new { Code = "A" }));

    // review focus: root and message shape

    [Fact] public void Root_scalar_message_has_empty_path() => Assert.Equal("Expected value to be equivalent to the expected Int32, but:\n  was 1, expected 2.", Message(() => new ObjectAssertions(1, null).BeEquivalentTo(2)));

    [Fact] public void Both_null_passes() { object? a = null; a.Should().BeEquivalentTo<object?>(null); }

    [Fact]
    public void Null_subject_message()
    {
        EqPerson? p = null;
        Assert.Equal("Expected p to be equivalent to the expected EqPerson, but:\n  was null, expected EqPerson { Id = 0, Name = null, Extra = 0 }.", Message(() => p.Should().BeEquivalentTo(new EqPerson())));
    }

    [Fact]
    public void Null_expectation_message()
    {
        var p = new EqPerson();
        Assert.Equal("Expected p to be equivalent to the expected EqPerson, but:\n  was EqPerson { Id = 0, Name = null, Extra = 0 }, expected null.", Message(() => p.Should().BeEquivalentTo<EqPerson?>(null)));
    }

    [Fact] public void Same_instance_passes() { var n = new EqNode(); n.Next = n; n.Should().BeEquivalentTo(n); }

    [Fact] public void Value_type_subject_passes_and_fails() { 5.Should().BeEquivalentTo(5); Assert.Throws<VouchException>(() => 5.Should().BeEquivalentTo(6)); }

    [Fact] public void Nullable_subject_passes_and_fails() { int? n = 5; n.Should().BeEquivalentTo(5); Assert.Throws<VouchException>(() => n.Should().BeEquivalentTo(6)); }

    [Fact]
    public void Numeric_and_date_subjects_pass_and_fail()
    {
        var d = new DateTime(2026, 1, 1);
        d.Should().BeEquivalentTo(d);
        Assert.Throws<VouchException>(() => d.Should().BeEquivalentTo(d.AddDays(1)));
        var o = new DateOnly(2026, 1, 1);
        o.Should().BeEquivalentTo(o);
        Assert.Throws<VouchException>(() => o.Should().BeEquivalentTo(o.AddDays(1)));
        var dto = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        dto.Should().BeEquivalentTo(dto);
        Assert.Throws<VouchException>(() => dto.Should().BeEquivalentTo(dto.AddDays(1)));
        DateTime? nd = d;
        nd.Should().BeEquivalentTo(d);
        Assert.Throws<VouchException>(() => nd.Should().BeEquivalentTo(d.AddDays(1)));
        DateTimeOffset? ndto = dto;
        ndto.Should().BeEquivalentTo(dto);
        Assert.Throws<VouchException>(() => ndto.Should().BeEquivalentTo(dto.AddDays(1)));
        DateOnly? nDate = o;
        nDate.Should().BeEquivalentTo(o);
        Assert.Throws<VouchException>(() => nDate.Should().BeEquivalentTo(o.AddDays(1)));
        long l = 3;
        l.Should().BeEquivalentTo(3L);
        Assert.Throws<VouchException>(() => l.Should().BeEquivalentTo(4L));
        long? nl = 3;
        nl.Should().BeEquivalentTo(3L);
        Assert.Throws<VouchException>(() => nl.Should().BeEquivalentTo(4L));
    }

    [Fact]
    public void Configure_overload_on_object_value_and_numeric()
    {
        object o = new[] { 1, 2 };
        o.Should().BeEquivalentTo(new[] { 1, 2 }, x => x.WithStrictOrdering());
        Assert.Throws<VouchException>(() => o.Should().BeEquivalentTo(new[] { 2, 1 }, x => x.WithStrictOrdering()));
        1.Should().BeEquivalentTo(1, x => x.WithStrictOrdering());
        Assert.Throws<VouchException>(() => 1.Should().BeEquivalentTo(2, x => x.WithStrictOrdering()));
        var point = new Point(1, 2);
        point.Should().BeEquivalentTo(new Point(1, 2), x => x);
    }

    [Fact]
    public void Configure_null_throws_up_front()
    {
        Assert.Throws<ArgumentNullException>(() => 1.Should().BeEquivalentTo(1, null!));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().BeEquivalentTo(new[] { 1 }, (Func<EquivalencyOptions<int>, EquivalencyOptions<int>>)null!));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().BeEquivalentTo((IEnumerable<int>)null!));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().BeEquivalentTo((int[])null!));
    }

    [Fact]
    public void Configure_returning_null_throws_with_a_clear_message()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => 1.Should().BeEquivalentTo(1, o => null!));
        Assert.Equal("The configure callback returned null.", ex.Message);

        var list = new List<int> { 1 };
        var listEx = Assert.Throws<InvalidOperationException>(() => list.Should().BeEquivalentTo(new List<int> { 1 }, o => null!));
        Assert.Equal("The configure callback returned null.", listEx.Message);
    }

    // type mismatch

    [Fact] public void Root_type_mismatch_is_reported() => Assert.Equal("Expected value to be equivalent to the expected String, but:\n  was 1, expected \"1\".", Message(() => new ObjectAssertions(1, null).BeEquivalentTo("1")));

    [Fact]
    public void Member_type_mismatch_is_reported()
    {
        var msg = Message(() => new OtherWrapper { Inner = 5 }.Should().BeEquivalentTo(new OtherWrapper { Inner = "5" }));
        Assert.Contains("  Inner was 5, expected \"5\".", msg);
    }

    [Fact] public void Scalar_subject_against_object_expectation_is_a_mismatch() => Assert.Contains("  was 1, expected { Id = 1 }.", Message(() => new ObjectAssertions(1, null).BeEquivalentTo(new { Id = 1 })));

    [Fact] public void Object_subject_against_collection_expectation_is_a_mismatch() => Assert.Contains("Inner was EqPerson", Message(() => new OtherWrapper { Inner = new EqPerson() }.Should().BeEquivalentTo(new OtherWrapper { Inner = new[] { 1 } })));

    [Fact] public void Collection_subject_against_dictionary_expectation_is_a_mismatch() => Assert.Throws<VouchException>(() => new OtherWrapper { Inner = new[] { 1 } }.Should().BeEquivalentTo(new OtherWrapper { Inner = new Dictionary<int, int> { [1] = 1 } }));

    private sealed class IntBox { public int Value { get; init; } }
    private sealed class LongBox { public long Value { get; init; } }
    private sealed class DoubleBox { public double Value { get; init; } }

    [Fact] public void Numbers_of_different_types_compare_by_value() { object o = 1; o.Should().BeEquivalentTo(1L); Assert.Throws<VouchException>(() => o.Should().BeEquivalentTo(2L)); }
    [Fact] public void A_number_and_a_fractional_value_differ() { object o = 2; Assert.Throws<VouchException>(() => o.Should().BeEquivalentTo(1.5)); }
    [Fact] public void A_typed_int_subject_matches_a_long_expectation() { 1.Should().BeEquivalentTo(1L); Assert.Throws<VouchException>(() => 1.Should().BeEquivalentTo(2L)); }
    [Fact]
    public void Number_members_of_different_types_compare_by_value()
    {
        new IntBox { Value = 1 }.Should().BeEquivalentTo(new LongBox { Value = 1 });
        new IntBox { Value = 1 }.Should().BeEquivalentTo(new DoubleBox { Value = 1.0 });
        Assert.Throws<VouchException>(() => new IntBox { Value = 2 }.Should().BeEquivalentTo(new DoubleBox { Value = 1.5 }));
    }
    [Fact] public void Items_of_different_numeric_types_compare_by_value() { new[] { 1, 2 }.Should().BeEquivalentTo(new long[] { 2, 1 }); }
    private sealed class DecimalBox { public decimal Value { get; init; } }
    [Fact] public void A_decimal_member_does_not_equal_a_double_it_only_rounds_to() { Assert.Throws<VouchException>(() => new DecimalBox { Value = 9007199254740993m }.Should().BeEquivalentTo(new DoubleBox { Value = 9007199254740992d })); }
    [Fact] public void A_decimal_does_not_equal_a_double_in_a_nested_array() { Assert.Throws<VouchException>(() => new[] { new object[] { 9007199254740993m } }.Should().BeEquivalentTo(new[] { new object[] { 9007199254740992d } })); }
    [Fact] public void Float_nan_equals_double_nan() { object f = float.NaN; f.Should().BeEquivalentTo(double.NaN); }
    [Fact]
    public void Two_hundred_big_decimals_match_longs_in_reverse_order()
    {
        var subject = Enumerable.Range(0, 200).Select(i => (object)(9007199254740993m + i)).ToArray();
        var expected = Enumerable.Range(0, 200).Select(i => (object)(9007199254740993L + i)).Reverse().ToArray();
        subject.Should().BeEquivalentTo(expected);
    }
    [Fact]
    public void Two_hundred_small_mixed_numbers_match_in_reverse_order()
    {
        var subject = Enumerable.Range(0, 200).Select(i => (object)(decimal)i).ToArray();
        var expected = Enumerable.Range(0, 200).Select(i => (object)(double)i).Reverse().ToArray();
        subject.Should().BeEquivalentTo(expected);
    }
    [Fact] public void An_enum_does_not_equal_an_int() { object o = Color.Green; Assert.Throws<VouchException>(() => o.Should().BeEquivalentTo(1)); }

    [Fact] public void Enums_of_different_types_compare_by_value() { Color.Green.Should().BeEquivalentTo(Shade.Green); Assert.Throws<VouchException>(() => Color.Green.Should().BeEquivalentTo(Shade.Red)); }

    // records, anonymous types and tuples compare by members

    [Fact] public void Record_with_equal_members_passes() => new Row("A", 1).Should().BeEquivalentTo(new Row("A", 1));

    [Fact] public void Record_struct_compares_by_members() { new Point(1, 2).Should().BeEquivalentTo(new Point(1, 2)); Assert.Contains("Y was 2, expected 3.", Message(() => new Point(1, 2).Should().BeEquivalentTo(new Point(1, 3)))); }

    [Fact] public void Record_array_member_is_compared_by_content_not_reference() => new Bundle("A", new[] { "x" }).Should().BeEquivalentTo(new Bundle("A", new[] { "x" }));

    [Fact] public void Anonymous_types_compare_by_members() { new { A = 1, B = "x" }.Should().BeEquivalentTo(new { A = 1, B = "x" }); Assert.Contains("B was \"x\", expected \"y\".", Message(() => new { A = 1, B = "x" }.Should().BeEquivalentTo(new { A = 1, B = "y" }))); }

    [Fact] public void Tuple_class_and_value_tuple_compare_by_members() { Tuple.Create(1, "a").Should().BeEquivalentTo(Tuple.Create(1, "a")); Assert.Contains("Item2 was \"a\", expected \"b\".", Message(() => (1, "a").Should().BeEquivalentTo((1, "b")))); }

    [Fact] public void Extra_subject_members_are_ignored_and_expectation_members_drive() { new Row("A", 1).Should().BeEquivalentTo(new { Code = "A" }); }

    [Fact]
    public void Type_overriding_Equals_uses_Equals_not_members()
    {
        new Money(1m) { Hidden = 1 }.Should().BeEquivalentTo(new Money(1m) { Hidden = 2 });
        Assert.Throws<VouchException>(() => new Money(1m).Should().BeEquivalentTo(new Money(2m)));
    }

    [Fact]
    public void Enum_member_compares_and_reports()
    {
        new Tagged { Color = Color.Red, Tag = "t" }.Should().BeEquivalentTo(new Tagged { Color = Color.Red, Tag = "t" });
        Assert.Contains("Color was Color.Red, expected Color.Green.", Message(() => new Tagged { Color = Color.Red }.Should().BeEquivalentTo(new Tagged { Color = Color.Green })));
    }

    [Fact] public void Nested_member_path() => Assert.Contains("  Inner.Name was \"a\", expected \"b\".", Message(() => new Wrapper { Inner = new EqPerson { Name = "a" } }.Should().BeEquivalentTo(new Wrapper { Inner = new EqPerson { Name = "b" } })));

    [Fact]
    public void Null_member_on_either_side_is_a_difference()
    {
        Assert.Contains("  Inner was null, expected EqPerson", Message(() => new Wrapper().Should().BeEquivalentTo(new Wrapper { Inner = new EqPerson() })));
        Assert.Contains("  Inner was EqPerson", Message(() => new Wrapper { Inner = new EqPerson() }.Should().BeEquivalentTo(new Wrapper())));
    }

    // indexers and statics

    [Fact] public void Indexers_are_skipped() => new WithIndexer { Id = 1 }.Should().BeEquivalentTo(new WithIndexer { Id = 1 });

    [Fact]
    public void Static_members_are_skipped()
    {
        WithStatic.Counter = 1;
        var a = new WithStatic { Id = 1 };
        WithStatic.Counter = 2;
        a.Should().BeEquivalentTo(new WithStatic { Id = 1 });
        Assert.Contains("has no member Counter", Message(() => a.Should().BeEquivalentTo(new { Counter = 2 })));
    }

    // throwing getters

    [Fact] public void Throwing_getter_on_expectation_side_is_a_difference() => Assert.Contains("Value threw InvalidOperationException: nope", Message(() => new { Value = 1 }.Should().BeEquivalentTo(new ThrowingGetter())));

    [Fact] public void Throwing_getter_does_not_stop_other_differences() { var msg = Message(() => new ThrowingGetter().Should().BeEquivalentTo(new { Value = 1, Missing = 2 })); Assert.Contains("Value threw", msg); Assert.Contains("has no member Missing", msg); }

    [Fact]
    public void Throwing_enumerator_is_a_difference()
    {
        IEnumerable<int> Boom() { yield return 1; throw new InvalidOperationException("enum"); }
        Assert.Contains("Items threw InvalidOperationException: enum", Message(() => new Holder { Items = Boom() }.Should().BeEquivalentTo(new Holder { Items = new[] { 1, 2 } })));
    }

    [Fact] public void Throwing_Equals_is_a_difference() => Assert.Contains("threw", Message(() => new ThrowingEquals().Should().BeEquivalentTo(new ThrowingEquals())));

    public class ThrowingEquals { public override bool Equals(object? obj) => throw new InvalidOperationException("eq"); public override int GetHashCode() => 0; }

    // cycles and depth

    [Fact]
    public void Cycle_reports_path_and_does_not_follow()
    {
        var a = new EqNode(); a.Next = a;
        var b = new EqNode(); b.Next = b;
        Assert.Equal("Expected a to be equivalent to the expected EqNode, but:\n  Next is a cyclic reference.", Message(() => a.Should().BeEquivalentTo(b)));
    }

    [Fact]
    public void Two_step_cycle_is_reported()
    {
        EqNode Ring() { var x = new EqNode(); var y = new EqNode { Next = x }; x.Next = y; return x; }
        Assert.Contains("cyclic reference", Message(() => Ring().Should().BeEquivalentTo(Ring())));
    }

    [Fact]
    public void Shared_non_cyclic_references_are_fine()
    {
        var shared = new EqPerson { Id = 1 };
        new[] { shared, shared }.Should().BeEquivalentTo(new[] { new EqPerson { Id = 1 }, new EqPerson { Id = 1 } });
    }

    [Fact] public void Chain_at_the_depth_limit_passes() => Chain(10).Should().BeEquivalentTo(Chain(10));

    [Fact] public void Chain_just_over_the_depth_limit_fails() => Assert.Contains("Next.Next.Next.Next.Next.Next.Next.Next.Next.Next.Next is nested deeper than 10 levels.", Message(() => Chain(12).Should().BeEquivalentTo(Chain(12))));

    // difference cap

    [Fact]
    public void Ten_differences_are_listed_with_the_rest_counted()
    {
        var msg = Message(() => Enumerable.Range(0, 30).ToArray().Should().BeEquivalentTo(Enumerable.Range(100, 30).ToArray(), o => o.WithStrictOrdering()));
        var lines = msg.Split('\n');
        Assert.Equal(1 + 10 + 1, lines.Length);
        Assert.Equal("  [0] was 0, expected 100.", lines[1]);
        Assert.Equal("  ... and 20 more differences", lines[^1]);
    }

    [Fact] public void Exactly_ten_differences_have_no_tail() => Assert.DoesNotContain("more differences", Message(() => Enumerable.Range(0, 10).ToArray().Should().BeEquivalentTo(Enumerable.Range(100, 10).ToArray(), o => o.WithStrictOrdering())));

    // single pass and collections

    [Fact]
    public void Single_pass_member_is_enumerated_once()
    {
        var calls = 0;
        IEnumerable<int> Gen() { calls++; yield return 1; yield return 2; }
        new Holder { Items = Gen() }.Should().BeEquivalentTo(new Holder { Items = new[] { 2, 1 } });
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Single_pass_collection_subject_and_expectation_are_enumerated_once()
    {
        var a = 0; var b = 0;
        IEnumerable<int> A() { a++; yield return 1; yield return 2; }
        IEnumerable<int> B() { b++; yield return 2; yield return 1; }
        A().Should().BeEquivalentTo(B());
        Assert.Equal(1, a);
        Assert.Equal(1, b);
    }

    [Fact] public void Count_mismatch_is_reported() => Assert.Equal("Expected a to be equivalent to the expected Int32[], but:\n  has 2 items, expected 3 items.", Message(() => { var a = new[] { 1, 2 }; a.Should().BeEquivalentTo(new[] { 1, 2, 3 }); }));

    [Fact] public void Single_item_count_wording() => Assert.Contains("has 1 item, expected 2 items.", Message(() => new[] { 1 }.Should().BeEquivalentTo(new[] { 1, 2 })));

    [Fact] public void Null_collection_subject_is_a_difference() { int[]? a = null; Assert.Contains("was null, expected [1]", Message(() => a.Should().BeEquivalentTo(new[] { 1 }))); }

    [Fact] public void Empty_collections_are_equivalent() => Array.Empty<int>().Should().BeEquivalentTo(Array.Empty<int>());

    [Fact]
    public void Strict_ordering_message_lists_positions()
    {
        var msg = Message(() => new[] { 1, 2 }.Should().BeEquivalentTo(new[] { 2, 1 }, o => o.WithStrictOrdering()));
        Assert.Equal("Expected value to be equivalent to the expected Int32[], but:\n  [0] was 1, expected 2.\n  [1] was 2, expected 1.".Replace("value", "new[] { 1, 2 }"), msg);
    }

    [Fact] public void Strict_ordering_passes_in_order() => new[] { 1, 2 }.Should().BeEquivalentTo(new[] { 1, 2 }, o => o.WithStrictOrdering());

    [Fact] public void Strict_ordering_is_inherited_by_nested_collections() => Assert.Throws<VouchException>(() => new[] { new[] { 1, 2 } }.Should().BeEquivalentTo(new[] { new[] { 2, 1 } }, o => o.WithStrictOrdering()));

    [Fact] public void Any_order_with_duplicates_matches_each_item_once() => new[] { 1, 1, 2 }.Should().BeEquivalentTo(new[] { 1, 2, 1 });

    [Fact]
    public void Any_order_duplicates_with_different_multiplicity_fail()
    {
        Assert.Contains("[1] expected 2 was not found.", Message(() => new[] { 1, 1, 3 }.Should().BeEquivalentTo(new[] { 1, 2, 1 })));
        Assert.Contains("[2] expected 1 was not found.", Message(() => new[] { 1, 2, 2 }.Should().BeEquivalentTo(new[] { 2, 1, 1 })));
    }

    [Fact]
    public void Any_order_duplicates_of_records()
    {
        new[] { new Row("A", 1), new Row("A", 1), new Row("B", 2) }.Should().BeEquivalentTo(new[] { new Row("B", 2), new Row("A", 1), new Row("A", 1) });
        Assert.Throws<VouchException>(() => new[] { new Row("A", 1), new Row("A", 1) }.Should().BeEquivalentTo(new[] { new Row("A", 1), new Row("A", 2) }));
    }

    [Fact] public void Any_order_with_nulls() { new string?[] { null, "a" }.Should().BeEquivalentTo(new string?[] { "a", null }); Assert.Throws<VouchException>(() => new string?[] { null, "a" }.Should().BeEquivalentTo(new string?[] { null, null })); }

    [Fact] public void Any_order_matches_anonymous_expectations_against_records() => new[] { new Row("A", 1), new Row("B", 2) }.Should().BeEquivalentTo(new[] { new { Code = "B" }, new { Code = "A" } });

    [Fact] public void Any_order_with_a_mixed_subject_falls_back_to_scanning() => new object[] { "x", 1, new Row("A", 1) }.Should().BeEquivalentTo(new object[] { new Row("A", 1), "x", 1 });

    [Fact] public void Any_order_tuples() => new[] { (1, "a"), (2, "b") }.Should().BeEquivalentTo(new[] { (2, "b"), (1, "a") });

    [Fact] public void Any_order_where_all_keys_collide_still_matches() => Enumerable.Range(0, 500).Select(i => new Row("same", i)).ToList().Should().BeEquivalentTo(Enumerable.Range(0, 500).Reverse().Select(i => new Row("same", i)).ToList());

    public record Loose(string Code, object? Tag);

    [Fact]
    public void Any_order_with_every_key_colliding_stays_within_pairwise_cost()
    {
        var a = Enumerable.Range(0, 1_000).Select(i => new Loose("same", new[] { i })).ToList();
        var b = a.AsEnumerable().Reverse().ToList();
        var sw = Stopwatch.StartNew();
        a.Should().BeEquivalentTo(b);
        Assert.True(sw.ElapsedMilliseconds < 10_000);
        Assert.Throws<VouchException>(() => a.Should().BeEquivalentTo(b.Take(999).Append(new Loose("same", new[] { -1 })).ToList()));
    }

    [Fact]
    public void Collection_of_constants_any_order_scales()
    {
        var a = Enumerable.Range(0, 50_000).ToArray();
        var b = a.Reverse().ToArray();
        var sw = Stopwatch.StartNew();
        a.Should().BeEquivalentTo(b);
        Assert.True(sw.ElapsedMilliseconds < 2_000);
    }

    [Fact]
    public void Large_mismatch_any_order_is_quick()
    {
        var a = Enumerable.Range(0, 5_000).Select(i => new Row($"C{i}", i)).ToList();
        var b = Enumerable.Range(0, 5_000).Select(i => new Row($"D{i}", i)).ToList();
        var sw = Stopwatch.StartNew();
        var msg = Message(() => a.Should().BeEquivalentTo(b));
        Assert.True(sw.ElapsedMilliseconds < 5_000);
        Assert.Contains("... and 4990 more differences", msg);
    }

    [Fact] public void Hash_set_and_enumerable_sources_work() => new HashSet<int> { 1, 2, 3 }.Should().BeEquivalentTo(new Queue<int>(new[] { 3, 2, 1 }));

    [Fact] public void Non_generic_list_of_mixed_numbers() { var l = new ArrayList { 1, "a" }; l.Should().BeEquivalentTo(new object[] { "a", 1 }); }

    [Fact]
    public void List_of_lists_passed_as_one_argument_is_the_expected_sequence()
    {
        var actual = new List<List<int>> { new() { 1, 2 }, new() { 3 } };
        var expected = new List<List<int>> { new() { 3 }, new() { 2, 1 } };
        actual.Should().BeEquivalentTo(expected);
        Assert.Throws<VouchException>(() => actual.Should().BeEquivalentTo(new List<List<int>> { new() { 3 }, new() { 9 } }));
    }

    [Fact]
    public void A_single_list_stays_one_item_when_subject_items_are_lists()
    {
        var actual = new List<List<int>> { new() { 1, 2 } };
        actual.Should().BeEquivalentTo(new List<int> { 2, 1 });
        Assert.Throws<VouchException>(() => actual.Should().BeEquivalentTo(new List<int> { 2, 3 }));
    }

    // dictionaries

    [Fact] public void Dictionaries_with_the_same_content_pass() => new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }.Should().BeEquivalentTo(new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 });

    [Fact] public void Dictionary_value_difference_has_key_path() => Assert.Contains("  [\"a\"] was 1, expected 5.", Message(() => new Dictionary<string, int> { ["a"] = 1 }.Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = 5 })));

    public class Holder2 { public Dictionary<string, int>? Map { get; set; } }

    [Fact] public void Dictionary_path_under_a_member() => Assert.Contains("  Map[\"a\"] was 1, expected 5.", Message(() => new Holder2 { Map = new() { ["a"] = 1 } }.Should().BeEquivalentTo(new Holder2 { Map = new() { ["a"] = 5 } })));

    [Fact]
    public void Dictionary_missing_and_unexpected_keys()
    {
        var msg = Message(() => new Dictionary<string, int> { ["a"] = 1, ["x"] = 9 }.Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }));
        Assert.Contains("has no key \"b\"", msg);
        Assert.Contains("has unexpected key \"x\"", msg);
    }

    [Fact]
    public void Dictionary_typed_as_enumerable_of_pairs_is_compared_as_a_dictionary()
    {
        IEnumerable<KeyValuePair<string, int>> expected = new Dictionary<string, int> { ["a"] = 1 };
        new Dictionary<string, int> { ["a"] = 1 }.Should().BeEquivalentTo(expected);
        Assert.Throws<VouchException>(() => new Dictionary<string, int> { ["a"] = 2 }.Should().BeEquivalentTo(expected));
    }

    [Fact] public void Dictionary_values_compare_structurally() => new Dictionary<int, Row> { [1] = new Row("A", 1) }.Should().BeEquivalentTo(new Dictionary<int, object> { [1] = new { Code = "A" } });

    [Fact] public void Read_only_dictionary_only_types_work() => new ReadOnlyOnlyDictionary(new() { ["a"] = 1 }).Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = 1 });

    [Fact] public void Read_only_dictionary_only_subject_difference() => Assert.Contains("[\"a\"] was 1, expected 2.", Message(() => new Dictionary<string, int> { ["a"] = 1 }.Should().BeEquivalentTo(new ReadOnlyOnlyDictionary(new() { ["a"] = 2 }))));

    [Fact] public void Dictionary_with_different_count_reports_keys() => Assert.Throws<VouchException>(() => new Dictionary<string, int>().Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = 1 }));

    // NotContainEquivalentOf

    [Fact] public void NotContainEquivalentOf_passes_when_absent() => new[] { new Row("A", 1) }.Should().NotContainEquivalentOf(new { Code = "B" });

    [Fact] public void NotContainEquivalentOf_message() => Assert.Equal("Expected rows not to contain an item equivalent to { Code = \"A\" }, but found one at index 1.", Message(() => { var rows = new[] { new Row("B", 1), new Row("A", 1) }; rows.Should().NotContainEquivalentOf(new { Code = "A" }); }));

    [Fact] public void NotContainEquivalentOf_fails_on_null_subject() { Row[]? rows = null; Assert.Equal("Expected rows not to contain an item equivalent to { Code = \"A\" }, but found null.", Message(() => rows.Should().NotContainEquivalentOf(new { Code = "A" }))); }

    [Fact]
    public void NotContainEquivalentOf_enumerates_a_single_pass_source_once()
    {
        var calls = 0;
        IEnumerable<int> Gen() { calls++; yield return 1; yield return 2; }
        Gen().Should().NotContainEquivalentOf(3);
        Assert.Equal(1, calls);
    }

    [Fact] public void NotContainEquivalentOf_with_null_expectation() { new string?[] { "a" }.Should().NotContainEquivalentOf<string?>(null); Assert.Throws<VouchException>(() => new string?[] { null }.Should().NotContainEquivalentOf<string?>(null)); }

    // no NullReferenceException

    [Fact]
    public void Null_in_every_position_never_throws_NRE()
    {
        new object?[] { null, null }.Should().BeEquivalentTo(new object?[] { null, null });
        Assert.Throws<VouchException>(() => new object?[] { null }.Should().BeEquivalentTo(new object?[] { new object() }));
        Assert.Throws<VouchException>(() => new Dictionary<string, object?> { ["a"] = null }.Should().BeEquivalentTo(new Dictionary<string, object?> { ["a"] = new object() }));
    }

    // fix round 1

    public sealed class OneShotSequence : IEnumerable<int>
    {
        private readonly int[] _items;
        private bool _used;

        public OneShotSequence(params int[] items) => _items = items;

        public IEnumerator<int> GetEnumerator()
        {
            if (_used)
            {
                throw new InvalidOperationException("enumerated twice");
            }

            _used = true;
            return ((IEnumerable<int>)_items).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static Holder Shot(params int[] items) => new() { Items = new OneShotSequence(items) };

    [Fact] public void Nested_one_shot_members_that_differ_fail_in_any_order_mode() => Assert.Throws<VouchException>(() => new[] { Shot(1, 2) }.Should().BeEquivalentTo(new[] { Shot(3, 4) }));

    [Fact]
    public void Swapped_items_with_one_shot_members_compare_by_content()
    {
        new[] { Shot(1, 2), Shot(3, 4) }.Should().BeEquivalentTo(new[] { Shot(3, 4), Shot(1, 2) });
        Assert.Throws<VouchException>(() => new[] { Shot(1, 2), Shot(3, 4) }.Should().BeEquivalentTo(new[] { Shot(3, 4), Shot(9, 9) }));
    }

    [Fact] public void One_shot_member_that_throws_on_a_second_pass_is_read_once() => new[] { Shot(1, 2), Shot(3, 4), Shot(5, 6) }.Should().BeEquivalentTo(new[] { Shot(5, 6), Shot(3, 4), Shot(1, 2) });

    [Fact] public void One_shot_members_of_a_large_list_are_read_once() => Enumerable.Range(0, 200).Select(i => Shot(i, i + 1)).ToList().Should().BeEquivalentTo(Enumerable.Range(0, 200).Reverse().Select(i => Shot(i, i + 1)).ToList());

    public class Empty { }

    public class Nested { public Empty? X { get; set; } }

    [Fact]
    public void Expectation_with_no_members_is_a_difference()
    {
        Assert.Equal("Expected value to be equivalent to the expected Empty, but:\n  has no members to compare.", Message(() => new ObjectAssertions(new EqPerson { Id = 1 }, null).BeEquivalentTo(new Empty())));
        Assert.Contains("has no members to compare", Message(() => new EqPerson { Id = 1 }.Should().BeEquivalentTo(new object())));
        Assert.Contains("has no members to compare", Message(() => new EqPerson { Id = 1 }.Should().BeEquivalentTo(new { })));
    }

    [Fact]
    public void Excluding_every_member_is_a_difference()
    {
        var msg = Message(() => new EqPerson { Id = 1, Name = "b", Extra = 9 }.Should().BeEquivalentTo(new EqPerson { Id = 2, Name = "a", Extra = 3 }, o => o.Excluding(x => x.Id).Excluding(x => x.Name).Excluding(x => x.Extra)));
        Assert.Contains("has no members found for comparison", msg);
    }

    [Fact]
    public void Excluding_every_member_of_a_nested_object_passes() => Customer("n", "X", "1").Should().BeEquivalentTo(Customer("n", "Y", "2"), o => o.Excluding(x => x.Address!.City).Excluding(x => x.Address!.Zip));

    [Fact]
    public void Excluding_some_members_still_compares_the_rest() => new EqPerson { Id = 1, Name = "a", Extra = 9 }.Should().BeEquivalentTo(new EqPerson { Id = 1, Name = "a", Extra = 3 }, o => o.Excluding(x => x.Extra));

    [Fact]
    public void ExcludingMissingMembers_with_no_shared_member_still_passes() => new { Zzz = "b" }.Should().BeEquivalentTo(new { Name = "a", Age = 3 }, o => o.ExcludingMissingMembers());

    [Fact] public void Nested_expectation_with_no_members_reports_its_path() => Assert.Contains("\n  Inner has no members to compare.", Message(() => new OtherWrapper { Inner = new EqPerson { Id = 1 } }.Should().BeEquivalentTo(new OtherWrapper { Inner = new Empty() })));

    [Fact]
    public void Empty_expectation_still_passes_for_scalar_equatable_and_collection_kinds()
    {
        Array.Empty<int>().Should().BeEquivalentTo(Array.Empty<int>());
        new Money(1m).Should().BeEquivalentTo(new Money(1m));
        new Dictionary<string, int>().Should().BeEquivalentTo(new Dictionary<string, int>());
    }

    [Fact]
    public void Collection_overloads_bind_as_pinned()
    {
        var list = new List<string> { "a", "b" };
        Func<string[], AndConstraint<GenericCollectionAssertions<string>>> items = list.Should().BeEquivalentTo;
        Func<IEnumerable<string>, AndConstraint<GenericCollectionAssertions<string>>> sequence = list.Should().BeEquivalentTo;
        items(new[] { "b", "a" });
        sequence(new List<string> { "b", "a" });
    }

    [Fact]
    public void List_of_strings_binds_the_sequence_array_and_params_forms()
    {
        var list = new List<string> { "a", "b" };
        list.Should().BeEquivalentTo(new List<string> { "b", "a" });
        list.Should().BeEquivalentTo("b", "a");
        list.Should().BeEquivalentTo(new[] { "b", "a" });
        Assert.Throws<VouchException>(() => list.Should().BeEquivalentTo(new List<string> { "b", "c" }));
        Assert.Throws<VouchException>(() => list.Should().BeEquivalentTo("a"));
    }

    [Fact]
    public void A_list_of_lists_takes_one_list_as_one_item_and_an_enumerable_as_the_sequence()
    {
        var subject = new List<List<int>> { new() { 1, 2 } };
        subject.Should().BeEquivalentTo(new List<int> { 1, 2 });
        Assert.Throws<VouchException>(() => subject.Should().BeEquivalentTo((IEnumerable<int>)new List<int> { 1, 2 }));
    }

    [Fact]
    public void Array_with_configure_uses_the_instance_overload()
    {
        Func<int[], Func<EquivalencyOptions<int>, EquivalencyOptions<int>>, AndConstraint<GenericCollectionAssertions<int>>> f = new[] { 1 }.Should().BeEquivalentTo;
        f(new[] { 1 }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void Strict_ordering_callback_infers_for_object_list_array_and_anonymous_expectations()
    {
        var point = new Point(1, 2);
        point.Should().BeEquivalentTo(new Point(1, 2), o => o.WithStrictOrdering());
        var list = new List<int> { 1, 2 };
        list.Should().BeEquivalentTo(new List<int> { 1, 2 }, o => o.WithStrictOrdering());
        Assert.Throws<VouchException>(() => list.Should().BeEquivalentTo(new List<int> { 2, 1 }, o => o.WithStrictOrdering()));
        var array = new[] { 1, 2 };
        array.Should().BeEquivalentTo(new[] { 1, 2 }, o => o.WithStrictOrdering());
        Assert.Throws<VouchException>(() => array.Should().BeEquivalentTo(new[] { 2, 1 }, o => o.WithStrictOrdering()));
        var anon = new { A = 1, B = new[] { 1, 2 } };
        anon.Should().BeEquivalentTo(new { A = 1, B = new[] { 1, 2 } }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void Options_callbacks_on_the_same_base_do_not_share_state()
    {
        var baseOptions = new EquivalencyOptions<int>(EquivalencyOptions.Default);
        var strict = baseOptions.WithStrictOrdering();
        var other = baseOptions.WithStrictOrdering();
        Assert.NotSame(baseOptions, strict);
        Assert.NotSame(strict, other);
        Assert.False(baseOptions.State.StrictOrdering);
        Assert.True(strict.State.StrictOrdering);
        Assert.False(EquivalencyOptions.Default.StrictOrdering);
    }

    private static IEnumerable<int> Endless() { var i = 0; while (true) { yield return i++; } }

    public class Endlessly { public IEnumerable<int> Items => Endless(); }

    private static string MessageWithin(Action act)
    {
        var task = Task.Run(() => Message(act));
        Assert.True(task.Wait(TimeSpan.FromSeconds(30)), "timed out");
        return task.Result;
    }

    [Fact] public void Endless_member_is_capped() => Assert.Contains("Items has more than 1000000 items, not compared.", MessageWithin(() => new Endlessly().Should().BeEquivalentTo(new Holder { Items = new[] { 1 } })));

    [Fact] public void Endless_collection_subject_is_capped() => Assert.Contains("has more than 1000000 items, not compared", MessageWithin(() => Endless().Should().HaveCount(1)));

    [Fact] public void Endless_dictionary_snapshot_is_capped() => Assert.Contains("has more than 1000000 items, not compared", MessageWithin(() => new Dictionary<int, int>().Should().BeEquivalentTo(new EndlessDictionary())));

    public sealed class EndlessDictionary : IReadOnlyDictionary<int, int>
    {
        public int this[int key] => key;
        public IEnumerable<int> Keys => Endless();
        public IEnumerable<int> Values => Endless();
        public int Count => int.MaxValue;
        public bool ContainsKey(int key) => true;
        public bool TryGetValue(int key, out int value) { value = key; return true; }
        public IEnumerator<KeyValuePair<int, int>> GetEnumerator() { var i = 0; while (true) { yield return new(i, i); i++; } }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Large_nested_lists_with_one_mismatch_finish_quickly()
    {
        var a = Enumerable.Range(0, 5_000).Select(i => new List<int> { i, i + 1, i + 2 }).ToList();
        var b = a.AsEnumerable().Reverse().Select(l => l.ToList()).ToList();
        b[100] = new List<int> { -1, -1, -1 };
        var sw = Stopwatch.StartNew();
        var msg = Message(() => a.Should().BeEquivalentTo(b));
        Assert.True(sw.ElapsedMilliseconds < 3_000, sw.ElapsedMilliseconds.ToString());
        Assert.Contains("[100] expected [-1, -1, -1] was not found.", msg);
    }

    [Fact]
    public void One_more_difference_is_singular()
    {
        var msg = Message(() => Enumerable.Range(0, 11).ToArray().Should().BeEquivalentTo(Enumerable.Range(100, 11).ToArray(), o => o.WithStrictOrdering()));
        Assert.EndsWith("\n  ... and 1 more difference", msg);
    }

    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(30);

    // Only stops a regression from stalling the run; the counted tests check the work done.
    private static T Bounded<T>(Func<T> call)
    {
        var task = Task.Run(call);
        if (!task.Wait(HangGuard))
        {
            Assert.Fail($"Did not finish within {HangGuard.TotalSeconds} s.");
        }

        return task.Result;
    }

    public class SharedNode
    {
        public int Value { get; set; }
        public SharedNode? A { get; set; }
        public SharedNode? B { get; set; }
        public SharedNode? C { get; set; }
        public SharedNode? D { get; set; }
        public SharedNode? E { get; set; }
    }

    public sealed class EqualsCount
    {
        public int Calls;
    }

    public sealed class CountedKey : IEquatable<CountedKey>
    {
        private readonly EqualsCount _count;

        public CountedKey(int id, EqualsCount count)
        {
            Id = id;
            _count = count;
        }

        public int Id { get; }
        public bool Equals(CountedKey? other) => other is not null && other.Id == Id;

        public override bool Equals(object? obj)
        {
            _count.Calls++;
            return Equals(obj as CountedKey);
        }

        public override int GetHashCode() => Id;
    }

    public sealed class ReadCount
    {
        public int Reads;
    }

    public sealed class CountedNode
    {
        private readonly ReadCount _reads;
        private CountedNode? _a;
        private CountedNode? _b;
        private CountedNode? _c;
        private CountedNode? _d;
        private CountedNode? _e;

        public CountedNode(ReadCount reads) => _reads = reads;

        public int Value { get; init; }
        public CountedNode? A { get { _reads.Reads++; return _a; } init => _a = value; }
        public CountedNode? B { get { _reads.Reads++; return _b; } init => _b = value; }
        public CountedNode? C { get { _reads.Reads++; return _c; } init => _c = value; }
        public CountedNode? D { get { _reads.Reads++; return _d; } init => _d = value; }
        public CountedNode? E { get { _reads.Reads++; return _e; } init => _e = value; }
    }

    // At 8 levels the pair memo reads 80 and 180; without it every path is walked, 976,560 reads.
    // Both budgets sit below twice the measured count, so reading each pair twice fails.
    // The mismatch count moves with Equivalency.MaxListed (10) and the five members, since the memo only skips known failures after MaxListed are listed.
    private const int SharedGraphReadBudget = 100;
    private const int SharedGraphMismatchReadBudget = 220;

    private static CountedNode CountedGraph(int levels, int leaf, ReadCount reads)
    {
        var node = new CountedNode(reads) { Value = leaf };
        for (var i = 1; i < levels; i++)
        {
            node = new CountedNode(reads) { A = node, B = node, C = node, D = node, E = node };
        }

        return node;
    }

    public sealed class DiamondNode
    {
        private readonly ReadCount _reads;
        private DiamondArm? _left;
        private DiamondArm? _right;

        public DiamondNode(ReadCount reads) => _reads = reads;

        public int Value { get; init; }
        public DiamondArm? Left { get { _reads.Reads++; return _left; } init => _left = value; }
        public DiamondArm? Right { get { _reads.Reads++; return _right; } init => _right = value; }
    }

    public sealed class DiamondArm
    {
        private readonly ReadCount _reads;
        private readonly DiamondNode _next;

        public DiamondArm(ReadCount reads, DiamondNode next)
        {
            _reads = reads;
            _next = next;
        }

        public DiamondNode Next { get { _reads.Reads++; return _next; } }
    }

    // Each node is reached through two arms, so no object holds the same child in two members and only the pair memo
    // stops the walk doubling at every level. At 12 levels it reads 100 when equal and 188 when the leaf differs,
    // the same as remembering every pair from the start. No memo reads 49,144. The budget is twice the equal count.
    private const int DiamondReadBudget = 200;

    private static DiamondNode DiamondGraph(int levels, int leaf, ReadCount reads)
    {
        var node = new DiamondNode(reads) { Value = leaf };
        for (var i = 0; i < levels; i++)
        {
            node = new DiamondNode(reads) { Left = new DiamondArm(reads, node), Right = new DiamondArm(reads, node) };
        }

        return node;
    }

    // Counts how often the engine copies the items out, which it does once per side each time it walks the pair.
    public sealed class CountedItems : ICollection
    {
        private readonly int[] _items;
        private readonly ReadCount _copies;

        public CountedItems(int count, ReadCount copies)
        {
            _items = Enumerable.Range(0, count).ToArray();
            _copies = copies;
        }

        public int Count => _items.Length;
        public bool IsSynchronized => false;
        public object SyncRoot => this;

        public void CopyTo(Array array, int index)
        {
            _copies.Reads++;
            _items.CopyTo(array, index);
        }

        public IEnumerator GetEnumerator() => _items.GetEnumerator();
    }

    // Counts how often the engine lists the entries, which it does once each time it walks the pair.
    public sealed class CountedTable : Hashtable
    {
        private readonly ReadCount _listings;

        public CountedTable(int count, ReadCount listings)
        {
            _listings = listings;
            for (var i = 0; i < count; i++)
            {
                Add("k" + i, i);
            }
        }

        public override IDictionaryEnumerator GetEnumerator()
        {
            _listings.Reads++;
            return base.GetEnumerator();
        }
    }

    public sealed class ItemsRow
    {
        public object? Items { get; init; }
        public List<EqPerson>? Owners { get; init; }
        public int Id { get; init; }
    }

    public sealed class NodeRow
    {
        public CountedNode? Shared { get; init; }
        public long Id { get; init; }
    }

    public sealed class OwnThenSharedRow
    {
        public EqPerson? Mine { get; init; }
        public CountedNode? Shared { get; init; }
        public long Id { get; init; }
    }

    public sealed class SharedAmongOwnRow
    {
        public EqPerson? Mine1 { get; init; }
        public CountedNode? Shared { get; init; }
        public EqPerson? Mine2 { get; init; }
        public EqPerson? Mine3 { get; init; }
        public long Id { get; init; }
    }

    public sealed class TextNode
    {
        private readonly ReadCount _reads;
        private readonly string _text;

        public TextNode(ReadCount reads, string text)
        {
            _reads = reads;
            _text = text;
        }

        public string Text { get { _reads.Reads++; return _text; } }
    }

    public sealed class TextRow
    {
        public TextNode? Doc { get; init; }
        public long Id { get; init; }
    }

    public sealed class WideNode
    {
        private readonly ReadCount _reads;
        private readonly WideNode? _next;

        public WideNode(ReadCount reads, WideNode? next)
        {
            _reads = reads;
            _next = next;
        }

        public WideNode? Next { get { _reads.Reads++; return _next; } }
        public int P01 { get; init; }
        public int P02 { get; init; }
        public int P03 { get; init; }
        public int P04 { get; init; }
        public int P05 { get; init; }
        public int P06 { get; init; }
        public int P07 { get; init; }
        public int P08 { get; init; }
        public int P09 { get; init; }
        public int P10 { get; init; }
        public int P11 { get; init; }
        public int P12 { get; init; }
        public int P13 { get; init; }
        public int P14 { get; init; }
        public int P15 { get; init; }
    }

    public sealed class WideRow
    {
        public WideNode? Chain { get; init; }
        public long Id { get; init; }
    }

    public class CycleRoot { public QNode? First { get; set; } public PNode? Second { get; set; } }

    // Row i holds lookup object i % lookups on both sides. One walk of a lookup pair is 10 reads.
    private static (List<NodeRow> Left, List<NodeRow> Right) RowsHoldingInTurn(int lookups, int rows, ReadCount reads)
    {
        var a = Enumerable.Range(0, lookups).Select(i => new CountedNode(reads) { Value = i }).ToList();
        var b = Enumerable.Range(0, lookups).Select(i => new CountedNode(reads) { Value = i }).ToList();
        return (Enumerable.Range(0, rows).Select(i => new NodeRow { Shared = a[i % lookups], Id = i }).ToList(),
            Enumerable.Range(0, rows).Select(i => new NodeRow { Shared = b[i % lookups], Id = i }).ToList());
    }

    private static List<ItemsRow> RowsSharing(object items, int rows, int owners) =>
        Enumerable.Range(0, rows).Select(i => new ItemsRow
        {
            Items = items,
            Owners = owners == 0 ? null : Enumerable.Range(0, owners).Select(o => new EqPerson { Id = o }).ToList(),
            Id = i,
        }).ToList();

    public sealed class DriftingKey : IEquatable<DriftingKey>
    {
        private static int _next;
        public DriftingKey(int id) => Id = id;
        public int Id { get; }
        public bool Equals(DriftingKey? other) => other is not null && other.Id == Id;
        public override bool Equals(object? obj) => Equals(obj as DriftingKey);
        public override int GetHashCode() => Interlocked.Increment(ref _next);
    }

    [Fact]
    public void Shared_graph_compare_reads_each_shared_pair_once()
    {
        const int levels = 8;
        var reads = new ReadCount();
        var left = CountedGraph(levels, 1, reads);
        var right = CountedGraph(levels, 1, reads);
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, levels, SharedGraphReadBudget);
    }

    [Fact]
    public void Shared_graph_mismatch_names_the_first_differing_path()
    {
        const int levels = 8;
        var reads = new ReadCount();
        var left = CountedGraph(levels, 1, reads);
        var right = CountedGraph(levels, 2, reads);
        var msg = Bounded(() => Message(() => left.Should().BeEquivalentTo(right)));
        Assert.Contains("\n  A.A.A.A.A.A.A.Value was 1, expected 2.", msg);
        Assert.InRange(reads.Reads, levels, SharedGraphMismatchReadBudget);
    }

    [Fact]
    public void Shared_graph_pair_proven_equal_does_not_hide_a_difference_elsewhere()
    {
        var shared = new SharedNode { Value = 1 };
        var other = new SharedNode { Value = 2 };
        var left = new SharedNode { A = shared, B = shared };
        var right = new SharedNode { A = new SharedNode { Value = 1 }, B = other };
        var msg = Message(() => left.Should().BeEquivalentTo(right));
        Assert.Contains("B.Value was 1, expected 2.", msg);
    }

    [Fact]
    public void Shared_pair_that_differs_is_reported_under_every_member_that_holds_it()
    {
        var shared = new SharedNode { Value = 1 };
        var other = new SharedNode { Value = 2 };
        var left = new SharedNode { A = shared, B = shared };
        var right = new SharedNode { A = other, B = other };
        var msg = Message(() => left.Should().BeEquivalentTo(right));
        Assert.Contains("\n  A.Value was 1, expected 2.", msg);
        Assert.Contains("\n  B.Value was 1, expected 2.", msg);
    }

    // 200 rows hold one collection. It is copied once per side, 2 copies. Walking it again for every row is 400.
    // 5 items is under Equivalency.MemoMinWork, so the pair is kept and settled when the next row reaches it,
    // also when a small object of the row's own finishes in between. 100 items is over, so the pair is settled when
    // first walked. With 20 owners a row, the first kept pair has given way before the next row reaches the
    // collection, so only the count of items stops a second copy.
    [Theory]
    [InlineData(5, 0)]
    [InlineData(5, 1)]
    [InlineData(100, 0)]
    [InlineData(100, 1)]
    [InlineData(100, 20)]
    public void Scalar_collection_shared_by_many_rows_is_copied_once(int items, int owners)
    {
        var copies = new ReadCount();
        var left = RowsSharing(new CountedItems(items, copies), 200, owners);
        var right = RowsSharing(new CountedItems(items, copies), 200, owners);
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(copies.Reads, 2, 3);
    }

    // Same for a dictionary of scalars: its entries are listed once, not once for each of the 200 rows.
    [Fact]
    public void Scalar_dictionary_shared_by_many_rows_is_listed_once()
    {
        var listings = new ReadCount();
        var left = RowsSharing(new CountedTable(100, listings), 200, 20);
        var right = RowsSharing(new CountedTable(100, listings), 200, 20);
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(listings.Reads, 1, 2);
    }

    // 16 small pairs finish under A, B and C, so the pair under D becomes the kept pair when it finishes, at depth 1.
    // E reaches it again at depth 3. Its child is then at depth 4, past a limit of 3, so it has to be walked again.
    [Fact]
    public void Kept_pair_reached_again_deeper_still_hits_the_depth_limit()
    {
        static SharedNode Leaf(int value) => new() { Value = value };
        static SharedNode Graph()
        {
            var kept = new SharedNode { Value = 9, A = Leaf(10) };
            return new SharedNode
            {
                A = new SharedNode { A = Leaf(1), B = Leaf(2), C = Leaf(3), D = Leaf(4), E = Leaf(5) },
                B = new SharedNode { A = Leaf(6), B = Leaf(7), C = Leaf(8), D = Leaf(9), E = Leaf(10) },
                C = new SharedNode { A = Leaf(11), B = Leaf(12), C = Leaf(13) },
                D = kept,
                E = new SharedNode { A = new SharedNode { A = kept } },
            };
        }

        var left = Graph();
        var right = Graph();
        left.Should().BeEquivalentTo(right, o => o.WithMaxDepth(4));
        var msg = Message(() => left.Should().BeEquivalentTo(right, o => o.WithMaxDepth(3)));
        Assert.Equal("Expected left to be equivalent to the expected SharedNode, but:\n  E.A.A.A is nested deeper than 3 levels.", msg);
    }

    // 9 lookup objects in turn: 17 other small pairs finish between two reaches of one, more than the first two kept
    // pairs outlive. The third kept pair stays for Equivalency.MemoKeepLong and is found. From there every equal pair
    // is settled, and each lookup is walked once more: 34 walks, 340 reads. Settling from the start reads 90,
    // and walking a lookup for every row reads 3,000.
    // 50 lookup objects in turn: 99 others finish between two reaches, so it takes a stay of 100 or more to find one.
    // 116 walks, 1,160 reads. Settling from the start reads 500, and a long stay of 60 reads 3,000.
    [Theory]
    [InlineData(9, 90, 400)]
    [InlineData(50, 500, 1500)]
    public void Lookup_objects_held_by_rows_in_turn_are_walked_a_bounded_number_of_times(int lookups, int least, int most)
    {
        var reads = new ReadCount();
        var (left, right) = RowsHoldingInTurn(lookups, 300, reads);
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, least, most);
    }

    // Each row's own object finishes before the shared one, so the first kept pair is never reached again.
    // It gives way after Equivalency.MemoKeepShort others, and the third kept pair is the shared one: 12 walks, 120 reads.
    // With a kept pair that never gives way it is 2,410, and with long stays only it is 610.
    [Fact]
    public void Shared_object_behind_an_object_of_the_row_is_found_when_the_kept_pair_gives_way()
    {
        var reads = new ReadCount();
        var a = new CountedNode(reads) { Value = 1 };
        var b = new CountedNode(reads) { Value = 1 };
        var left = Enumerable.Range(0, 300).Select(i => new OwnThenSharedRow { Mine = new EqPerson { Id = i }, Shared = a, Id = i }).ToList();
        var right = Enumerable.Range(0, 300).Select(i => new OwnThenSharedRow { Mine = new EqPerson { Id = i }, Shared = b, Id = i }).ToList();
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, 10, 200);
    }

    // Each row has an object of its own, then the shared one, then two more of its own, so a row finishes five small
    // pairs and the shared one is the second. A kept pair that gives way after 16 or 180 others is replaced one or
    // two places further on in the row each time, so it takes the two short stays and two long ones before the shared
    // pair is kept and the next row finds it: 80 walks, 800 reads. If a long stay never ends, or the short stays come
    // back after it, the shared pair is never the kept one and only the work count stops the walks, at 1,450 reads.
    [Fact]
    public void Shared_object_among_objects_of_the_row_is_found_after_the_long_stays()
    {
        var reads = new ReadCount();
        var a = new CountedNode(reads) { Value = 1 };
        var b = new CountedNode(reads) { Value = 1 };
        List<SharedAmongOwnRow> Rows(CountedNode shared) => Enumerable.Range(0, 300).Select(i => new SharedAmongOwnRow
        {
            Mine1 = new EqPerson { Id = i },
            Shared = shared,
            Mine2 = new EqPerson { Id = i },
            Mine3 = new EqPerson { Id = i },
            Id = i,
        }).ToList();
        var left = Rows(a);
        var right = Rows(b);
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, 10, 1100);
    }

    // 200 lookup objects in turn: 399 other small pairs finish between two reaches of one, so no kept pair is found.
    // The list of 1,000 rows counts 1,001 by itself, so the work passes Equivalency.MemoAllWork in row 12. From there
    // every equal pair is settled and each lookup is walked once more: 211 walks, 2,110 reads. Settling from the
    // start reads 2,000, never doing so 10,000, and a switch at 2,048 reads 7,230.
    [Fact]
    public void Lookup_objects_too_many_to_keep_are_settled_once_the_comparison_is_large()
    {
        var reads = new ReadCount();
        var (left, right) = RowsHoldingInTurn(200, 1000, reads);
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, 2000, 3000);
    }

    // 300 objects in turn, each with a string of 4,096 characters. A string that long counts 16, so each pair is
    // large and is settled when first walked: 300 walks, 600 reads. With strings not counted it is 1,020.
    [Fact]
    public void Shared_object_with_a_long_string_is_walked_once()
    {
        var reads = new ReadCount();
        var textA = new string('x', 4096);
        var textB = new string('x', 4096);
        var a = Enumerable.Range(0, 300).Select(_ => new TextNode(reads, textA)).ToList();
        var b = Enumerable.Range(0, 300).Select(_ => new TextNode(reads, textB)).ToList();
        var left = Enumerable.Range(0, 600).Select(i => new TextRow { Doc = a[i % 300], Id = i }).ToList();
        var right = Enumerable.Range(0, 600).Select(i => new TextRow { Doc = b[i % 300], Id = i }).ToList();
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, 600, 700);
    }

    // 300 chains of 6 objects in turn, each object with 16 members. 16 members count 2, so a chain is 18 and is
    // settled when first walked: 300 walks, 3,600 reads. With members not counted a chain is 6, and the
    // first ones are walked again: 4,310 reads.
    [Fact]
    public void Shared_chain_of_wide_objects_is_walked_once()
    {
        var reads = new ReadCount();
        WideNode Chain()
        {
            WideNode? node = null;
            for (var i = 0; i < 6; i++)
            {
                node = new WideNode(reads, node) { P01 = i };
            }

            return node!;
        }

        var a = Enumerable.Range(0, 300).Select(_ => Chain()).ToList();
        var b = Enumerable.Range(0, 300).Select(_ => Chain()).ToList();
        var left = Enumerable.Range(0, 600).Select(i => new WideRow { Chain = a[i % 300], Id = i }).ToList();
        var right = Enumerable.Range(0, 600).Select(i => new WideRow { Chain = b[i % 300], Id = i }).ToList();
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, 3600, 4000);
    }

    // The first probe of the pair finds a difference and stops. If the pair were then kept as equal,
    // both expected items would match the same subject item.
    [Fact]
    public void Pair_that_differs_inside_an_unordered_match_is_not_kept_as_equal()
    {
        var a = new SharedNode { Value = 1 };
        var b = new SharedNode { Value = 2 };
        var left = new[] { a, a };
        var right = new[] { b, b };
        var msg = Message(() => left.Should().BeEquivalentTo(right));
        Assert.Contains("\n  [0] expected SharedNode { Value = 2,", msg);
        Assert.Contains("\n  [1] expected SharedNode { Value = 2,", msg);
    }

    // Under First, the child's way back to its parent is an ignored cycle, so the child shows no difference there.
    // Under Second the same child is reached outside its parent, the way back is compared and the names differ.
    [Fact]
    public void Pair_with_an_ignored_cycle_under_it_is_not_kept_as_equal()
    {
        var left = new CycleRoot { First = Cyclic("a") };
        left.Second = left.First.Child;
        var right = new CycleRoot { First = Cyclic("b") };
        right.Second = right.First.Child;
        var msg = Message(() => left.Should().BeEquivalentTo(right, o => o.IgnoringCyclicReferences()));
        Assert.Equal("Expected left to be equivalent to the expected CycleRoot, but:\n  First.Name was \"a\", expected \"b\".\n  Second.Back.Name was \"a\", expected \"b\".", msg);
    }

    // 50 rows in reverse order hold one small node. Each row is probed in place, fails on Id, and is matched by hash,
    // so the node is reached about 100 times. It is read once, 10 reads. Walking it at every reach is 750.
    [Fact]
    public void Small_node_shared_by_reordered_rows_is_read_once()
    {
        const int rows = 50;
        var reads = new ReadCount();
        var a = new CountedNode(reads) { Value = 1 };
        var b = new CountedNode(reads) { Value = 1 };
        var left = Enumerable.Range(0, rows).Select(i => new NodeRow { Shared = a, Id = i }).ToList();
        var right = Enumerable.Range(0, rows).Select(i => new NodeRow { Shared = b, Id = rows - 1 - i }).ToList();
        Bounded(() => { left.Should().BeEquivalentTo(right); return 0; });
        Assert.InRange(reads.Reads, 10, 19);
    }

    [Fact]
    public void Diamond_graph_compare_does_not_walk_every_path()
    {
        const int levels = 12;
        var reads = new ReadCount();
        var left = DiamondGraph(levels, 1, reads);
        var right = DiamondGraph(levels, 1, reads);
        Bounded(() => { left.Should().BeEquivalentTo(right, o => o.WithMaxDepth(2 * levels)); return 0; });
        Assert.InRange(reads.Reads, levels, DiamondReadBudget);
    }

    [Fact]
    public void Diamond_graph_mismatch_names_the_first_differing_path_and_counts_every_path()
    {
        const int levels = 12;
        var reads = new ReadCount();
        var left = DiamondGraph(levels, 1, reads);
        var right = DiamondGraph(levels, 2, reads);
        var msg = Bounded(() => Message(() => left.Should().BeEquivalentTo(right, o => o.WithMaxDepth(2 * levels))));
        Assert.Contains("\n  " + string.Concat(Enumerable.Repeat("Left.Next.", levels)) + "Value was 1, expected 2.", msg);
        Assert.EndsWith("\n  ... and 4086 more differences", msg);
        Assert.InRange(reads.Reads, levels, DiamondReadBudget);
    }

    [Fact]
    public void Any_order_200000_reversed_uris_match_within_30_seconds()
    {
        var a = Enumerable.Range(0, 200_000).Select(i => new Uri($"http://example.com/{i}")).ToArray();
        var b = a.Reverse().ToArray();
        Bounded(() => { a.Should().BeEquivalentTo(b); return 0; });
    }

    [Fact]
    public void Any_order_matching_of_reversed_equatable_objects_calls_equals_at_most_4_times_per_item()
    {
        const int n = 5_000;
        var count = new EqualsCount();
        var a = Enumerable.Range(0, n).Select(i => new CountedKey(i, count)).ToArray();
        var b = Enumerable.Range(0, n).Select(i => new CountedKey(n - 1 - i, count)).ToArray();
        Bounded(() => { a.Should().BeEquivalentTo(b); return 0; });
        // The hash match costs 1.5n (a bucket hit per item, plus a failed in-place probe while that slot is unused); a linear scan costs n squared over 2.
        Assert.InRange(count.Calls, n, 4 * n);
    }

    [Fact]
    public void Any_order_matches_equatable_objects_whose_hash_code_disagrees_with_equals()
    {
        var a = Enumerable.Range(0, 100).Select(i => new DriftingKey(i)).ToArray();
        var b = a.Reverse().Select(k => new DriftingKey(k.Id)).ToArray();
        a.Should().BeEquivalentTo(b);
    }

    public sealed class ReadOnlyOnlyDictionary : IReadOnlyDictionary<string, int>
    {
        private readonly Dictionary<string, int> _inner;
        public ReadOnlyOnlyDictionary(Dictionary<string, int> inner) => _inner = inner;
        public int this[string key] => _inner[key];
        public IEnumerable<string> Keys => _inner.Keys;
        public IEnumerable<int> Values => _inner.Values;
        public int Count => _inner.Count;
        public bool ContainsKey(string key) => _inner.ContainsKey(key);
        public bool TryGetValue(string key, out int value) => _inner.TryGetValue(key, out value);
        public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => _inner.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public class HItem { public int Id { get; set; } public string? Tag { get; set; } public string? Note { get; set; } }

    public class HHolder { public List<HItem> Items { get; set; } = new(); }

    private static HHolder Reversed(bool expected)
    {
        var holder = new HHolder();
        for (var i = 0; i < 20; i++)
        {
            var id = expected ? 19 - i : i;
            holder.Items.Add(new HItem { Id = id, Tag = expected ? "T" + id : "t" + id, Note = (expected ? "e" : "s") + id });
        }

        return holder;
    }

    [Fact]
    public void Many_items_in_reverse_order_ignore_an_excluded_member_that_differs()
    {
        var subject = Reversed(false);
        var expected = Reversed(true);
        subject.Should().BeEquivalentTo(expected, o => o.Excluding(x => x.Items[0].Note).Excluding(x => x.Items[0].Tag));
        Assert.Throws<VouchException>(() => subject.Should().BeEquivalentTo(expected, o => o.Excluding(x => x.Items[0].Tag)));
    }

    [Fact]
    public void Many_items_in_reverse_order_use_a_member_comparer()
    {
        var subject = Reversed(false);
        var expected = Reversed(true);
        subject.Should().BeEquivalentTo(expected, o => o.Excluding(x => x.Items[0].Note).Using(x => x.Items[0].Tag, StringComparer.OrdinalIgnoreCase));
    }

    public class QNode { public PNode? Child { get; set; } public string? Name { get; set; } }

    public class PNode { public QNode? Back { get; set; } }

    private static QNode Cyclic(string name)
    {
        var p = new PNode();
        var q = new QNode { Child = p, Name = name };
        p.Back = q;
        return q;
    }

    [Fact]
    public void IgnoringCyclicReferences_does_not_settle_a_pair_whose_ancestor_fails()
    {
        var msg = Message(() => Cyclic("a").Should().BeEquivalentTo(Cyclic("b"), o => o.IgnoringCyclicReferences()));
        Assert.Contains("Name was \"a\", expected \"b\".", msg);

        var subject = new List<QNode> { Cyclic("a"), Cyclic("c") };
        var expected = new List<QNode> { Cyclic("c"), Cyclic("b") };
        Assert.Throws<VouchException>(() => subject.Should().BeEquivalentTo(expected, o => o.IgnoringCyclicReferences()));
        Assert.Throws<VouchException>(() => subject.Should().BeEquivalentTo(expected, o => o.IgnoringCyclicReferences().WithStrictOrdering()));
    }

    public struct NAddr { public string? City { get; set; } }

    public class NHolder { public int? NullableInt { get; set; } public NAddr? Addr { get; set; } }

    [Fact]
    public void Excluding_resolves_through_Nullable_Value()
    {
        new NHolder { NullableInt = 1 }.Should().BeEquivalentTo(new NHolder { NullableInt = 2 }, o => o.Excluding(x => x.NullableInt!.Value));
        new NHolder { Addr = new NAddr { City = "a" } }.Should().BeEquivalentTo(new NHolder { Addr = new NAddr { City = "b" } }, o => o.Excluding(x => x.Addr!.Value.City));
        Assert.Throws<VouchException>(() => new NHolder { NullableInt = 1 }.Should().BeEquivalentTo(new NHolder { NullableInt = 2 }));
    }

    [Fact]
    public void ExcludingMissingMembers_still_reports_a_missing_mapping_target()
    {
        var msg = Message(() => new EqPerson { Name = "a" }.Should().BeEquivalentTo(new EqPerson { Name = "a" }, o => o.WithMapping(x => x.Name, "Typo").ExcludingMissingMembers()));
        Assert.Contains("Typo", msg);
    }

    public class ValueTaskBox { public ValueTask<int>[]? Items { get; set; } }

    public sealed class HidingTask : Task<int>
    {
        public HidingTask() : base(() => 1) { }

        public new string Status => "hidden";
    }

    private sealed class TaskBound<T> where T : Task;

    [Theory]
    [InlineData(typeof(Task))]
    [InlineData(typeof(Task<int>))]
    [InlineData(typeof(HidingTask))]
    [InlineData(typeof(ValueTask))]
    [InlineData(typeof(ValueTask<int>))]
    [InlineData(typeof(Lazy<int>))]
    [InlineData(typeof(Lazy<int, string>))]
    public void Task_ValueTask_and_Lazy_types_are_safe_only_and_compared_with_Equals(Type type)
    {
        Assert.True(Formatter.IsSafeOnly(type));
        Assert.Equal(TypeKind.Equatable, MemberCache.Classify(type));
    }

    [Theory]
    [InlineData(typeof(Task[]))]
    [InlineData(typeof(Task<int>[]))]
    [InlineData(typeof(ValueTask[]))]
    [InlineData(typeof(ValueTask<int>[]))]
    [InlineData(typeof(ValueTask<int>[][]))]
    [InlineData(typeof(ValueTask<int>[,]))]
    [InlineData(typeof(Lazy<int>[]))]
    [InlineData(typeof(Lazy<int, string>[]))]
    public void Arrays_of_safe_only_types_are_sequences(Type type)
    {
        Assert.False(Formatter.IsSafeOnly(type));
        Assert.Equal(TypeKind.Sequence, MemberCache.Classify(type));
    }

    [Fact]
    public void Types_that_no_value_can_have_are_not_safe_only()
    {
        Assert.False(Formatter.IsSafeOnly(typeof(Task<>)));
        Assert.False(Formatter.IsSafeOnly(typeof(ValueTask<>)));
        Assert.False(Formatter.IsSafeOnly(typeof(Lazy<>)));
        Assert.False(Formatter.IsSafeOnly(typeof(TaskBound<>).GetGenericArguments()[0]));
        Assert.False(Formatter.IsSafeOnly(typeof(Task<int>).MakeByRefType()));
        Assert.False(Formatter.IsSafeOnly(typeof(ValueTask<int>).MakeByRefType()));
        Assert.False(Formatter.IsSafeOnly(typeof(ValueTask<int>).MakePointerType()));
        Assert.False(Formatter.IsSafeOnly(typeof(ValueTask<int>?)));
    }

    [Fact]
    public void Equal_arrays_of_ValueTask_are_equivalent()
    {
        new[] { new ValueTask<int>(1) }.Should().BeEquivalentTo(new[] { new ValueTask<int>(1) });
        new[] { new[] { new ValueTask<int>(1) } }.Should().BeEquivalentTo(new[] { new[] { new ValueTask<int>(1) } });
        new { Items = new[] { ValueTask.CompletedTask } }.Should().BeEquivalentTo(new { Items = new[] { ValueTask.CompletedTask } });
        new ValueTaskBox { Items = [new ValueTask<int>(1), new ValueTask<int>(2)] }
            .Should().BeEquivalentTo(new ValueTaskBox { Items = [new ValueTask<int>(1), new ValueTask<int>(2)] });
    }

    [Fact]
    public void Different_arrays_of_ValueTask_are_not_equivalent()
    {
        Assert.Throws<VouchException>(() => new[] { new ValueTask<int>(1) }.Should().BeEquivalentTo(new[] { new ValueTask<int>(2) }));
        Assert.Throws<VouchException>(() => new ValueTaskBox { Items = [new ValueTask<int>(1)] }.Should().BeEquivalentTo(new ValueTaskBox { Items = [new ValueTask<int>(2)] }));
    }

    [Fact]
    public void ComparingByMembers_rejects_an_array_of_ValueTask()
    {
        var options = new EquivalencyOptions<ValueTaskBox>(EquivalencyOptions.Default);
        Assert.Throws<ArgumentException>(() => options.ComparingByMembers<ValueTask<int>[]>());
    }

    [Fact]
    public void Task_subclass_that_hides_Status_is_compared_with_Equals()
    {
        var task = new HidingTask();
        task.Should().BeEquivalentTo(task);
        Assert.Throws<VouchException>(() => task.Should().BeEquivalentTo(new HidingTask()));
    }

    [Fact]
    public void Lazy_subclass_is_compared_with_Equals_and_its_factory_does_not_run()
    {
        var runs = 0;
        var subject = new Lazy<int, string>(() => ++runs, "meta");
        var expected = new Lazy<int, string>(() => ++runs, "meta");

        var failure = Record.Exception(() => subject.Should().BeEquivalentTo(expected));

        Assert.Equal(0, runs);
        Assert.IsType<VouchException>(failure);
        subject.Should().BeEquivalentTo(subject);
        Assert.Equal(0, runs);
    }

    // ShapeOf remembers a type's kind for the whole process. These two are compared by no other test,
    // so what the next tests see depends on them alone.
    private sealed class OnlyHereLazy(Func<int> factory) : Lazy<int>(factory);

    private sealed class OnlyHereTask() : Task<int>(() => 1);

    [Fact]
    public void Safe_only_types_are_classified_the_same_when_the_safe_member_was_not_found()
    {
        foreach (var type in new[] { typeof(Task<int>), typeof(ValueTask<int>), typeof(Lazy<int>), typeof(Lazy<int, string>) })
        {
            Assert.Equal(TypeKind.Equatable, FormatterTests.WithoutSafeMembers(() => MemberCache.Classify(type)));
        }
    }

    [Fact]
    public void Lazy_whose_safe_member_was_not_found_is_compared_with_Equals_and_its_factory_does_not_run()
    {
        var runs = 0;
        var subject = new OnlyHereLazy(() => ++runs);
        var expected = new OnlyHereLazy(() => ++runs);

        var failure = FormatterTests.WithoutSafeMembers(() => Record.Exception(() => subject.Should().BeEquivalentTo(expected)));

        Assert.Equal(0, runs);
        Assert.Contains("was OnlyHereLazy, expected OnlyHereLazy", Assert.IsType<VouchException>(failure).Message);
    }

    [Fact]
    public async Task Unfinished_task_whose_safe_member_was_not_found_is_compared_with_Equals_and_does_not_block()
    {
        // The task is never started, so reading Result would block for good.
        var compare = Task.Run(() => FormatterTests.WithoutSafeMembers(
            () => Record.Exception(() => new OnlyHereTask().Should().BeEquivalentTo(new OnlyHereTask()))));
        var finished = await Task.WhenAny(compare, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(compare, finished);
        Assert.Contains("was OnlyHereTask, expected OnlyHereTask", Assert.IsType<VouchException>(await compare).Message);
    }

    [Fact]
    public void Type_that_looks_like_ValueTask_by_name_is_compared_by_members()
    {
        Assert.False(Formatter.IsSafeOnly(typeof(ValueTaskLookalike)));
        new ValueTaskLookalike { Id = 1 }.Should().BeEquivalentTo(new ValueTaskLookalike { Id = 1 });
        Assert.Throws<VouchException>(() => new ValueTaskLookalike { Id = 1 }.Should().BeEquivalentTo(new ValueTaskLookalike { Id = 2 }));
    }

    [Fact]
    public void ComparingByMembers_rejects_scalars_and_collections()
    {
        var options = new EquivalencyOptions<EqPerson>(EquivalencyOptions.Default);
        Assert.Throws<ArgumentException>(() => options.ComparingByMembers<string>());
        Assert.Throws<ArgumentException>(() => options.ComparingByMembers<List<int>>());
        Assert.Throws<ArgumentException>(() => options.ComparingByMembers<int>());
    }

    public class CyNode { public string Name = ""; public CyNode? Parent; public CyNode? Child; }

    // Value is read before Bad, and it throws only on the subject side of a pair whose subject is bad.
    public class Flaky { public bool Bad; public int Value => Bad ? throw new InvalidOperationException("nope") : 1; }

    public class NineWide { public object? A, B, C, D, E, F, G, H, I; public string? Z; }

    private static CyNode Family(string name = "x")
    {
        var parent = new CyNode { Name = name };
        parent.Child = new CyNode { Name = "c", Parent = parent };
        return parent;
    }

    [Fact]
    public void NotBeEquivalentTo_does_not_pass_on_a_cyclic_reference()
    {
        var xs = new[] { Family() };
        Assert.Equal(
            "Expected xs not to be equivalent to [CyNode { Name = \"x\", Parent = null, Child = CyNode { Name = \"c\", Parent = <cycle CyNode>, Child = null } }], but the two could not be compared to the end: [0].Child.Parent is a cyclic reference.",
            Message(() => xs.Should().NotBeEquivalentTo(new[] { Family() })));
    }

    [Fact]
    public void NotBeEquivalentTo_does_not_pass_on_the_depth_limit()
    {
        var xs = new[] { Chain(15) };
        Assert.EndsWith(
            ", but the two could not be compared to the end: [0].Next.Next.Next.Next.Next.Next.Next.Next.Next.Next is nested deeper than 10 levels.",
            Message(() => xs.Should().NotBeEquivalentTo(new[] { Chain(15) })));
    }

    [Fact]
    public void NotBeEquivalentTo_does_not_pass_on_a_member_that_threw()
    {
        var xs = new[] { new ThrowingGetter() };
        Assert.Equal(
            "Expected xs not to be equivalent to [ThrowingGetter { Value = <threw InvalidOperationException> }], but the two could not be compared to the end: [0].Value threw InvalidOperationException: nope.",
            Message(() => xs.Should().NotBeEquivalentTo(new[] { new ThrowingGetter() })));
    }

    [Fact]
    public void NotBeEquivalentTo_still_passes_when_a_difference_is_found_before_the_cycle()
    {
        new[] { Family("x") }.Should().NotBeEquivalentTo(new[] { Family("y") });
        new[] { Family("x") }.Should().NotContainEquivalentOf(Family("y"));
    }

    [Fact]
    public void NotBeEquivalentTo_with_cycles_ignored_reports_equal_cyclic_graphs_as_equivalent()
    {
        var xs = new[] { Family() };
        Assert.EndsWith(", but it was.", Message(() => xs.Should().NotBeEquivalentTo(new[] { Family() }, o => o.IgnoringCyclicReferences())));
    }

    [Fact]
    public void NotBeEquivalentTo_reports_equivalent_when_every_item_found_a_match_it_could_walk()
    {
        // The good expectation meets the bad subject first and its getter throws. Both items then match the other one in full.
        var xs = new[] { new Flaky { Bad = true }, new Flaky() };
        Assert.EndsWith(", but it was.", Message(() => xs.Should().NotBeEquivalentTo(new object[] { new Flaky(), new { Bad = true } })));
    }

    [Fact]
    public void NotContainEquivalentOf_does_not_pass_on_a_cyclic_reference()
    {
        var xs = new[] { new CyNode { Name = "other" }, Family() };
        Assert.Equal(
            "Expected xs not to contain an item equivalent to CyNode { Name = \"x\", Parent = null, Child = CyNode { Name = \"c\", Parent = <cycle CyNode>, Child = null } }, but the item at index 1 could not be compared to the end: Child.Parent is a cyclic reference.",
            Message(() => xs.Should().NotContainEquivalentOf(Family())));
    }

    [Fact]
    public void NotContainEquivalentOf_does_not_pass_on_the_depth_limit_or_a_member_that_threw()
    {
        var chains = new[] { Chain(15) };
        Assert.EndsWith(
            ", but the item at index 0 could not be compared to the end: Next.Next.Next.Next.Next.Next.Next.Next.Next.Next.Next is nested deeper than 10 levels.",
            Message(() => chains.Should().NotContainEquivalentOf(Chain(15))));
        var throwers = new[] { new ThrowingGetter() };
        Assert.EndsWith(
            ", but the item at index 0 could not be compared to the end: Value threw InvalidOperationException: nope.",
            Message(() => throwers.Should().NotContainEquivalentOf(new ThrowingGetter())));
    }

    [Fact]
    public void NotContainEquivalentOf_names_an_equivalent_item_before_one_it_could_not_compare()
    {
        var xs = new[] { new Flaky { Bad = true }, new Flaky() };
        Assert.EndsWith(", but found one at index 1.", Message(() => xs.Should().NotContainEquivalentOf(new Flaky())));
    }

    // Parent and Child are read before Name, so the cycle is met before the member that differs.
    public class BackFirst { public BackFirst? Parent; public BackFirst? Child; public string Name = ""; }

    private static BackFirst BackFirstFamily(string name)
    {
        var parent = new BackFirst { Name = name };
        parent.Child = new BackFirst { Name = "c", Parent = parent };
        return parent;
    }

    [Fact]
    public void NotBeEquivalentTo_passes_when_a_difference_follows_a_cyclic_reference()
    {
        new[] { BackFirstFamily("x") }.Should().NotBeEquivalentTo(new[] { BackFirstFamily("y") });
    }

    [Fact]
    public void NotContainEquivalentOf_passes_when_a_difference_follows_a_cyclic_reference()
    {
        new[] { BackFirstFamily("x") }.Should().NotContainEquivalentOf(BackFirstFamily("y"));
    }

    [Fact]
    public void NotBeEquivalentTo_does_not_pass_on_a_cyclic_reference_declared_before_every_other_member()
    {
        var xs = new[] { BackFirstFamily("x") };
        Assert.EndsWith(
            ", but the two could not be compared to the end: [0].Child.Parent is a cyclic reference.",
            Message(() => xs.Should().NotBeEquivalentTo(new[] { BackFirstFamily("x") })));
    }

    // P throws when the object is the subject and Bad is set. Bad is internal, so only P tells it apart.
    public class Thrower
    {
        public string Name = "";
        internal bool Bad;
        public string P => Bad ? throw new InvalidOperationException("boom") : Name;
    }

    public class ThrowersThenTail { public List<Thrower> Items = []; public string Tail = ""; }

    public class TailThenThrowers { public string Tail = ""; public List<Thrower> Items = []; }

    private static Thrower[] OneBadOneGood() => [new Thrower { Name = "a", Bad = true }, new Thrower { Name = "a" }];

    [Fact]
    public void NotBeEquivalentTo_and_NotContainEquivalentOf_pass_when_an_item_that_could_not_be_compared_is_followed_by_a_plain_difference()
    {
        // No item of the subject list is known to match the second expected one, but the first could not be compared to the end.
        // The difference in Tail does not depend on that.
        var subject = new ThrowersThenTail { Items = [.. OneBadOneGood()], Tail = "q" };
        var expected = new ThrowersThenTail { Items = [new Thrower { Name = "a" }, new Thrower { Name = "a" }], Tail = "r" };
        new[] { subject }.Should().NotBeEquivalentTo(new[] { expected });
        new[] { subject }.Should().NotContainEquivalentOf(expected);
    }

    [Fact]
    public void NotBeEquivalentTo_passes_with_a_cut_item_and_a_differing_item_in_either_order()
    {
        new[] { BackFirstFamily("x"), new BackFirst { Name = "a" } }.Should()
            .NotBeEquivalentTo(new[] { BackFirstFamily("x"), new BackFirst { Name = "b" } });
        new[] { new BackFirst { Name = "a" }, BackFirstFamily("x") }.Should()
            .NotBeEquivalentTo(new[] { new BackFirst { Name = "b" }, BackFirstFamily("x") });
    }

    [Fact]
    public void NotBeEquivalentTo_passes_with_a_cut_list_and_a_differing_member_in_either_order()
    {
        var tailFirstCut = new TailThenThrowers { Tail = "q", Items = [.. OneBadOneGood()] };
        var tailFirstOther = new TailThenThrowers { Tail = "r", Items = [new Thrower { Name = "a" }, new Thrower { Name = "a" }] };
        new[] { tailFirstCut }.Should().NotBeEquivalentTo(new[] { tailFirstOther });
    }

    [Fact]
    public void NotBeEquivalentTo_does_not_hold_one_items_cut_against_the_next_item()
    {
        // The first expected item is compared with the bad subject first, which is cut short, and then matches the good one.
        // The second expected item has no match, and that is a plain difference.
        var subject = new[] { new Thrower { Name = "a", Bad = true }, new Thrower { Name = "a" } };
        var expected = new[] { new Thrower { Name = "a" }, new Thrower { Name = "z" } };
        subject.Should().NotBeEquivalentTo(expected);
    }

    [Fact]
    public void NotBeEquivalentTo_still_fails_when_the_only_cut_item_has_no_match_and_nothing_else_differs()
    {
        var subject = new ThrowersThenTail { Items = [.. OneBadOneGood()], Tail = "q" };
        var expected = new ThrowersThenTail { Items = [new Thrower { Name = "a" }, new Thrower { Name = "a" }], Tail = "q" };
        var xs = new[] { subject };
        Assert.EndsWith(
            ", but the two could not be compared to the end: [0].Items[1].P threw InvalidOperationException: boom.",
            Message(() => xs.Should().NotBeEquivalentTo(new[] { expected })));
    }

    public class CyKid { public string Name = ""; public List<CyKid> Kids = []; public CyKid? Back; }

    // Every node holds the same child nine times, so the graph is 9^levels paths wide, and the bottom node points back at the top.
    private static CyKid CyKids(string leaf, int levels)
    {
        var deepest = new CyKid { Name = leaf };
        var node = deepest;
        for (var i = 0; i < levels; i++)
        {
            var parent = new CyKid { Name = "n" };
            for (var k = 0; k < 9; k++)
            {
                parent.Kids.Add(node);
            }

            node = parent;
        }

        deepest.Back = node;
        return node;
    }

    [Fact]
    public void Negative_assertions_on_a_shared_cyclic_list_graph_take_linear_time()
    {
        // Each pair that was cut short has to be settled like any other, or every path to it is walked again: about 13 s at 4 levels.
        var sw = Stopwatch.StartNew();
        var same = new[] { CyKids("x", 4) };
        Assert.EndsWith(
            ", but the two could not be compared to the end: [0].Kids[0].Kids[0].Kids[0].Kids[0].Back is a cyclic reference.",
            Message(() => same.Should().NotBeEquivalentTo(new[] { CyKids("x", 4) })));
        Assert.EndsWith(
            ", but the item at index 0 could not be compared to the end: Kids[0].Kids[0].Kids[0].Kids[0].Back is a cyclic reference.",
            Message(() => same.Should().NotContainEquivalentOf(CyKids("x", 4))));
        same.Should().NotBeEquivalentTo(new[] { CyKids("y", 4) });
        same.Should().NotContainEquivalentOf(CyKids("y", 4));
        Assert.True(sw.ElapsedMilliseconds < 5_000);
    }

    public sealed class SelfCell
    {
        private readonly string _name;
        private readonly ReadCount? _reads;

        public SelfCell(string name, ReadCount? reads = null)
        {
            _name = name;
            _reads = reads;
            Self = this;
        }

        public string Name
        {
            get
            {
                if (_reads is not null)
                {
                    _reads.Reads++;
                }

                return _name;
            }
        }

        public SelfCell? Self;
    }

    // Both expected items can only match the subject's "a", which is cut short by its cycle. "z" matches neither,
    // so the lists differ whatever "a" turns out to be.
    [Fact]
    public void NotBeEquivalentTo_passes_when_a_subject_item_matches_no_expected_item_and_the_others_were_cut_short()
    {
        new[] { new SelfCell("a"), new SelfCell("z") }.Should().NotBeEquivalentTo(new[] { new SelfCell("a"), new SelfCell("a") });
        new[] { new SelfCell("z"), new SelfCell("a") }.Should().NotBeEquivalentTo(new[] { new SelfCell("a"), new SelfCell("a") });
        var xs = new[] { new SelfCell("a"), new SelfCell("z") };
        Assert.EndsWith(
            ", but the two could not be compared to the end: [0].Self is a cyclic reference.",
            Message(() => xs.Should().NotBeEquivalentTo(new[] { new SelfCell("z"), new SelfCell("a") })));
    }

    // Once one item was cut short the list can no longer be equivalent, so each later item stops at the first pair it
    // may match. Trying every item against every other read Name about 2 million times for 1,000 items.
    [Fact]
    public void NotBeEquivalentTo_on_identical_self_cyclic_items_reads_each_item_a_few_times()
    {
        var reads = new ReadCount();
        SelfCell[] Cells() => Enumerable.Range(0, 1_000).Select(_ => new SelfCell("x", reads)).ToArray();
        var xs = Cells();
        var expected = Cells();
        var msg = Bounded(() => Message(() => xs.Should().NotBeEquivalentTo(expected)));
        Assert.EndsWith(", but the two could not be compared to the end: [0].Self is a cyclic reference.", msg);
        Assert.InRange(reads.Reads, 1, 10_000);
    }

    public class Reach { public string Name = ""; public Reach? Next; public Reach? Other; }

    // P is met first at the end of a long Next chain, where the depth limit cuts it short, and then right under the
    // root through Other, where the leaf that differs is in reach. A cut found deep says nothing about a shallower visit.
    [Fact]
    public void Pair_cut_by_the_depth_limit_deep_down_is_walked_again_where_it_is_shallower()
    {
        static Reach Build(string leaf)
        {
            var q = new Reach { Name = leaf };
            for (var i = 0; i < 3; i++)
            {
                q = new Reach { Name = "q", Next = q };
            }

            var p = new Reach { Name = "P", Next = q };
            var tail = p;
            for (var i = 0; i < 5; i++)
            {
                tail = new Reach { Name = "c", Next = tail };
            }

            return new Reach { Name = "R", Next = tail, Other = p };
        }

        new[] { Build("a") }.Should().NotBeEquivalentTo(new[] { Build("b") });
        new[] { Build("a") }.Should().NotBeEquivalentTo(new[] { Build("b") }, o => o.WithStrictOrdering());
        new[] { Build("a") }.Should().NotContainEquivalentOf(Build("b"));
    }

    public sealed class CutBelow
    {
        private readonly ReadCount? _reads;

        public CutBelow(ReadCount? reads = null) => _reads = reads;

        public int V
        {
            get
            {
                if (_reads is not null)
                {
                    _reads.Reads++;
                }

                return 1;
            }
        }

        public CutBelow? First;
        public CutBelow? Second;
        public CutBelow? Loop;
        public object? Tail;
    }

    // P holds a cycle, so it is cut short where it is first met, right under the root. Met again three levels further
    // down, it can only be cut sooner, so it is not walked again. Tail differs and is read last, as it is not declared
    // as a scalar.
    [Fact]
    public void Pair_cut_short_is_not_walked_again_where_it_is_deeper()
    {
        var reads = new ReadCount();
        CutBelow Build(string tail)
        {
            var p = new CutBelow(reads);
            p.Loop = p;
            var chain = new CutBelow { Second = new CutBelow { Second = new CutBelow { Second = p } } };
            return new CutBelow { First = p, Second = chain, Tail = tail };
        }

        new[] { Build("a") }.Should().NotBeEquivalentTo(new[] { Build("b") }, o => o.WithStrictOrdering());
        Assert.Equal(2, reads.Reads);
    }

    public sealed class Member
    {
        private readonly ReadCount _reads;
        private readonly string _name;

        public Member(string name, ReadCount reads)
        {
            _name = name;
            _reads = reads;
        }

        public string Name
        {
            get
            {
                _reads.Reads++;
                return _name;
            }
        }

        public Team? Owner;
        public int Id;
    }

    public sealed class Team { public List<Member> Members = []; public Team? Up; }

    // Every item holds the same cyclic team, whose list holds every item, and the Id that tells them apart is read after
    // the team. Each item was compared on its own and walked the whole team again: 1,000,999 reads of Name for 500.
    [Fact]
    public void NotContainEquivalentOf_walks_a_shared_cyclic_owner_once_for_all_items()
    {
        const int n = 500;
        var reads = new ReadCount();
        Member[] Members()
        {
            var team = new Team();
            team.Up = team;
            for (var i = 0; i < n; i++)
            {
                team.Members.Add(new Member("n", reads) { Owner = team, Id = i });
            }

            return [.. team.Members];
        }

        var xs = Members();
        var other = Members();
        var msg = Bounded(() => Message(() => xs.Should().NotContainEquivalentOf(other[^1])));
        Assert.EndsWith($", but the item at index {n - 1} could not be compared to the end: Owner.Members[0].Owner is a cyclic reference.", msg);
        Assert.InRange(reads.Reads, 1, 10 * n);
    }

    [Fact]
    public void Difference_count_stops_at_the_cap_and_the_assertion_still_fails()
    {
        // Nine members hold the same child for ten levels, so the one differing leaf is counted 9^10 times,
        // more than an int holds. The root member read after that used to wrap the count below zero.
        static NineWide Nine(int leaf, string root)
        {
            object node = new NineWide { A = leaf };
            for (var i = 0; i < 10; i++)
            {
                node = new NineWide { A = node, B = node, C = node, D = node, E = node, F = node, G = node, H = node, I = node };
            }

            var top = (NineWide)node;
            top.Z = root;
            return top;
        }

        var subject = Nine(1, "left");
        var message = Message(() => subject.Should().BeEquivalentTo(Nine(2, "right")));
        Assert.StartsWith("Expected subject to be equivalent to the expected NineWide, but:\n  A.A.A.A.A.A.A.A.A.A.A was 1, expected 2.", message);
        Assert.EndsWith("\n  ... and 2147483637 more differences", message);
    }

    [Fact]
    public void Equal_pairs_are_still_settled_after_the_difference_count_hits_the_cap()
    {
        // The first member hits the cap. The second is a large graph that is equal, and it must still be
        // settled pair by pair. Walking it again for every path is 9^8 visits, about half a minute.
        static NineWide Nine(int leaf, int levels)
        {
            object node = new NineWide { A = leaf };
            for (var i = 0; i < levels; i++)
            {
                node = new NineWide { A = node, B = node, C = node, D = node, E = node, F = node, G = node, H = node, I = node };
            }

            return (NineWide)node;
        }

        var subject = new FanTail { First = Nine(1, 10), Last = Nine(5, 8) };
        var expected = new FanTail { First = Nine(2, 10), Last = Nine(5, 8) };
        var sw = Stopwatch.StartNew();
        var message = Message(() => subject.Should().BeEquivalentTo(expected));
        Assert.True(sw.ElapsedMilliseconds < 10_000);
        Assert.Contains("First.A", message);
        Assert.DoesNotContain("Last", message);
    }

    public class FanTail { public object? First; public object? Last; }
    public sealed class CountedLeaf
    {
        private readonly ReadCount _reads;
        private readonly int _value;

        public CountedLeaf(int value, ReadCount reads)
        {
            _value = value;
            _reads = reads;
        }

        public int Value { get { _reads.Reads++; return _value; } }
    }

    // Counts how often the engine copies the items out, like CountedItems, for items that are collections themselves.
    public sealed class CountedList : ICollection
    {
        private readonly object[] _items;
        private readonly ReadCount _copies;

        public CountedList(object[] items, ReadCount copies)
        {
            _items = items;
            _copies = copies;
        }

        public int Count => _items.Length;
        public bool IsSynchronized => false;
        public object SyncRoot => this;

        public void CopyTo(Array array, int index)
        {
            _copies.Reads++;
            _items.CopyTo(array, index);
        }

        public IEnumerator GetEnumerator() => _items.GetEnumerator();
    }

    public sealed class ListAndMember
    {
        public object[]? Items { get; set; }
        public object? Child { get; set; }
    }

    // Each level is an array that holds the level below 8 times.
    private static object SharedNest(object leaf, int levels)
    {
        var current = leaf;
        for (var i = 0; i < levels; i++)
        {
            var next = new object[8];
            Array.Fill(next, current);
            current = next;
        }

        return current;
    }

    // Each expected item is tried in place and then against all 8 items, 9 probes of the same pair for a level.
    // A probe that failed was not remembered, so 5 levels read the leaf 944,784 times. Now it is 18.
    [Fact]
    public void Shared_nested_collections_that_differ_are_walked_once_for_each_level()
    {
        var reads = new ReadCount();
        var left = SharedNest(new CountedLeaf(1, reads), 5);
        var right = SharedNest(new CountedLeaf(2, reads), 5);
        var msg = Bounded(() => Message(() => left.Should().BeEquivalentTo(right)));
        Assert.StartsWith("Expected left to be equivalent to the expected Object[], but:\n  [0] expected [[[[...], ", msg);
        Assert.InRange(reads.Reads, 2, 30);
    }

    [Fact]
    public void Shared_nested_collections_that_differ_are_walked_once_for_each_level_with_cycles_ignored()
    {
        var reads = new ReadCount();
        var left = SharedNest(new CountedLeaf(1, reads), 5);
        var right = SharedNest(new CountedLeaf(2, reads), 5);
        var msg = Bounded(() => Message(() => left.Should().BeEquivalentTo(right, o => o.IgnoringCyclicReferences())));
        Assert.StartsWith("Expected left to be equivalent to the expected Object[], but:\n  [0] expected [[[[...], ", msg);
        Assert.InRange(reads.Reads, 2, 30);
    }

    public sealed class ProbeNode
    {
        public int V { get; set; }
        public object? A { get; set; }
        public object? B { get; set; }
        public object?[]? L { get; set; }
    }

    // root.A = [p] probes p first: p.B is q, q.V differs, so p fails. root.B = q then lists q, and q.L = [p] probes
    // p again with q above it. That reference back to q is ignored, so p matches there. The difference found the
    // first time does not hold under another stack, and was reported as "B.L[0] ... was not found".
    [Fact]
    public void Pair_found_different_is_not_reused_under_another_stack_when_cycles_are_ignored()
    {
        static ProbeNode Build(int qv)
        {
            var q = new ProbeNode { V = qv };
            var p = new ProbeNode { A = Enumerable.Range(0, 16).ToArray(), B = q };
            q.L = [p];
            return new ProbeNode { A = new object[] { p }, B = q };
        }

        var subject = Build(1);
        var msg = Message(() => subject.Should().BeEquivalentTo(Build(2), o => o.IgnoringCyclicReferences()));
        Assert.EndsWith("was not found.\n  B.V was 1, expected 2.", msg);
        Assert.DoesNotContain("B.L[0]", msg);
    }

    // p against q is probed at depth 2 and fails: { Deep = d2 } takes the first item, so { Key = 1 } finds no match.
    // At depth 3 the depth limit stops the first item, { Deep = d2 } takes the second through the same d2, and the
    // two lists match. The difference found at depth 2 was reused at depth 3, so item [1] was reported missing.
    [Fact]
    public void Pair_found_different_at_one_depth_can_match_at_another()
    {
        var d1 = Enumerable.Repeat<object>(1, 16).ToArray();
        var d2 = Enumerable.Repeat<object>(1, 16).ToArray();
        object[] p = [new { Deep = d1, Key = 1 }, new { Deep = d2, Key = 2 }];
        object[] q = [new { Deep = d2 }, new { Key = 1 }];
        object[] subject = [new { A = p, B = new object[] { p } }, new { A = q }];
        object[] expected = [new { A = q }, new { B = new object[] { q } }];

        subject.Should().BeEquivalentTo(expected, o => o.WithMaxDepth(4));
    }

    // The same nest sits under a member, where it is walked to list its differences, and in a list, where it is probed.
    // 5 levels read the leaf 1,062,866 times before, 218 now.
    [Fact]
    public void Shared_nest_held_by_a_member_and_a_list_is_not_walked_again_for_every_item()
    {
        var reads = new ReadCount();
        object Build(int leaf)
        {
            object current = new CountedLeaf(leaf, reads);
            for (var i = 0; i < 5; i++)
            {
                var items = new object[8];
                Array.Fill(items, current);
                current = new ListAndMember { Items = items, Child = current };
            }

            return current;
        }

        var left = Build(1);
        var right = Build(2);
        var msg = Bounded(() => Message(() => left.Should().BeEquivalentTo(right)));
        Assert.StartsWith("Expected left to be equivalent to the expected ListAndMember, but:\n  Items[0] expected ListAndMember { Items = [", msg);
        Assert.EndsWith("\n  ... and 31 more differences", msg);
        Assert.InRange(reads.Reads, 2, 400);
    }

    // The nest is equal where it fits and is cut by the depth limit two levels further down. The pairs already known
    // equal are also recorded as different from that depth on. 5 levels copied the lists 118,106 times before, 36 now.
    [Fact]
    public void Shared_nested_collections_cut_by_the_depth_limit_are_walked_once_for_each_level()
    {
        var copies = new ReadCount();
        object Build()
        {
            object nest = new[] { 1 };
            for (var i = 0; i < 5; i++)
            {
                var items = new object[8];
                Array.Fill(items, nest);
                nest = new CountedList(items, copies);
            }

            return new object[] { nest, new object[] { new object[] { nest } } };
        }

        var left = Build();
        var right = Build();
        var msg = Bounded(() => Message(() => left.Should().BeEquivalentTo(right, o => o.WithMaxDepth(7))));
        Assert.Equal("Expected left to be equivalent to the expected Object[], but:\n  [1] expected [[[[...], [...], [...], [...], [...], [...], [...], [...]]]] was not found.", msg);
        Assert.InRange(copies.Reads, 2, 60);
    }

    // The deep copy is probed first and fails on the depth limit. That must not stop the same pair from matching
    // at the top, where it fits.
    [Fact]
    public void Pair_that_differs_only_past_the_depth_limit_still_matches_where_it_fits()
    {
        static object Deep(object nest) => new object[] { new object[] { new object[] { new object[] { nest } } } };
        var nest = SharedNest(new[] { 1 }, 7);
        var other = SharedNest(new[] { 1 }, 7);
        var left = new object[] { nest, Deep(nest) };
        var right = new object[] { Deep(other), other };
        var msg = Bounded(() => Message(() => left.Should().BeEquivalentTo(right)));
        Assert.Equal("Expected left to be equivalent to the expected Object[], but:\n  [0] expected [[[[...]]]] was not found.", msg);
    }

    public class HiddenBase
    {
        public object? Id { get; set; }
        public int Code;
    }

    public class HiddenDerived : HiddenBase
    {
        public new int Id { get; set; }
        public new string Code = "";
    }

    private static HiddenDerived Hiding(int id, object baseId, string code = "c", int baseCode = 5)
    {
        var derived = new HiddenDerived { Id = id, Code = code };
        HiddenBase hidden = derived;
        hidden.Id = baseId;
        hidden.Code = baseCode;
        return derived;
    }

    // Reflection lists HiddenBase.Id and HiddenBase.Code as well. Both names were looked up on the subject and gave
    // the derived member, so the derived value was compared with the hidden one: Id was 1, expected "a".
    [Fact]
    public void Member_hidden_with_new_is_not_compared_against_the_member_that_hides_it() =>
        Hiding(1, "a").Should().BeEquivalentTo(Hiding(1, "a"));

    [Fact]
    public void Member_that_hides_another_is_compared_once()
    {
        var subject = Hiding(1, "a");
        Assert.Equal(
            "Expected subject to be equivalent to the expected HiddenDerived, but:\n  Id was 1, expected 2.\n  Code was \"c\", expected \"d\".",
            Message(() => subject.Should().BeEquivalentTo(Hiding(2, "a", "d"))));
    }

    [Fact]
    public void Hidden_base_member_is_left_out_of_the_comparison_and_of_the_message()
    {
        Hiding(1, "a", "c", 5).Should().BeEquivalentTo(Hiding(1, "b", "c", 6));
        Assert.Equal("HiddenDerived { Id = 1, Code = \"c\" }", Formatter.Format(Hiding(1, "a")));
    }

    // Array.CopyTo into an object[] throws RankException for more than one dimension, and BitArray.CopyTo throws
    // ArgumentException. Both were reported as "M threw RankException", which blamed the value under test.
    [Fact]
    public void Equal_arrays_with_two_dimensions_are_equivalent()
    {
        new { M = new int[,] { { 1, 2 }, { 3, 4 } } }.Should().BeEquivalentTo(new { M = new int[,] { { 1, 2 }, { 3, 4 } } });
        object top = new int[,] { { 1, 2 }, { 3, 4 } };
        top.Should().BeEquivalentTo(new int[,] { { 1, 2 }, { 3, 4 } });
    }

    [Fact]
    public void Arrays_with_two_dimensions_that_differ_name_the_item()
    {
        var subject = new { M = new int[,] { { 1, 2 }, { 3, 4 } } };
        Assert.Equal(
            "Expected subject to be equivalent to the expected anonymous type, but:\n  M[3] was 4, expected 5.",
            Message(() => subject.Should().BeEquivalentTo(new { M = new int[,] { { 1, 2 }, { 3, 5 } } }, o => o.WithStrictOrdering())));
        Assert.Equal(
            "Expected subject to be equivalent to the expected anonymous type, but:\n  M[3] expected 5 was not found.",
            Message(() => subject.Should().BeEquivalentTo(new { M = new int[,] { { 1, 2 }, { 3, 5 } } })));
    }

    [Fact]
    public void Arrays_with_the_same_items_and_other_dimensions_are_not_equivalent()
    {
        var subject = new { M = new int[,] { { 1, 2 }, { 3, 4 } } };
        Assert.Equal(
            "Expected subject to be equivalent to the expected anonymous type, but:\n  M is an array of 2 by 2, expected an array of 1 by 4.",
            Message(() => subject.Should().BeEquivalentTo(new { M = new int[,] { { 1, 2, 3, 4 } } })));
        var flat = new { M = new[] { 1, 2, 3, 4 } };
        Assert.Equal(
            "Expected flat to be equivalent to the expected anonymous type, but:\n  M is an array of 4, expected an array of 2 by 2.",
            Message(() => flat.Should().BeEquivalentTo(new { M = new int[,] { { 1, 2 }, { 3, 4 } } })));
        var list = new { M = new List<int> { 1, 2, 3, 4 } };
        Assert.Equal(
            "Expected list to be equivalent to the expected anonymous type, but:\n  M is not an array, expected an array of 2 by 2.",
            Message(() => list.Should().BeEquivalentTo(new { M = new int[,] { { 1, 2 }, { 3, 4 } } })));
    }

    [Fact]
    public void BitArray_values_are_compared_item_by_item()
    {
        var subject = new { Bits = new BitArray(new[] { true, false }) };
        subject.Should().BeEquivalentTo(new { Bits = new BitArray(new[] { true, false }) });
        Assert.Equal(
            "Expected subject to be equivalent to the expected anonymous type, but:\n  Bits[1] was false, expected true.",
            Message(() => subject.Should().BeEquivalentTo(new { Bits = new BitArray(new[] { true, true }) }, o => o.WithStrictOrdering())));
    }

    private static Dictionary<string, int> IgnoreCaseKeys(params string[] keys)
    {
        var dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys)
        {
            dictionary[key] = 1;
        }

        return dictionary;
    }

    // The subject answers "a" and "A" with one entry, so both expected keys are found and the counts agree, 2 and 2.
    [Fact]
    public void Dictionary_key_that_no_expected_key_asked_for_is_reported_when_the_subject_folds_two_expected_keys()
    {
        var expected = new Dictionary<string, int> { ["a"] = 1, ["A"] = 1 };
        var subject = IgnoreCaseKeys("a", "b");
        Assert.Equal(
            "Expected subject to be equivalent to the expected Dictionary<String, Int32>, but:\n  has unexpected key \"b\".",
            Message(() => subject.Should().BeEquivalentTo(expected)));
        var nested = new { D = subject };
        Assert.Equal(
            "Expected nested to be equivalent to the expected anonymous type, but:\n  D has unexpected key \"b\".",
            Message(() => nested.Should().BeEquivalentTo(new { D = expected })));
        var sorted = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 1 };
        Assert.Throws<VouchException>(() => sorted.Should().BeEquivalentTo(expected));
        var immutable = System.Collections.Immutable.ImmutableDictionary.CreateRange(StringComparer.OrdinalIgnoreCase, subject);
        Assert.Throws<VouchException>(() => immutable.Should().BeEquivalentTo(expected));
    }

    // One expected key for each subject key, in another case. The subject's comparer is read, so this stays equivalent.
    [Fact]
    public void Dictionary_keys_in_another_case_are_still_found_through_the_subject_comparer()
    {
        var expected = new Dictionary<string, int> { ["A"] = 1, ["B"] = 1 };
        IgnoreCaseKeys("a", "b").Should().BeEquivalentTo(expected);
        new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 1 }.Should().BeEquivalentTo(expected);
        System.Collections.Immutable.ImmutableDictionary.CreateRange(StringComparer.OrdinalIgnoreCase, IgnoreCaseKeys("a", "b")).Should().BeEquivalentTo(expected);
    }

    // A ReadOnlyDictionary hides the comparer of the dictionary it wraps, so a key that the expectation does not
    // hold as written is reported.
    [Fact]
    public void Dictionary_that_hides_its_comparer_needs_the_keys_as_written()
    {
        var subject = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(IgnoreCaseKeys("a", "b"));
        subject.Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = 1, ["b"] = 1 });
        Assert.Equal(
            "Expected subject to be equivalent to the expected Dictionary<String, Int32>, but:\n  has unexpected key \"b\".",
            Message(() => subject.Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = 1, ["B"] = 1 })));
    }

    // A key comparer that only implements IEqualityComparer<string> cannot be asked about object keys. The check is skipped, as it was before.
    [Fact]
    public void Dictionary_with_a_generic_only_key_comparer_still_finds_keys_in_another_case()
    {
        var subject = new Dictionary<string, int>(new GenericIgnoreCase()) { ["k1"] = 1 };
        subject.Should().BeEquivalentTo(new Dictionary<string, int> { ["K1"] = 1 });
    }

    private sealed class GenericIgnoreCase : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(string obj) => StringComparer.OrdinalIgnoreCase.GetHashCode(obj);
    }

    // The engine asks whether a type overrides Equals(object). A generic Equals<T>(object) beside the override made
    // that lookup throw AmbiguousMatchException out of BeEquivalentTo. The same went for a record struct with a
    // generic PrintMembers<T>(StringBuilder).
    [Fact]
    public void Type_with_a_generic_Equals_beside_its_override_is_compared_with_the_override()
    {
        new FormatterTests.EqualsAndGenericEquals { V = 1 }.Should().BeEquivalentTo(new FormatterTests.EqualsAndGenericEquals { V = 1 });
        var subject = new FormatterTests.EqualsAndGenericEquals { V = 1 };
        Assert.Equal(
            "Expected subject to be equivalent to the expected EqualsAndGenericEquals, but:\n  was EqualsAndGenericEquals { V = 1 }, expected EqualsAndGenericEquals { V = 2 }.",
            Message(() => subject.Should().BeEquivalentTo(new FormatterTests.EqualsAndGenericEquals { V = 2 })));
    }

    [Fact]
    public void Record_struct_with_a_generic_PrintMembers_is_compared_by_members()
    {
        new FormatterTests.RecordStructWithGenericPrintMembers(1).Should().BeEquivalentTo(new FormatterTests.RecordStructWithGenericPrintMembers(1));
        Assert.Throws<VouchException>(() => new FormatterTests.RecordStructWithGenericPrintMembers(1).Should().BeEquivalentTo(new FormatterTests.RecordStructWithGenericPrintMembers(2)));
    }

    public class NineMembers
    {
        public NineMembers? A { get; set; }
        public NineMembers? B { get; set; }
        public NineMembers? C { get; set; }
        public NineMembers? D { get; set; }
        public NineMembers? E { get; set; }
        public NineMembers? F { get; set; }
        public NineMembers? G { get; set; }
        public NineMembers? H { get; set; }
        public NineMembers? I { get; set; }
        public int Leaf { get; set; }
        public int Tail { get; set; }
    }

    private static NineMembers NineMembersTower(int leaf, int tail)
    {
        var node = new NineMembers { Leaf = leaf };
        for (var level = 0; level < 10; level++)
        {
            node = new NineMembers { A = node, B = node, C = node, D = node, E = node, F = node, G = node, H = node, I = node };
        }

        node.Tail = tail;
        return node;
    }

    // Nine members that hold the same child, ten levels deep, count one differing leaf 3,486,784,401 times. The count
    // stopped at int.MaxValue, the next difference (Tail, read after the nine members) wrapped it below zero, and the
    // assertion passed.
    [Fact]
    public void A_difference_after_more_than_int_MaxValue_differences_still_fails()
    {
        var ex = Assert.Throws<VouchException>(() => NineMembersTower(1, 1).Should().BeEquivalentTo(NineMembersTower(2, 2)));
        Assert.Contains("more differences", ex.Message);
    }
}
