using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AIWealthSimulator.Launcher;

/// <summary>
/// Ends every process the launcher starts when the launcher ends, so no server or AI is left running unseen.
/// Windows: a job object with kill-on-close, which works even if the window is closed or the launcher crashes.
/// macOS: the launcher kills what it started on exit, on Ctrl+C, and when its Terminal window closes (SIGHUP).
/// </summary>
internal sealed partial class ChildProcessJob : IDisposable
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x2000;
    private nint _handle;
    private readonly List<Process> _processes = [];
    private readonly List<PosixSignalRegistration> _signals = [];
    private bool _disposed;

    public ChildProcessJob()
    {
        if (OperatingSystem.IsWindows())
        {
            _handle = CreateJobObjectW(0, null);
            var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = JobObjectLimitKillOnJobClose } };
            if (_handle == 0 || !SetInformationJobObject(_handle, JobObjectExtendedLimitInformation, ref info, Marshal.SizeOf<ExtendedLimitInformation>()))
                throw new InvalidOperationException("Could not set up process clean-up (job object).");
            return;
        }
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Dispose();
        foreach (var signal in new[] { PosixSignal.SIGHUP, PosixSignal.SIGTERM })
            _signals.Add(PosixSignalRegistration.Create(signal, _ => Dispose()));
    }

    /// <summary>Adds a started process; on Windows its own child processes join the job too.</summary>
    public void Add(Process process)
    {
        if (OperatingSystem.IsWindows()) AssignProcessToJobObject(_handle, process.Handle);
        else lock (_processes) _processes.Add(process);
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            if (_handle == 0) return;
            CloseHandle(_handle); // closing the last handle ends every process in the job
            _handle = 0;
            return;
        }
        lock (_processes)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var p in _processes)
            {
                try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
            }
        }
        foreach (var s in _signals) s.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimitInformation
    {
        public BasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateJobObjectW(nint attributes, string? name);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(nint job, int infoClass, ref ExtendedLimitInformation info, int length);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
