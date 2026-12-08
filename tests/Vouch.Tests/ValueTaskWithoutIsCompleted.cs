// The formatter picks out ValueTask types by this namespace and the "ValueTask" name prefix.
namespace System.Threading.Tasks;

/// <summary>What a ValueTask&lt;T&gt; looks like to the formatter once trimming removed IsCompleted: only Result is left.</summary>
internal sealed class ValueTaskWithoutIsCompleted
{
    private int _reads;

    public int Result
    {
        get
        {
            _reads++;
            return 7;
        }
    }

    public int Reads() => _reads;
}
