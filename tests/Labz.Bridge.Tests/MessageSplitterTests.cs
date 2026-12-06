using System.Text;
using System.Text.Json.Nodes;

namespace Labz.Bridge.Tests;

public sealed class MessageSplitterTests
{
    private sealed record Item(string Text);

    private sealed record Payload(PartView? Part, IReadOnlyList<Item> First, IReadOnlyList<Item> Second);

    [Fact]
    public void A_message_that_fits_is_not_split()
    {
        var messages = Write(20, 5, maxBytes: 65536);

        var message = Assert.Single(messages);
        Assert.Null(JsonNode.Parse(message)!["payload"]!["part"]);
    }

    [Fact]
    public void Parts_keep_every_item_in_order_and_stay_under_the_cap()
    {
        var messages = Write(40, 30, maxBytes: 700);

        Assert.True(messages.Count > 2);
        Assert.All(messages, message => Assert.InRange(Encoding.UTF8.GetByteCount(message), 1, 700));
        var payloads = messages.Select(message => JsonNode.Parse(message)!["payload"]!).ToList();
        Assert.Equal(Enumerable.Range(0, messages.Count), payloads.Select(payload => payload["part"]!["index"]!.GetValue<int>()));
        Assert.All(payloads, payload => Assert.Equal(messages.Count, payload["part"]!["count"]!.GetValue<int>()));
        Assert.Equal(Enumerable.Range(0, 40).Select(n => $"a{n}"), payloads.SelectMany(payload => payload["first"]!.AsArray()).Select(item => item!["text"]!.GetValue<string>()));
        Assert.Equal(Enumerable.Range(0, 30).Select(n => $"b{n}"), payloads.SelectMany(payload => payload["second"]!.AsArray()).Select(item => item!["text"]!.GetValue<string>()));
    }

    private static IReadOnlyList<string> Write(int first, int second, int maxBytes)
    {
        var a = Enumerable.Range(0, first).Select(n => new Item($"a{n}")).ToList<object>();
        var b = Enumerable.Range(0, second).Select(n => new Item($"b{n}")).ToList<object>();
        var id = 0;
        return MessageSplitter.Write(
            "stateChanged",
            () => $"core-{++id}",
            "web-1",
            [a, b],
            (part, arrays) => new Payload(part, [.. arrays[0].Cast<Item>()], [.. arrays[1].Cast<Item>()]),
            maxBytes);
    }
}
