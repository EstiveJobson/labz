using System.Text;
using System.Text.Json;

namespace Labz.Bridge;

/// <summary>
/// Writes an event that may be larger than the 64 KiB message cap. When it fits, it is one message
/// with no <c>part</c>. Otherwise its arrays are spread over parts in order, each part carrying the
/// event's other fields, so every message stays within <see cref="BridgeContract.MaxMessageBytes"/>.
/// The web applies the parts of one revision together, once it has all of them.
/// </summary>
internal static class MessageSplitter
{
    public const int MaxParts = 1000;

    // Room for the envelope fields that change between parts (id, part numbers) and rounding.
    private const int Margin = 256;

    /// <param name="arrays">The event's arrays, in the order <paramref name="build"/> takes them.</param>
    /// <param name="build">Builds the payload of one part, or of the whole event when the part is null.</param>
    public static IReadOnlyList<string> Write<TPayload>(
        string type,
        Func<string> nextId,
        string? replyTo,
        IReadOnlyList<IReadOnlyList<object>> arrays,
        Func<PartView?, IReadOnlyList<object>[], TPayload> build,
        int maxBytes = BridgeContract.MaxMessageBytes)
    {
        var whole = BridgeJson.Write(type, nextId(), replyTo, build(null, [.. arrays]));
        if (Encoding.UTF8.GetByteCount(whole) <= maxBytes)
        {
            return [whole];
        }

        var empty = arrays.Select(_ => (IReadOnlyList<object>)[]).ToArray();
        var baseBytes = Encoding.UTF8.GetByteCount(BridgeJson.Write(type, "core-0000000000000000000", replyTo, build(new PartView(MaxParts, MaxParts), empty)));
        var budget = maxBytes - baseBytes - Margin;

        // Greedy packing in order: a part takes items until the next one would not fit.
        var parts = new List<List<object>[]>();
        var current = NewPart(arrays.Count);
        var used = 0;
        for (var array = 0; array < arrays.Count; array++)
        {
            foreach (var item in arrays[array])
            {
                var size = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(item, item.GetType(), BridgeJson.Options)) + 1;
                if (size > budget)
                {
                    throw new InvalidOperationException($"One {type} item is larger than a whole message.");
                }

                if (used + size > budget)
                {
                    parts.Add(current);
                    current = NewPart(arrays.Count);
                    used = 0;
                }

                current[array].Add(item);
                used += size;
            }
        }

        parts.Add(current);
        if (parts.Count > MaxParts)
        {
            throw new InvalidOperationException($"{type} needs more than {MaxParts} parts.");
        }

        return [.. parts.Select((part, index) => BridgeJson.Write(
            type,
            nextId(),
            replyTo,
            build(new PartView(index, parts.Count), [.. part.Select(items => (IReadOnlyList<object>)items)])))];
    }

    private static List<object>[] NewPart(int arrays) => [.. Enumerable.Range(0, arrays).Select(_ => new List<object>())];
}
