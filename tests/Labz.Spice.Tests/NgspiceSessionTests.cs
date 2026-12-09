using System.Diagnostics;

namespace Labz.Spice.Tests;

/// <summary>ngspice keeps global state, so every test that loads it runs in this one serial collection.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NgspiceCollection
{
    public const string Name = "ngspice";
}

[Collection(NgspiceCollection.Name)]
[Trait("Category", "Spice")]
public sealed class NgspiceSessionTests
{
    private static readonly string[] Divider =
    [
        "* divider",
        "V1 in 0 DC 10",
        "R1 in out 1k",
        "R2 out 0 1k",
        ".op",
        ".end",
    ];

    [Fact]
    public void The_dll_loads_from_the_app_folder()
    {
        Assert.True(File.Exists(NgspiceSession.DefaultLibraryPath), NgspiceSession.DefaultLibraryPath);
        Assert.Null(new NgspiceSession().TryLoad());
    }

    [Fact]
    public void An_operating_point_returns_node_voltages_and_branch_currents()
    {
        var run = new NgspiceSession().Run(Divider);

        Assert.Equal(SpiceRunStatus.Done, run.Status);
        Assert.Equal(5.0, run.Vector("out")!.Real[0], 9);
        Assert.Equal(-5e-3, run.Vector("v1#branch")!.Real[0], 9);
    }

    [Fact]
    public void Two_runs_in_a_row_do_not_mix_their_plots()
    {
        var session = new NgspiceSession();
        session.Run(Divider);
        var second = session.Run(["* other", "V1 a 0 DC 3", "R1 a 0 1k", ".op", ".end"]);

        Assert.Equal(SpiceRunStatus.Done, second.Status);
        Assert.Equal(3.0, second.Vector("a")!.Real[0], 9);
        Assert.Null(second.Vector("out"));
    }

    // PR16-P3-3 (G04): each run drops the plots of the one before, so ngspice does not keep them all.
    [Fact]
    public void Runs_in_a_row_do_not_pile_up_plots()
    {
        var session = new NgspiceSession();
        session.Run(Divider);
        var plots = NgspiceSession.PlotNames();
        Assert.NotEmpty(plots);

        session.Run(["* other", "V1 a 0 DC 3", "R1 a 0 1k", ".op", ".end"]);
        session.Run(Divider);

        Assert.Equal(plots.Count, NgspiceSession.PlotNames().Count);
    }

    // PR16-P3-3 (G01): a chatty run keeps exactly 5000 log lines.
    [Fact]
    public void A_chatty_run_keeps_at_most_5000_log_lines()
    {
        // Every diode has its own model with an unknown parameter: three warning lines each.
        var lines = new List<string> { "* chatty", "V1 in 0 DC 1", "R1 in 0 1k" };
        for (var i = 0; i < 2000; i++)
        {
            lines.Add($"D{i} 0 0 M{i}");
            lines.Add($".model M{i} D(IS=1e-14 FOO=1)");
        }

        lines.AddRange([".op", ".end"]);

        var run = new NgspiceSession().Run(lines);

        Assert.Equal(SpiceRunStatus.Done, run.Status);
        Assert.True(run.Warnings.Count > 1700, $"Only {run.Warnings.Count} warnings.");
        Assert.Equal(5000, run.Log.Count);
    }

    // PR16-P3-2: a warning that does not stop the run is kept apart from the errors, and stays in the log.
    [Fact]
    public void A_warning_is_reported_and_the_run_still_finishes()
    {
        var run = new NgspiceSession().Run(["* warns", "V1 in 0 DC 1", "R1 in out 1k", "D1 out 0 DX", ".model DX D(IS=1e-14 FOO=1)", ".op", ".end"]);

        Assert.Equal(SpiceRunStatus.Done, run.Status);
        Assert.Empty(run.Errors);
        var warning = Assert.Single(run.Warnings);
        Assert.StartsWith("Warning: Model issue", warning, StringComparison.Ordinal);
        Assert.Contains("stderr " + warning, run.Log);
        Assert.NotNull(run.Vector("out"));
    }

    [Fact]
    public void A_transient_reports_progress()
    {
        var fractions = new List<double>();
        var progress = new SyncProgress(fractions.Add);
        var run = new NgspiceSession().Run(
            ["* rc", "V1 in 0 DC 1", "R1 in out 1k", "C1 out 0 1u IC=0", ".tran 1u 200m 0 1u uic", ".end"],
            progress);

        Assert.Equal(SpiceRunStatus.Done, run.Status);
        Assert.NotEmpty(fractions);
        Assert.Equal(fractions.Order(), fractions);
        Assert.True(run.Vector("time")!.Length > 1000);
    }

    [Fact]
    public async Task A_cancelled_run_stops_within_a_second_and_the_next_run_works()
    {
        using var cancel = new CancellationTokenSource();
        var session = new NgspiceSession();
        var started = new ManualResetEventSlim();
        var progress = new SyncProgress(_ => started.Set());
        var clock = new Stopwatch();
        var task = Task.Run(() => session.Run(
            ["* long", "V1 in 0 DC 1", "R1 in out 1k", "C1 out 0 1u IC=0", ".tran 1m 1000 0 1u uic", ".end"],
            progress,
            cancel.Token));

        Assert.True(started.Wait(TimeSpan.FromSeconds(20)), "the run never reported progress");
        clock.Start();
        cancel.Cancel();
        var run = await task;
        clock.Stop();

        Assert.Equal(SpiceRunStatus.Cancelled, run.Status);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"halt took {clock.Elapsed}");
        Assert.Equal(SpiceRunStatus.Done, session.Run(Divider).Status);
    }

    [Fact]
    public void A_halt_timeout_never_unloads_a_running_library()
    {
        // PR16-P2-crash: an .op ignores bg_halt. Unloading ngspice under its running thread killed the
        // process; now the run is left to finish and the next run waits for it.
        var saved = NgspiceSession.HaltTimeout;
        NgspiceSession.HaltTimeout = TimeSpan.FromMilliseconds(50);
        try
        {
            var session = new NgspiceSession();
            Assert.Equal(SpiceRunStatus.Done, session.Run(Divider).Status);

            using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            var slow = session.Run(SlowNetlists.DiodeBranchesOp(30_000), cancellationToken: cancel.Token);

            Assert.Equal(SpiceRunStatus.Cancelled, slow.Status);
            Assert.Equal(SpiceFailureCodes.HaltTimeout, slow.FailureCode);

            // A request cancelled while it waits for the previous run never starts.
            using var gone = new CancellationTokenSource();
            var waits = 0;
            var skipped = session.Run(Divider, cancellationToken: gone.Token, waiting: starts =>
            {
                waits += starts ? 1 : 100;
                gone.Cancel();
            });
            Assert.Equal(SpiceRunStatus.Cancelled, skipped.Status);
            Assert.Equal(1, waits);
            Assert.Empty(skipped.Log);

            // The next one waits for the old run to end and then works in the same, still loaded, library.
            var ended = false;
            var next = session.Run(Divider, waiting: starts =>
            {
                if (starts)
                {
                    waits++;
                }
                else
                {
                    ended = true;
                }
            });
            Assert.Equal(2, waits);
            Assert.True(ended);
            Assert.Equal(SpiceRunStatus.Done, next.Status);
            Assert.Equal(5.0, next.Vector("out")!.Real[0], 9);
            Assert.Null(next.Vector("n1"));
        }
        finally
        {
            NgspiceSession.HaltTimeout = saved;
        }
    }

    [Fact]
    public void Shutdown_with_nothing_running_returns_at_once()
    {
        Assert.Equal(SpiceRunStatus.Done, new NgspiceSession().Run(Divider).Status);
        var clock = Stopwatch.StartNew();
        Assert.True(NgspiceSession.Shutdown(TimeSpan.FromSeconds(5)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1));
        Assert.Equal(SpiceRunStatus.Done, new NgspiceSession().Run(Divider).Status);
    }

    [Fact]
    public void A_bad_netlist_fails_with_the_error_lines_and_the_log()
    {
        var run = new NgspiceSession().Run(["* bad", "V1 in 0 DC 1", "R1 in out", "Q9 a b", ".op", ".end"]);

        Assert.Equal(SpiceRunStatus.Failed, run.Status);
        Assert.NotEmpty(run.Errors);
        Assert.NotEmpty(run.Log);
        Assert.Equal(SpiceRunStatus.Done, new NgspiceSession().Run(Divider).Status);
    }

    [Fact]
    public void A_missing_library_is_unavailable_and_never_throws()
    {
        var run = new NgspiceSession(Path.Combine(Path.GetTempPath(), "labz-missing", "ngspice.dll")).Run(Divider);

        Assert.Equal(SpiceRunStatus.Unavailable, run.Status);
        Assert.Equal(SpiceFailureCodes.LibraryMissing, run.FailureCode);
    }

    /// <summary>Reports on the calling thread, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
