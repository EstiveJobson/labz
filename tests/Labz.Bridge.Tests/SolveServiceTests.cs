using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Labz.Modules.Circuits;

namespace Labz.Bridge.Tests;

// PR15-P3-5 (b): the two guards that make the newest solve win, each tested on its own.
public sealed class SolveServiceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_new_request_cancels_the_token_of_the_solve_in_flight()
    {
        using var testEnd = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        using var firstCancelled = new ManualResetEventSlim();
        var module = new CircuitsModule();
        var calls = 0;
        var service = new SolveService(_ => { }, TimeSpan.Zero, (model, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                started.Set();
                // Ignores the cancellation for the result, so only the token shows whether it was cancelled.
                if (WaitHandle.WaitAny([token.WaitHandle, testEnd.WaitHandle], TimeSpan.FromHours(1)) == 0)
                {
                    firstCancelled.Set();
                }
            }

            return module.Calculate(model, CancellationToken.None);
        });

        try
        {
            service.Schedule(BridgeDispatcher.LoadRef1(), 1, immediate: true);
            Assert.True(started.Wait(Timeout));
            service.Schedule(BridgeDispatcher.LoadRef1(), 2, immediate: true);

            Assert.True(firstCancelled.Wait(TimeSpan.FromSeconds(1)), "The first solve's token was not cancelled within 1 s.");
            await service.Current.WaitAsync(Timeout);
        }
        finally
        {
            testEnd.Set();
        }
    }

    [Fact]
    public async Task A_result_for_an_older_revision_is_never_published()
    {
        var published = new ConcurrentQueue<JsonNode>();
        using var go = new ManualResetEventSlim();
        var module = new CircuitsModule();
        var service = new SolveService(message => published.Enqueue(JsonNode.Parse(message)!), TimeSpan.Zero, (model, token) =>
        {
            // Holds revision 1 until the test has its task, so the order below is fixed.
            Assert.True(go.Wait(Timeout));
            return module.Calculate(model, token);
        });
        var first = Task.CompletedTask;
        service.AfterSolve = revision =>
        {
            // Revision 2 arrives after revision 1 finished solving, before it is published.
            if (revision == 1)
            {
                service.Schedule(BridgeDispatcher.LoadRef1(), 2, immediate: true);
                first = service.Current;
            }
        };

        service.Schedule(BridgeDispatcher.LoadRef1(), 1, immediate: true);
        var firstRun = service.Current;
        go.Set();
        await firstRun.WaitAsync(Timeout);
        await first.WaitAsync(Timeout);

        var results = published.Where(message => message["type"]!.GetValue<string>() == MessageTypes.SolveResult)
            .Select(message => message["payload"]!["revision"]!.GetValue<long>())
            .Distinct();
        Assert.Equal([2L], results);
        Assert.DoesNotContain(published, message => message["type"]!.GetValue<string>() == MessageTypes.SolveStatus
            && message["payload"]!["revision"]!.GetValue<long>() == 1
            && message["payload"]!["state"]!.GetValue<string>() == "done");
    }
}
