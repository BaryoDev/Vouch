// Deliberately in the namespace of ValueTask, with a name that starts the same way.
namespace System.Threading.Tasks;

/// <summary>An ordinary type that is not a ValueTask. Nothing may treat it as one because of its name.</summary>
internal sealed class ValueTaskLookalike
{
    public int Id { get; set; }
}
