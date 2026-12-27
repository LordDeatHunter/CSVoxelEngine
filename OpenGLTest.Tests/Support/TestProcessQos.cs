using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// Opts the test process out of Windows' power throttling as it loads. Windows keeps a process without a foreground
/// window on the efficiency cores; with other builds running there, the below-normal chunk generation threads got no
/// time at all and the server tests failed on "the arena's chunks never loaded" while most of the CPU was idle.
/// </summary>
internal static class TestProcessQos
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 1;
    private const uint IgnoreTimerResolution = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int informationClass, ref PowerThrottlingState state,
        int size);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint milliseconds);

    /// <summary>
    /// A 1 ms timer until the returned handle is disposed. A loopback test sleeps 1 ms a tick for the socket threads,
    /// which the default timer makes 16 ms, most of what such a test takes. Only for tests that count what the server
    /// decided: the simulation then runs far ahead of the sockets, so a client can miss a state that lasts a moment.
    /// </summary>
    internal static IDisposable FineTimer()
    {
        if (OperatingSystem.IsWindows()) timeBeginPeriod(1);
        return new FineTimerHandle();
    }

    private sealed class FineTimerHandle : IDisposable
    {
        public void Dispose()
        {
            if (OperatingSystem.IsWindows()) timeEndPeriod(1);
        }
    }

    [ModuleInitializer]
    internal static void OptOutOfThrottling()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299)) return;

        // Controlled and not set: always full speed, and a fine timer asked for is kept. A refusal only leaves the
        // default, slower scheduling.
        var state = new PowerThrottlingState { Version = 1, ControlMask = ExecutionSpeed | IgnoreTimerResolution, StateMask = 0 };
        SetProcessInformation(Process.GetCurrentProcess().Handle, ProcessPowerThrottling, ref state,
            Marshal.SizeOf<PowerThrottlingState>());
    }
}
