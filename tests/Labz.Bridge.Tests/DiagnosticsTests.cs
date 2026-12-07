using static Labz.Bridge.Tests.EditorBridgeTests;

namespace Labz.Bridge.Tests;

public sealed class DiagnosticsTests
{
    [Fact]
    public void Latency_is_summarized_in_the_core_with_display_strings()
    {
        // 1..100 ms: avg 50.5, p50 50, p95 95, max 100, 49 of 100 under 50 ms.
        var samples = string.Join(", ", Enumerable.Range(1, 100));

        var reply = BridgeAssert.Event(Assert.Single(new BridgeDispatcher().Handle(Command("summarizeDiagnostics", $$"""{ "kind": "latency", "samplesMs": [{{samples}}] }"""))), MessageTypes.DiagnosticsSummary);

        var items = reply["payload"]!["items"]!.AsArray().ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!["display"]!.GetValue<string>());
        Assert.Equal("latency", reply["payload"]!["kind"]!.GetValue<string>());
        Assert.Equal("100", items["count"]);
        Assert.Equal("50,5 ms", items["average"]);
        Assert.Equal("50 ms", items["p50"]);
        Assert.Equal("95 ms", items["p95"]);
        Assert.Equal("100 ms", items["max"]);
        Assert.Equal("49 %", items["under50"]);
    }

    [Fact]
    public void Frames_are_summarized_as_fps()
    {
        // 95 frames of 16 ms and 5 of 50 ms: 100 frames in 1770 ms.
        var samples = string.Join(", ", Enumerable.Repeat("16", 95).Concat(Enumerable.Repeat("50", 5)));

        var reply = BridgeAssert.Event(Assert.Single(new BridgeDispatcher().Handle(Command("summarizeDiagnostics", $$"""{ "kind": "frames", "samplesMs": [{{samples}}] }"""))), MessageTypes.DiagnosticsSummary);

        var items = reply["payload"]!["items"]!.AsArray().ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!);
        Assert.Equal("Média", items["averageFps"]!["label"]!.GetValue<string>());
        Assert.Equal("56,5 fps", items["averageFps"]!["display"]!.GetValue<string>());
        Assert.Equal("62,5 fps", items["p5Fps"]!["display"]!.GetValue<string>());
        Assert.Equal("95 %", items["atLeast30"]!["display"]!.GetValue<string>());
        Assert.Equal("50 ms", items["worstFrame"]!["display"]!.GetValue<string>());
    }

    [Fact]
    public void No_samples_show_dashes()
    {
        var reply = BridgeAssert.Event(Assert.Single(new BridgeDispatcher().Handle(Command("summarizeDiagnostics", """{ "kind": "latency", "samplesMs": [] }"""))), MessageTypes.DiagnosticsSummary);

        Assert.All(reply["payload"]!["items"]!.AsArray().Skip(1), item => Assert.Equal("—", item!["display"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData(50, 5)]
    [InlineData(95, 10)]
    [InlineData(100, 10)]
    [InlineData(1, 1)]
    public void Percentiles_use_the_nearest_rank(double percent, double expected) =>
        Assert.Equal(expected, DiagnosticsSummary.Percentile([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], percent));
}
