using Vouch;

// Each check makes an assertion fail and compares the message. Under Native AOT these values printed
// <threw NullReferenceException> or a type name with { } before 0.5.0, and only a manual run showed it.
var failures = 0;

Check(
    "pair",
    () => new KeyValuePair<string, int>("k", 1).Should().Be(new KeyValuePair<string, int>("k", 2)),
    "[\"k\"] = 1");
Check("tuple", () => ((object)(1, "a")).Should().BeNull(), "found (1, a).");
Check("task", () => ((object)new TaskCompletionSource<int>().Task).Should().BeNull(), "found Task<Int32> { Status = WaitingForActivation }.");
Check("lazy", () => ((object)new Lazy<int>(() => 1)).Should().BeNull(), "found Lazy<Int32> { IsValueCreated = false }.");
Check("dictionary", () => ((object)new Dictionary<string, int> { ["a"] = 1 }).Should().BeNull(), "found {[\"a\"] = 1}.");

Console.WriteLine(failures == 0 ? "aot smoke: all checks passed" : $"aot smoke: {failures} check(s) failed");
return failures == 0 ? 0 : 1;

void Check(string name, Action act, string expected)
{
    string message;
    try
    {
        act();
        message = "(the assertion passed)";
    }
    catch (VouchException ex)
    {
        message = ex.Message;
    }

    if (message.Contains(expected, StringComparison.Ordinal))
    {
        Console.WriteLine($"ok {name}");
        return;
    }

    failures++;
    Console.WriteLine($"FAIL {name}: expected the message to contain {expected}");
    Console.WriteLine($"  message: {message}");
}
