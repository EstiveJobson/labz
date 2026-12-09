using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Project;

namespace Labz.Bridge.Tests;

// PR16-P3-4: the newest simulation request cancels the run in flight, and only it publishes.
public sealed class SimulationServiceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_newer_request_cancels_the_run_in_flight_and_only_it_publishes()
    {
        using var testEnd = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        using var firstCancelled = new ManualResetEventSlim();
        var published = new ConcurrentQueue<JsonNode>();
        var module = new CircuitsModule();
        var service = new SimulationService(
            message => published.Enqueue(JsonNode.Parse(message)!),
            (_, request, _, token) =>
            {
                if (request.Settings.ContainsKey("first"))
                {
                    started.Set();
                    // Ends only when its token is cancelled (or the test is over).
                    if (WaitHandle.WaitAny([token.WaitHandle, testEnd.WaitHandle], TimeSpan.FromHours(1)) == 0)
                    {
                        firstCancelled.Set();
                    }

                    return SimulationOutcome.Without(SimulationStatus.Cancelled, request.Analysis, null, [], []);
                }

                var values = new ResultStore();
                values.Add(new EngineResult("R1.I", 0.0199, KnownUnits.Ampere, "ngspice.op", []));
                return new SimulationOutcome(SimulationStatus.Done, request.Analysis, null, [], null, [], values, []);
            },
            module.Calculate);
        var model = CircuitProjectMapper.Map(BridgeDispatcher.LoadRef1()).Model!;

        try
        {
            service.Schedule(1, 1, model, new SimulationRequest(SimulationAnalysis.Op, new Dictionary<string, string> { ["first"] = "1" }));
            Assert.True(started.Wait(Timeout));
            var clock = Stopwatch.StartNew();
            service.Schedule(2, 1, model, new SimulationRequest(SimulationAnalysis.Op, new Dictionary<string, string>()));

            Assert.True(firstCancelled.Wait(TimeSpan.FromSeconds(1)), "Request 1 was not cancelled within 1 s of request 2.");
            TestContext.Current.TestOutputHelper?.WriteLine($"Request 1 cancelled {clock.ElapsedMilliseconds} ms after request 2.");
            await service.Current.WaitAsync(Timeout);
        }
        finally
        {
            testEnd.Set();
        }

        var results = published.Where(message => message["type"]!.GetValue<string>() == MessageTypes.SimulationResult)
            .Select(message => message["payload"]!["simulationId"]!.GetValue<long>())
            .Distinct();
        Assert.Equal([2L], results);
    }
}
