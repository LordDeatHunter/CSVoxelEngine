using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// Opts the test process out of Windows' power throttling as it loads. Windows keeps a process without a foreground
/// window on the efficiency cores; with other builds running there, the below-normal chunk generation threads got no
/// time at all and the server tests failed on "the arena's chunks never loaded" while most of the CPU was idle.
/// It also asks for a 1 ms timer: the loopback tests sleep 1 ms a tick for the socket threads, and the default timer
/// makes that 16 ms, most of what those tests took.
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

    [ModuleInitializer]
    internal static void OptOutOfThrottling()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299)) return;

        // Controlled and not set: always full speed, and the timer asked for is kept. A refusal only leaves the default,
        // slower scheduling. The process' end gives the timer back.
        timeBeginPeriod(1);
        var state = new PowerThrottlingState { Version = 1, ControlMask = ExecutionSpeed | IgnoreTimerResolution, StateMask = 0 };
        SetProcessInformation(Process.GetCurrentProcess().Handle, ProcessPowerThrottling, ref state,
            Marshal.SizeOf<PowerThrottlingState>());
    }
}
