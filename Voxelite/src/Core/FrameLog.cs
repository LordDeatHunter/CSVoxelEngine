using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace VoxelEngine.Core;

/// <summary>
/// Opt-in per-frame record: with <c>VOXEL_FRAMELOG=&lt;path.csv&gt;</c> set, every frame keeps its wall time, the time
/// it blocked on the GPU fence, the GC pause inside it, each <see cref="FrameProfiler"/> section's CPU time and each
/// pass's GPU time, and <see cref="Flush"/> writes one CSV row per frame at exit. Where the <c>X</c> overlay averages a
/// second and <see cref="TraceRecorder"/> has no GPU column, this one can answer what the 1% lows are, whether a given
/// frame was CPU- or GPU-bound, and which section a slow frame spent its time in. GPU results land a few frames late
/// and are booked to the frame that issued them (<see cref="ReportGpu"/>). It times the GPU on every frame without the
/// overlay, whose glyphs would add to <c>uiPass</c>. Off (the default) it costs one static bool test. Main thread only.
/// </summary>
public static class FrameLog
{
    private const int BlockFrames = 1024;

    // Bounds the record at a few hundred MB however long the run is
    private const int MaxFrames = 1_000_000;

    // Fixed columns before the per-section CPU and GPU ones, in milliseconds unless named otherwise
    private static readonly string[] FixedColumns =
        ["t", "wall", "wait", "gc", "arm", "mark", "chunks", "visible", "gpuComplete"];

    private const int Time = 0, Wall = 1, Wait = 2, Gc = 3, Arm = 4, Mark = 5, Chunks = 6, Visible = 7, GpuComplete = 8;

    private static readonly int SectionCount = FrameProfiler.SectionCount;
    private static readonly int Stride = FixedColumns.Length + SectionCount * 2;

    private static readonly string? Path = Environment.GetEnvironmentVariable("VOXEL_FRAMELOG");
    private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;
    private static readonly long Origin = Stopwatch.GetTimestamp();

    // One flat block of rows per BlockFrames frames, so a long run never copies what it already holds
    private static readonly List<float[]> Blocks = [];
    private static readonly List<string> Marks = [string.Empty];
    private static int _count;
    private static long _waitTicks;
    private static TimeSpan _gcPause;

    /// <summary>True when <c>VOXEL_FRAMELOG</c> names an output file.</summary>
    public static readonly bool Enabled = !string.IsNullOrWhiteSpace(Path);

    /// <summary>Names the phase the following frames belong to (a scenario's <c>mark</c> step); empty ends it.</summary>
    public static void SetMark(string name)
    {
        if (Enabled) Marks.Add(name);
    }

    /// <summary>Adds time this frame spent blocked on the GPU rather than working.</summary>
    public static void AddWait(long ticks) => _waitTicks += ticks;

    /// <summary>Books one pass's GPU time to the frame <paramref name="framesAgo"/> frames before the current one.</summary>
    public static void ReportGpu(int framesAgo, ProfileSection section, long nanoseconds)
    {
        var frame = _count - framesAgo;
        if (!Enabled || frame < 0 || _count >= MaxFrames) return;
        Row(frame)[FixedColumns.Length + SectionCount + (int)section] += nanoseconds / 1e6f;
    }

    /// <summary>Marks the frame <paramref name="framesAgo"/> frames back as having all of its GPU results.</summary>
    public static void ReportGpuFrameComplete(int framesAgo)
    {
        var frame = _count - framesAgo;
        if (Enabled && frame >= 0 && _count < MaxFrames) Row(frame)[GpuComplete] = 1;
    }

    /// <summary>Closes the current frame's row; <see cref="FrameProfiler.EndFrame"/> calls it before it clears its
    /// per-frame ticks.</summary>
    internal static void EndFrame(long now, long wallTicks, ReadOnlySpan<long> sectionTicks, int chunks, int visible)
    {
        if (!Enabled || _count >= MaxFrames) return;
        var row = Row(_count);
        row[Time] = (float)((now - Origin) * MsPerTick);
        row[Wall] = (float)(wallTicks * MsPerTick);
        row[Wait] = (float)(_waitTicks * MsPerTick);
        var pause = GC.GetTotalPauseDuration();
        row[Gc] = (float)(pause - _gcPause).TotalMilliseconds;
        _gcPause = pause;
        row[Arm] = FrameArms.Current;
        row[Mark] = Marks.Count - 1;
        row[Chunks] = chunks;
        row[Visible] = visible;
        for (var i = 0; i < sectionTicks.Length; i++)
            row[FixedColumns.Length + i] = (float)(sectionTicks[i] * MsPerTick);
        _waitTicks = 0;
        _count++;
    }

    private static Span<float> Row(int frame)
    {
        var block = frame / BlockFrames;
        while (Blocks.Count <= block) Blocks.Add(new float[BlockFrames * Stride]);
        return Blocks[block].AsSpan(frame % BlockFrames * Stride, Stride);
    }

    /// <summary>Writes the CSV; call once at shutdown, with the window's size for the log line.</summary>
    public static void Flush(int width, int height)
    {
        if (!Enabled) return;
        using var writer = new StreamWriter(Path!, false, new UTF8Encoding(false), 1 << 20);
        writer.Write(string.Join(',', FixedColumns));
        for (var i = 0; i < SectionCount; i++) writer.Write($",c:{FrameProfiler.LabelOf(i)}");
        for (var i = 0; i < SectionCount; i++) writer.Write($",g:{FrameProfiler.LabelOf(i)}");
        writer.Write('\n');
        for (var frame = 0; frame < _count; frame++)
        {
            var row = Row(frame);
            for (var c = 0; c < row.Length; c++)
            {
                if (c > 0) writer.Write(',');
                if (c == Mark) writer.Write(Marks[(int)row[c]]);
                else if (row[c] != 0) writer.Write(row[c].ToString("0.####", CultureInfo.InvariantCulture));
                else writer.Write('0');
            }
            writer.Write('\n');
        }
        Log.WriteLine($"Frame log: {_count} frames at {width}x{height} written to {Path}");
    }
}
