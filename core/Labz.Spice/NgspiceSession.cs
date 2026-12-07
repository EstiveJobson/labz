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
/// </summary>
public sealed partial class NgspiceSession
{
    /// <summary>Where the app and the tests find ngspice: next to the assemblies.</summary>
    public static string DefaultLibraryPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "native", "ngspice", "x64", "ngspice.dll");

    /// <summary>Upper bound of kept log lines, so a chatty run cannot grow without limit.</summary>
    public const int MaxLogLines = 5000;

    /// <summary>How long a cancelled run may take to halt before the library is treated as broken.</summary>
    public static TimeSpan HaltTimeout { get; } = TimeSpan.FromSeconds(1);

    private static readonly Lock Gate = new();
    private static NativeLibraryHandle? s_library;
    private static ActiveRun? s_active;

    public NgspiceSession(string? libraryPath = null)
    {
        LibraryPath = Path.GetFullPath(libraryPath ?? DefaultLibraryPath);
    }

    public string LibraryPath { get; }

    /// <summary>Loads ngspice if it is not loaded yet. Returns a failure code when it cannot be loaded.</summary>
    public string? TryLoad()
    {
        lock (Gate)
        {
            return EnsureLoaded();
        }
    }

    public SpiceRun Run(IReadOnlyList<string> netlist, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(netlist);
        lock (Gate)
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
                    return Broken(run);
                }

                if (run.Errors.Count > 0)
                {
                    return Finish(run, SpiceRunStatus.Failed, SpiceFailureCodes.NetlistRejected);
                }

                library.Command("bg_run");
                var cancelled = Wait(library, run, cancellationToken);
                if (run.Exited)
                {
                    return Broken(run);
                }

                if (cancelled)
                {
                    return run.Finished.IsSet ? Finish(run, SpiceRunStatus.Cancelled, null) : Broken(run, SpiceRunStatus.Cancelled, SpiceFailureCodes.HaltTimeout);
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
                s_active = null;
            }
        }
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
                library.Command("bg_halt");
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

    /// <summary>ngspice asked to be unloaded (or did not halt): free it so the next run loads a fresh copy.</summary>
    private static SpiceRun Broken(ActiveRun run, SpiceRunStatus status = SpiceRunStatus.Failed, string failureCode = SpiceFailureCodes.SimulatorExit)
    {
        var library = s_library;
        s_library = null;
        library?.Free();
        return Finish(run, status, failureCode);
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
