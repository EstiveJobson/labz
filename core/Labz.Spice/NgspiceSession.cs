using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Labz.Spice;

/// <summary>
/// Runs netlists in the shared ngspice library (P/Invoke, SIM-2). ngspice keeps global state, so every
/// session in the process shares one lock and one active run. A run loads the netlist with
/// <c>ngSpice_Circ</c>, starts it with <c>bg_run</c> on ngspice's own thread, reports progress from
/// the status callback, and stops it with <c>bg_halt</c> when the token is cancelled (SIM-7).
/// No call throws for a simulator problem: the <see cref="SpiceRun"/> carries the status and the log.
/// <para>
/// The library is never unloaded while ngspice's thread runs: FreeLibrary under a running thread kills
/// the process (PR16-P2-crash). A run that does not halt in time is left to finish on its own, and the
/// next run waits for it, with no deadline, before it starts.
/// </para>
/// </summary>
public sealed partial class NgspiceSession
{
    /// <summary>Where the app and the tests find ngspice: next to the assemblies.</summary>
    public static string DefaultLibraryPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "native", "ngspice", "x64", "ngspice.dll");

    /// <summary>Upper bound of kept log lines, so a chatty run cannot grow without limit.</summary>
    public const int MaxLogLines = 5000;

    /// <summary>
    /// How long a cancelled run may take to halt before <see cref="Run"/> returns. A run that is still going
    /// then keeps running in the background; it is never unloaded (tests shorten this).
    /// </summary>
    public static TimeSpan HaltTimeout { get; internal set; } = TimeSpan.FromSeconds(1);

    private static readonly Lock Gate = new();
    private static NativeLibraryHandle? s_library;
    private static ActiveRun? s_active;

    // A run that did not halt in time and is still going on ngspice's thread. The next run waits for it.
    private static ActiveRun? s_lingering;

    // ngspice asked to exit while its thread was still running: unload as soon as it stops.
    private static bool s_unloadPending;

    // The bg_halt in flight, which blocks until the run's thread ends.
    private static Task? s_halt;

    public NgspiceSession(string? libraryPath = null)
    {
        LibraryPath = Path.GetFullPath(libraryPath ?? DefaultLibraryPath);
    }

    public string LibraryPath { get; }

    /// <summary>
    /// The plots ngspice holds in memory, for tests: each run drops the previous ones, so the list does
    /// not grow from run to run (PR16-P3-3). Empty when ngspice is not loaded.
    /// </summary>
    internal static IReadOnlyList<string> PlotNames()
    {
        lock (Gate)
        {
            return s_library?.PlotNames() ?? [];
        }
    }

    /// <summary>Loads ngspice if it is not loaded yet. Returns a failure code when it cannot be loaded.</summary>
    public string? TryLoad()
    {
        lock (Gate)
        {
            return EnsureLoaded();
        }
    }

    /// <summary>
    /// Runs a netlist. When the previous run is still finishing (another call holds ngspice, or a run did
    /// not halt in time), calls <paramref name="waiting"/> with true and waits for it first, with no deadline,
    /// honouring <paramref name="cancellationToken"/>: a request cancelled while it waits never starts.
    /// When the wait ends and this run starts, <paramref name="waiting"/> is called with false.
    /// </summary>
    public SpiceRun Run(
        IReadOnlyList<string> netlist,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default,
        Action<bool>? waiting = null)
    {
        ArgumentNullException.ThrowIfNull(netlist);
        var told = false;
        if (!Gate.TryEnter())
        {
            waiting?.Invoke(true);
            told = true;
            while (!Gate.TryEnter(15))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Finish(new ActiveRun(null), SpiceRunStatus.Cancelled, null);
                }
            }
        }

        try
        {
            if (Busy())
            {
                if (!told)
                {
                    waiting?.Invoke(true);
                    told = true;
                }

                if (!WaitForPrevious(cancellationToken))
                {
                    return Finish(new ActiveRun(null), SpiceRunStatus.Cancelled, null);
                }
            }

            if (told)
            {
                waiting?.Invoke(false);
            }

            return RunLocked(netlist, progress, cancellationToken);
        }
        finally
        {
            Gate.Exit();
        }
    }

    private SpiceRun RunLocked(IReadOnlyList<string> netlist, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var failure = EnsureLoaded();
        if (failure is not null)
        {
            return Finish(new ActiveRun(null), SpiceRunStatus.Unavailable, failure);
        }

        var library = s_library!;
        if (cancellationToken.IsCancellationRequested)
        {
            return Finish(new ActiveRun(null), SpiceRunStatus.Cancelled, null);
        }

        // Drop what is left of the previous run before listening to this one.
        library.Command("destroy all");
        library.Command("remcirc");

        var run = new ActiveRun(progress);
        s_active = run;
        try
        {
            library.Circ(netlist);
            if (run.Exited)
            {
                return Exited(run);
            }

            if (run.Errors.Count > 0)
            {
                return Finish(run, SpiceRunStatus.Failed, SpiceFailureCodes.NetlistRejected);
            }

            library.Command("bg_run");
            var cancelled = Wait(library, run, cancellationToken);
            if (run.Exited)
            {
                return Exited(run);
            }

            if (cancelled)
            {
                if (run.Finished.IsSet || !library.Running())
                {
                    return Finish(run, SpiceRunStatus.Cancelled, null);
                }

                // ngspice did not halt in time (an .op ignores bg_halt). The library stays loaded and
                // the thread finishes on its own; the next run waits for it.
                s_lingering = run;
                return Finish(run, SpiceRunStatus.Cancelled, SpiceFailureCodes.HaltTimeout);
            }

            if (run.Errors.Count > 0)
            {
                return Finish(run, SpiceRunStatus.Failed, SpiceFailureCodes.SimulationError);
            }

            run.Vectors = library.ReadCurrentPlot();
            return Finish(run, SpiceRunStatus.Done, null);
        }
        finally
        {
            // A lingering run keeps listening to the callbacks, so its end is still seen.
            if (s_lingering != run)
            {
                s_active = null;
            }
        }
    }

    /// <summary>
    /// For app exit: asks a run that is still going to halt and waits at most <paramref name="bound"/>.
    /// It never unloads the library, since the process is ending anyway. Returns true when nothing runs any more.
    /// </summary>
    public static bool Shutdown(TimeSpan bound)
    {
        var library = s_library;
        if (library is null || !library.Running())
        {
            return true;
        }

        if (s_halt is not { IsCompleted: false })
        {
            Halt(library);
        }

        var clock = Stopwatch.StartNew();
        while (library.Running())
        {
            if (clock.Elapsed >= bound)
            {
                return false;
            }

            Thread.Sleep(15);
        }

        return true;
    }

    /// <summary>
    /// Sends <c>bg_halt</c> from a helper task. ngspice's <c>bg_halt</c> blocks its caller until the run's
    /// thread ends (for an <c>.op</c>, the whole solve), so nobody waits on it directly.
    /// </summary>
    private static void Halt(NativeLibraryHandle library)
    {
        s_halt = Task.Run(() =>
        {
            try
            {
                library.Command("bg_halt");
            }
            catch
            {
                // Nothing to do: the run's own end is what callers wait for.
            }
        });
    }

    /// <summary>True when a run is still going in ngspice, or a halt has not returned yet.</summary>
    private static bool Busy() => s_lingering is not null || s_halt is { IsCompleted: false };

    /// <summary>
    /// Waits, with no deadline, for the run that did not halt in time and for its halt to return.
    /// Returns false, leaving them as they are, when <paramref name="cancellationToken"/> is cancelled
    /// first. Called inside the gate.
    /// </summary>
    private static bool WaitForPrevious(CancellationToken cancellationToken)
    {
        var previous = s_lingering;
        var library = s_library;
        while ((previous is not null && !previous.Finished.IsSet && library is not null && library.Running())
            || s_halt is { IsCompleted: false })
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            Thread.Sleep(15);
        }

        s_halt = null;
        s_lingering = null;
        if (previous is null)
        {
            return true;
        }

        if (s_active == previous)
        {
            s_active = null;
        }

        if (s_unloadPending)
        {
            Unload();
        }

        return true;
    }

    /// <summary>Waits for the background run to end. Returns true when it was cancelled.</summary>
    private static bool Wait(NativeLibraryHandle library, ActiveRun run, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        while (!run.Finished.Wait(15))
        {
            if (run.Exited)
            {
                return false;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                Halt(library);
                run.Finished.Wait(HaltTimeout);
                return true;
            }

            // bg_run that never started (no thread callback) must not hang the caller.
            if (!run.Started && clock.ElapsedMilliseconds > 1000 && !library.Running())
            {
                return false;
            }
        }

        return false;
    }

    private static SpiceRun Finish(ActiveRun run, SpiceRunStatus status, string? failureCode) => new(
        status,
        failureCode,
        run.Vectors ?? new Dictionary<string, SpiceVector>(),
        run.Log.ToArray(),
        run.Errors.ToArray(),
        run.Warnings.ToArray());

    /// <summary>
    /// ngspice asked to exit: free it so the next run loads a fresh copy, but only once its thread has
    /// stopped. While it still runs, the next run waits for it and frees it then.
    /// </summary>
    private static SpiceRun Exited(ActiveRun run)
    {
        var library = s_library;
        var clock = Stopwatch.StartNew();
        while (library is not null && library.Running() && clock.Elapsed < HaltTimeout)
        {
            Thread.Sleep(5);
        }

        if (library is not null && library.Running())
        {
            s_lingering = run;
            s_unloadPending = true;
        }
        else
        {
            Unload();
        }

        return Finish(run, SpiceRunStatus.Failed, SpiceFailureCodes.SimulatorExit);
    }

    /// <summary>Frees the library. Only called when no thread runs in it.</summary>
    private static void Unload()
    {
        var library = s_library;
        s_library = null;
        s_unloadPending = false;
        library?.Free();
    }

    private string? EnsureLoaded()
    {
        if (!File.Exists(LibraryPath))
        {
            return SpiceFailureCodes.LibraryMissing;
        }

        if (s_library is { } loaded)
        {
            // ngspice is one global instance per process: a second copy from another folder is refused.
            return string.Equals(loaded.Path, LibraryPath, StringComparison.OrdinalIgnoreCase) ? null : SpiceFailureCodes.LibraryLoadFailed;
        }

        var library = NativeLibraryHandle.TryLoad(LibraryPath);
        if (library is null)
        {
            return SpiceFailureCodes.LibraryLoadFailed;
        }

        s_library = library;
        return null;
    }

    /// <summary>The state of the run that is listening to ngspice's callbacks.</summary>
    private sealed class ActiveRun(IProgress<double>? progress)
    {
        public List<string> Log { get; } = [];

        public List<string> Errors { get; } = [];

        public List<string> Warnings { get; } = [];

        public ManualResetEventSlim Finished { get; } = new(false);

        public volatile bool Started;

        public volatile bool Exited;

        public IReadOnlyDictionary<string, SpiceVector>? Vectors { get; set; }

        private double _fraction = -1;

        public void Line(string text)
        {
            lock (Log)
            {
                if (Log.Count < MaxLogLines)
                {
                    Log.Add(text);
                }

                if (text.StartsWith("stderr ", StringComparison.Ordinal))
                {
                    var message = text["stderr ".Length..];
                    if (IsError(message))
                    {
                        Errors.Add(message);
                    }
                    else if (message.StartsWith("Warning", StringComparison.OrdinalIgnoreCase))
                    {
                        Warnings.Add(message);
                    }
                }
            }
        }

        public void Status(string text)
        {
            var match = PercentPattern().Match(text);
            if (!match.Success
                || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
            {
                return;
            }

            var fraction = Math.Clamp(percent / 100, 0, 1);
            if (fraction > _fraction)
            {
                _fraction = fraction;
                progress?.Report(fraction);
            }
        }

        private static bool IsError(string message) =>
            message.Contains("error", StringComparison.OrdinalIgnoreCase)
            || message.Contains("aborted", StringComparison.OrdinalIgnoreCase)
            || message.Contains("too small", StringComparison.OrdinalIgnoreCase)
            || message.Contains("singular", StringComparison.OrdinalIgnoreCase)
            || message.Contains("unknown", StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*%")]
    private static partial Regex PercentPattern();

    // ngspice callbacks. They run on ngspice's threads, so they never throw.

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnSendChar(nint text, int id, nint user)
    {
        try
        {
            s_active?.Line(Marshal.PtrToStringUTF8(text) ?? string.Empty);
        }
        catch
        {
            // Never let an exception cross into native code.
        }

        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnSendStat(nint text, int id, nint user)
    {
        try
        {
            s_active?.Status(Marshal.PtrToStringUTF8(text) ?? string.Empty);
        }
        catch
        {
            // Never let an exception cross into native code.
        }

        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnControlledExit(int status, byte immediate, byte quit, int id, nint user)
    {
        if (s_active is { } run)
        {
            run.Exited = true;
            run.Finished.Set();
        }

        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnBackgroundThread(byte notRunning, int id, nint user)
    {
        if (s_active is { } run)
        {
            if (notRunning != 0)
            {
                run.Finished.Set();
            }
            else
            {
                run.Started = true;
            }
        }

        return 0;
    }

    /// <summary>A loaded copy of ngspice.dll and its exports.</summary>
    private sealed unsafe class NativeLibraryHandle
    {
        private readonly nint _handle;
        private readonly delegate* unmanaged[Cdecl]<nint, int> _command;
        private readonly delegate* unmanaged[Cdecl]<nint, int> _circ;
        private readonly delegate* unmanaged[Cdecl]<nint> _curPlot;
        private readonly delegate* unmanaged[Cdecl]<nint> _allPlots;
        private readonly delegate* unmanaged[Cdecl]<nint, nint> _allVecs;
        private readonly delegate* unmanaged[Cdecl]<nint, VectorInfo*> _vecInfo;
        private readonly delegate* unmanaged[Cdecl]<byte> _running;

        private NativeLibraryHandle(string path, nint handle)
        {
            Path = path;
            _handle = handle;
            _command = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(handle, "ngSpice_Command");
            _circ = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(handle, "ngSpice_Circ");
            _curPlot = (delegate* unmanaged[Cdecl]<nint>)NativeLibrary.GetExport(handle, "ngSpice_CurPlot");
            _allPlots = (delegate* unmanaged[Cdecl]<nint>)NativeLibrary.GetExport(handle, "ngSpice_AllPlots");
            _allVecs = (delegate* unmanaged[Cdecl]<nint, nint>)NativeLibrary.GetExport(handle, "ngSpice_AllVecs");
            _vecInfo = (delegate* unmanaged[Cdecl]<nint, VectorInfo*>)NativeLibrary.GetExport(handle, "ngGet_Vec_Info");
            _running = (delegate* unmanaged[Cdecl]<byte>)NativeLibrary.GetExport(handle, "ngSpice_running");
        }

        public string Path { get; }

        public static NativeLibraryHandle? TryLoad(string path)
        {
            if (!NativeLibrary.TryLoad(path, out var handle))
            {
                return null;
            }

            try
            {
                // ngSpice_nospinit and ngSpice_nospiceinit crash ngspice 47 when called before
                // ngSpice_Init, so they are not used. spinit is not shipped, so no code model loads.
                var library = new NativeLibraryHandle(path, handle);
                var init = (delegate* unmanaged[Cdecl]<
                    delegate* unmanaged[Cdecl]<nint, int, nint, int>,
                    delegate* unmanaged[Cdecl]<nint, int, nint, int>,
                    delegate* unmanaged[Cdecl]<int, byte, byte, int, nint, int>,
                    nint,
                    nint,
                    delegate* unmanaged[Cdecl]<byte, int, nint, int>,
                    nint,
                    int>)NativeLibrary.GetExport(handle, "ngSpice_Init");
                init(&OnSendChar, &OnSendStat, &OnControlledExit, 0, 0, &OnBackgroundThread, 0);
                return library;
            }
            catch (EntryPointNotFoundException)
            {
                NativeLibrary.Free(handle);
                return null;
            }
        }

        public void Free() => NativeLibrary.Free(_handle);

        public bool Running() => _running() != 0;

        public void Command(string command)
        {
            var text = Marshal.StringToCoTaskMemUTF8(command);
            try
            {
                _command(text);
            }
            finally
            {
                Marshal.FreeCoTaskMem(text);
            }
        }

        public void Circ(IReadOnlyList<string> lines)
        {
            var pointers = new nint[lines.Count + 1];
            try
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    pointers[i] = Marshal.StringToCoTaskMemUTF8(lines[i]);
                }

                fixed (nint* array = pointers)
                {
                    _circ((nint)array);
                }
            }
            finally
            {
                foreach (var pointer in pointers)
                {
                    if (pointer != 0)
                    {
                        Marshal.FreeCoTaskMem(pointer);
                    }
                }
            }
        }

        public IReadOnlyList<string> PlotNames()
        {
            var plots = new List<string>();
            var names = (nint*)_allPlots();
            for (var i = 0; names != null && names[i] != 0; i++)
            {
                plots.Add(Marshal.PtrToStringUTF8(names[i]) ?? string.Empty);
            }

            return plots;
        }

        public IReadOnlyDictionary<string, SpiceVector> ReadCurrentPlot()
        {
            var vectors = new Dictionary<string, SpiceVector>(StringComparer.Ordinal);
            var plot = _curPlot();
            if (plot == 0)
            {
                return vectors;
            }

            var names = (nint*)_allVecs(plot);
            for (var i = 0; names != null && names[i] != 0; i++)
            {
                var name = Marshal.PtrToStringUTF8(names[i]);
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                var info = _vecInfo(names[i]);
                if (info == null || info->Length <= 0)
                {
                    continue;
                }

                var real = new double[info->Length];
                double[]? imaginary = null;
                if (info->RealData != null)
                {
                    new ReadOnlySpan<double>(info->RealData, info->Length).CopyTo(real);
                }
                else if (info->ComplexData != null)
                {
                    imaginary = new double[info->Length];
                    for (var k = 0; k < info->Length; k++)
                    {
                        real[k] = info->ComplexData[2 * k];
                        imaginary[k] = info->ComplexData[(2 * k) + 1];
                    }
                }
                else
                {
                    continue;
                }

                vectors[name.ToLowerInvariant()] = new SpiceVector(name.ToLowerInvariant(), real, imaginary);
            }

            return vectors;
        }
    }

    /// <summary>ngspice's <c>vector_info</c> (sharedspice.h), x64 layout.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct VectorInfo
    {
        public nint Name;
        public int Type;
        public short Flags;
        public double* RealData;
        public double* ComplexData;
        public int Length;
    }
}
