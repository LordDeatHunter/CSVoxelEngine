using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace VoxelEngine.Core;

/// <summary>
/// Gives a background worker less of a busy machine than the main thread. .NET sets a thread's priority on Windows but
/// ignores it on Linux, where the workers of a server on a small machine then crowd out its main loop and each other:
/// there the thread's own nice value is raised instead, which needs no rights. A worker still takes all the time
/// nobody else wants.
/// </summary>
public static class WorkerPriority
{
    private const int PerThread = 0;
    private const int CallingThread = 0;
    private const int BelowNormalNice = 5;
    private const int LowestNice = 19;

    /// <summary>Lowers the calling thread to <paramref name="priority"/>; a system that refuses leaves it as it is.</summary>
    public static void Lower(ThreadPriority priority)
    {
        Thread.CurrentThread.Priority = priority;
        if (!OperatingSystem.IsLinux()) return;
        try
        {
            SetPriority(PerThread, CallingThread, priority == ThreadPriority.Lowest ? LowestNice : BelowNormalNice);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // A Linux without the C library's call: the worker keeps its normal share
        }
    }

    [DllImport("libc", EntryPoint = "setpriority")]
    private static extern int SetPriority(int which, uint who, int nice);
}
