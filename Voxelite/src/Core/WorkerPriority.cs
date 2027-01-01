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

    /// <summary>
    /// Gives workers told to stop the priority of the thread about to join them. A lowered worker gets next to no time on
    /// a machine whose cores are all busy, so whoever waits for it would wait on every other program too. Linux keeps the
    /// nice value (raising it back needs rights), which shares the time out instead of starving anybody.
    /// </summary>
    public static void RestoreForJoin(params ReadOnlySpan<Thread> workers)
    {
        foreach (var worker in workers)
        {
            try
            {
                worker.Priority = ThreadPriority.Normal;
            }
            catch (ThreadStateException)
            {
                // It has already ended
            }
        }
    }

    [DllImport("libc", EntryPoint = "setpriority")]
    private static extern int SetPriority(int which, uint who, int nice);
}
