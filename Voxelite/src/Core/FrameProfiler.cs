using System;
using System.Collections.Generic;
using System.Diagnostics;
using VoxelEngine.Lod;
using VoxelEngine.Rendering;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Core;

/// <summary>
/// The part of a frame a timing sample belongs to. The order here is the order the rows
/// appear in the overlay, and it must match <see cref="FrameProfiler"/>'s label table.
/// </summary>
public enum ProfileSection
{
    // Update side
    Camera,
    ChunkUnload,
    ChunkApply,
    ChunkDirty,
    Lod,
    Entities,
    FluidWake,
    FluidTick,
    LeafDecay,
    RandomTick,
    Raycast,
    Breaking,
    ProgramUpdate,
    UsePlace,
    DebugLog,
    Player,
    Save,
    HostWorld,
    HostNetwork,
    ClientNetwork,

    // Render side
    Lighting,
    ShadowNear,
    ShadowFar,
    Reflection,
    LodPass,
    WorldPass,
    EntityPass,
    AoPass,
    WaterPass,
    CloudPass,
    RaysPass,
    GodraysPass,
    SelectPass,
    BloomPass,
    PostPass,
    UiPass,

    // Frame shell: work around the measured passes that used to hide inside "other"
    RenderShell,
    Screenshot,
    Publish,
}

/// <summary>
/// Per-frame CPU timing, collected on every frame, plus per-pass GPU timing, which is gated by
/// <see cref="GpuTimingGate"/>: it runs every frame while the overlay is up and on a keep-alive
/// frame while it is down, so the once-a-second snapshot standing when the overlay is switched on
/// already has data. Main thread only: <see cref="Begin"/>/<see cref="End"/> just read
/// <see cref="Stopwatch.GetTimestamp"/> into a flat array, and the only formatting — and so the
/// only allocation — happens on the once-a-second publish.
///
/// A section may be entered several times in one frame; its ticks accumulate. Sections must not
/// nest into themselves, since a single start slot is kept per section.
///
/// GPU time arrives per render pass from <see cref="GpuPassTimer"/>'s consecutive
/// TIME_ELAPSED ranges (one query object per pass, drained a few frames late so it never
/// stalls). Update-side sections never get GPU samples and show "--" in that column. That timing
/// is gated: <see cref="GpuPassTimer.BeginGpuFrame"/> latches
/// <see cref="GpuTimingGate.ShouldTime"/> once per frame, so while the overlay is down only one
/// frame in <see cref="PostProcessConfig.GpuTimingIdleInterval"/> issues its queries and each
/// always-run pass contributes about fps / GpuTimingIdleInterval samples to the window instead of
/// one per frame. Averages over an overlay-down window are therefore thinner and the worst-frame
/// column under-samples, and a pass that is not entered every frame (selectPass, bracketed by
/// World's <c>_hasSelectedBlock</c> test) can collect no samples at all across such a window and
/// read "--" in the first snapshot after the overlay comes up.
/// </summary>
public static class FrameProfiler
{
    // Short enough that a formatted row fits a HUD row, parallel to ProfileSection
    private static readonly string[] Labels =
    [
        "camera", "chunkUnld", "chunkApply", "chunkDirty", "lod", "entities",
        "fluidWake", "fluidTick", "leafDecay", "randomTick", "raycast", "breaking",
        "progUpdate", "usePlace", "debugLog", "player", "save",
        "hostWorld", "hostNet", "clientNet",
        "lighting", "shadowNear", "shadowFar", "reflect", "lodPass", "worldPass", "entityPass", "aoPass", "waterPass",
        "cloudPass", "raysPass", "godPass", "selectPass", "bloomPass", "postPass", "uiPass",
        "rendShell", "screenshot", "publish",
    ];

    private const string OtherLabel = "other";

    internal static readonly int SectionCount = Labels.Length;

    /// <summary>The row label of the section at <paramref name="index"/>, <see cref="FrameLog"/>'s column name.</summary>
    internal static string LabelOf(int index) => Labels[index];

    // Per-frame scratch, cleared by EndFrame
    private static readonly long[] _startTicks = new long[Labels.Length];
    private static readonly long[] _frameTicks = new long[Labels.Length];
    private static readonly int[] _frameCalls = new int[Labels.Length];

    // Accumulated over the publish window
    private static readonly long[] _accumTicks = new long[Labels.Length];
    private static readonly long[] _maxTicks = new long[Labels.Length];
    private static readonly long[] _accumCalls = new long[Labels.Length];
    private static readonly int[] _maxCalls = new int[Labels.Length];

    private static long _lastFrameEnd;
    private static long _accumWallTicks;
    private static long _accumOtherTicks;
    private static long _maxOtherTicks;
    private static int _frames;

    // Per-section GPU time in nanoseconds, fed by ReportGpuPass and cleared on publish.
    // Only render-side sections ever get samples; the rest keep zeros and render as "--".
    private static readonly long[] _gpuAccumNs = new long[Labels.Length];
    private static readonly long[] _gpuMaxNs = new long[Labels.Length];
    private static readonly int[] _gpuSamples = new int[Labels.Length];

    private static int _gcBase0;
    private static int _gcBase1;
    private static int _gcBase2;
    private static bool _gcBaseTaken;

    // GC pause instrument: the window's summed blocking pause (off the runtime's cumulative
    // total) and its longest single GC with that GC's generation, sampled when a frame sees
    // the gen0 count move. Console line ONLY, as `gcp`.
    private static TimeSpan _gcPauseBase;
    private static int _gcSeen;
    private static double _gcMaxPauseMs;
    private static int _gcMaxPauseGen;

    private static int _chunkCount;
    private static int _visibleChunkCount;
    private static long _lodBuildCount;
    private static int _lodRegionCount;

    // Geometry free-list instrument (item D5), index order fixed 0=opaque, 1=translucent, 2=lod.
    // _geoFree/_geoPeak/_geoScanCum are the pools' own values as pushed by SetGeometryCounts;
    // the rest are derived here. _geoFreeWindowMax is a per-window maximum because the allocator's
    // lifetime peak is set during stream-in and then never moves, so it alone cannot answer
    // "mid-stream AND just after a teleport". _geoWorstFrameSplit keeps the worst frame's
    // three-way split so the LOD share of that frame reads straight off the log line.
    private static readonly int[] _geoFree = new int[3];
    private static readonly int[] _geoPeak = new int[3];
    private static readonly int[] _geoFreeWindowMax = new int[3];
    private static readonly long[] _geoScanCum = new long[3];
    private static readonly long[] _geoScanPrev = new long[3];
    private static readonly long[] _geoScanWindow = new long[3];
    private static long _geoWorstFrameSteps;
    private static readonly long[] _geoWorstFrameSplit = new long[3];

    // Scratch for the current frame's three deltas, static so EndFrame allocates nothing.
    private static readonly long[] _geoFrameSteps = new long[3];

    // Worldgen instrument: the shape- and batch-cache counters are lifetime, so each window's
    // delta is taken against the value seen at the previous publish
    private static long _shapeMissesPrev;
    private static long _batchMissesPrev;
    private static long _batchSharedPrev;
    private static long _batchRotationsPrev;

    private static readonly List<string> _lines = [];
    private static string _consoleLine = string.Empty;
    private static bool _consolePending;

    private static readonly double TicksPerMillisecond = Stopwatch.Frequency / 1000.0;
    private static readonly long PublishIntervalTicks = Stopwatch.Frequency;

    /// <summary>
    /// The published snapshot: header rows followed by one row per section, each already
    /// formatted and under 32 characters. Rebuilt once a second, so drawing it costs nothing.
    /// </summary>
    public static IReadOnlyList<string> Lines => _lines;

    /// <summary>The same snapshot squashed onto one line, for the console log.</summary>
    public static string ConsoleLine => _consoleLine;

    // Whether a BeginWhole section is open, which counts everything until its EndWhole as its own
    private static bool _whole;

    /// <summary>Starts timing <paramref name="section"/> in the current frame.</summary>
    public static void Begin(ProfileSection section)
    {
        if (!_whole) _startTicks[(int)section] = Stopwatch.GetTimestamp();
    }

    /// <summary>Adds the elapsed time since the matching <see cref="Begin"/> to this frame.</summary>
    public static void End(ProfileSection section)
    {
        if (!_whole) Record(section);
    }

    /// <summary>Starts <paramref name="section"/> and leaves out the sections inside it until <see cref="EndWhole"/>: a
    /// hosted server's world runs the same sections as the client's, and would add its time to their rows.</summary>
    public static void BeginWhole(ProfileSection section)
    {
        Begin(section);
        _whole = true;
    }

    /// <summary>Ends the section <see cref="BeginWhole"/> started.</summary>
    public static void EndWhole(ProfileSection section)
    {
        _whole = false;
        Record(section);
    }

    private static void Record(ProfileSection section)
    {
        var index = (int)section;
        var now = Stopwatch.GetTimestamp();
        _frameTicks[index] += now - _startTicks[index];
        _frameCalls[index]++;
        if (TraceRecorder.Enabled) TraceRecorder.Record(Labels[index], _startTicks[index], now);
    }

    /// <summary>
    /// Header counts, pushed by the systems that own them (cheap int stores).
    /// <paramref name="lodBuilds"/> is <see cref="LodManager.CompletedBuildCount"/> — cumulative
    /// region builds — and <paramref name="lodRegions"/> the live region count; both are optional
    /// so callers that have no LOD to report (tests, any future call site) stay unchanged.
    /// They reach the console line only, never the HUD overlay: see <see cref="Publish"/>.
    /// </summary>
    public static void SetCounts(int chunks, int visible, long lodBuilds = 0, int lodRegions = 0)
    {
        _chunkCount = chunks;
        _visibleChunkCount = visible;
        _lodBuildCount = lodBuilds;
        _lodRegionCount = lodRegions;
    }

    /// <summary>
    /// Geometry free-list counts, pushed by the system that owns the three pools (cheap stores).
    /// Parameters arrive in the fixed order opaque, translucent, lod for each of the three
    /// quantities: current free-block count, lifetime peak free-block count, and cumulative
    /// allocator scan steps. Like <see cref="SetCounts"/> these reach the console line ONLY and
    /// never the HUD overlay: see <see cref="Publish"/>. <c>LargestFreeBlock</c> is deliberately
    /// absent — it is an O(n) getter and this runs every frame.
    /// </summary>
    public static void SetGeometryCounts(
        int freeOpaque, int freeTranslucent, int freeLod,
        int peakOpaque, int peakTranslucent, int peakLod,
        long scanOpaque, long scanTranslucent, long scanLod)
    {
        _geoFree[0] = freeOpaque;
        _geoFree[1] = freeTranslucent;
        _geoFree[2] = freeLod;
        _geoPeak[0] = peakOpaque;
        _geoPeak[1] = peakTranslucent;
        _geoPeak[2] = peakLod;
        _geoScanCum[0] = scanOpaque;
        _geoScanCum[1] = scanTranslucent;
        _geoScanCum[2] = scanLod;
    }

    /// <summary>
    /// Feeds one completed per-pass GPU TIME_ELAPSED result (see
    /// <see cref="GpuPassTimer.BeginGpuPass"/>). Results arrive a few frames late and some
    /// are dropped, so they are simply averaged over the publish window.
    /// </summary>
    public static void ReportGpuPass(ProfileSection section, long nanoseconds)
    {
        var index = (int)section;
        _gpuAccumNs[index] += nanoseconds;
        if (nanoseconds > _gpuMaxNs[index]) _gpuMaxNs[index] = nanoseconds;
        _gpuSamples[index]++;
    }

    /// <summary>
    /// Hands out <see cref="ConsoleLine"/> exactly once per published snapshot, so the caller
    /// can log it a second at a time without keeping its own timer.
    /// </summary>
    public static bool TryTakeSnapshotForConsole(out string line)
    {
        if (!_consolePending)
        {
            line = string.Empty;
            return false;
        }

        _consolePending = false;
        line = _consoleLine;
        return true;
    }

    /// <summary>
    /// Closes the frame: folds its per-section ticks into the window, records the wall time
    /// since the previous call (which includes the buffer swap, so wall minus the sections is
    /// the "other" row) and publishes a fresh snapshot every second. Call once, last, in the
    /// render callback.
    /// </summary>
    public static void EndFrame()
    {
        var now = Stopwatch.GetTimestamp();

        // The very first frame has no previous boundary to measure from
        var wall = _lastFrameEnd == 0 ? 0 : now - _lastFrameEnd;
        if (TraceRecorder.Enabled && _lastFrameEnd != 0) TraceRecorder.Record("frame", _lastFrameEnd, now);
        _lastFrameEnd = now;
        FrameLog.EndFrame(now, wall, _frameTicks, _chunkCount, _visibleChunkCount);
        FrameArms.Advance();

        long sum = 0;
        for (var i = 0; i < SectionCount; i++)
        {
            var ticks = _frameTicks[i];
            _frameTicks[i] = 0;
            _accumTicks[i] += ticks;
            if (ticks > _maxTicks[i]) _maxTicks[i] = ticks;
            var calls = _frameCalls[i];
            _frameCalls[i] = 0;
            _accumCalls[i] += calls;
            if (calls > _maxCalls[i]) _maxCalls[i] = calls;
            sum += ticks;
        }

        // Clamped: a section straddling the frame boundary can leave the difference negative
        var other = wall - sum;
        if (other < 0) other = 0;

        _accumWallTicks += wall;
        _accumOtherTicks += other;
        if (other > _maxOtherTicks) _maxOtherTicks = other;
        _frames++;

        // Geometry free-list instrument: per-frame scan-step deltas off the pools' cumulative
        // counters, plus the window's worst frame with its three-way split and the window's
        // largest free-block count. Both unload paths (LodManager's retention loop and
        // ChunkManager.UnloadDistantChunks) are unbounded per frame, so a storm lives inside one
        // frame and an end-of-window sample would read the already-drained list.
        long geoFrameSteps = 0;
        for (var i = 0; i < 3; i++)
        {
            var delta = _geoScanCum[i] - _geoScanPrev[i];
            _geoScanPrev[i] = _geoScanCum[i];
            _geoScanWindow[i] += delta;
            _geoFrameSteps[i] = delta;
            geoFrameSteps += delta;
            if (_geoFree[i] > _geoFreeWindowMax[i]) _geoFreeWindowMax[i] = _geoFree[i];
        }

        var gcCount = GC.CollectionCount(0);
        if (gcCount != _gcSeen)
        {
            _gcSeen = gcCount;
            var info = GC.GetGCMemoryInfo(GCKind.Any);
            double pauseMs = 0;
            foreach (var pause in info.PauseDurations) pauseMs += pause.TotalMilliseconds;
            if (pauseMs > _gcMaxPauseMs)
            {
                _gcMaxPauseMs = pauseMs;
                _gcMaxPauseGen = info.Generation;
            }

            if (TraceRecorder.Enabled && pauseMs > 0)
                TraceRecorder.Record(info.Generation switch { 0 => "gc0", 1 => "gc1", _ => "gc2" },
                    now - (long)(pauseMs * TicksPerMillisecond), now);
        }

        if (geoFrameSteps > _geoWorstFrameSteps)
        {
            _geoWorstFrameSteps = geoFrameSteps;
            Array.Copy(_geoFrameSteps, _geoWorstFrameSplit, 3);
        }

        if (_accumWallTicks >= PublishIntervalTicks)
        {
            // Timed as its own section: the formatting runs inside EndFrame, so its cost lands
            // in the next frame's wall and would hide inside that frame's "other" untimed.
            Begin(ProfileSection.Publish);
            Publish();
            End(ProfileSection.Publish);
        }
    }

    private static void Publish()
    {
        var frames = Math.Max(1, _frames);
        var seconds = _accumWallTicks / (double)Stopwatch.Frequency;

        var frameMs = ToMilliseconds(_accumWallTicks) / frames;
        var fps = seconds > 0 ? (int)Math.Round(frames / seconds) : 0;

        long cpuTicks = 0;
        for (var i = 0; i < SectionCount; i++)
            cpuTicks += _accumTicks[i];
        var cpuMs = ToMilliseconds(cpuTicks) / frames;

        var gpuAvgMs = new double[SectionCount];
        var gpuMaxMs = new double[SectionCount];
        var gpuSamples = new int[SectionCount];
        double gpuSumMs = 0;
        var gpuAny = false;
        for (var i = 0; i < SectionCount; i++)
        {
            if (_gpuSamples[i] == 0) continue;
            gpuAvgMs[i] = _gpuAccumNs[i] / (double)_gpuSamples[i] / 1_000_000.0;
            gpuMaxMs[i] = _gpuMaxNs[i] / 1_000_000.0;
            gpuSamples[i] = _gpuSamples[i];
            gpuSumMs += gpuAvgMs[i];
            gpuAny = true;
        }

        var gpuText = gpuAny ? gpuSumMs.ToString("F2") : "--";

        // Deltas, so the counts read as "collections in the last second"
        var gc0 = GC.CollectionCount(0);
        var gc1 = GC.CollectionCount(1);
        var gc2 = GC.CollectionCount(2);
        if (!_gcBaseTaken)
        {
            _gcBase0 = gc0;
            _gcBase1 = gc1;
            _gcBase2 = gc2;
            _gcBaseTaken = true;
        }

        var wgenText = FormatWorldgen(seconds);
        var gcPauseTotal = GC.GetTotalPauseDuration();
        var gcPauseMs = (gcPauseTotal - _gcPauseBase).TotalMilliseconds;
        _gcPauseBase = gcPauseTotal;

        // Process working set (what the OS charges the game, GL driver buffers included) and the
        // managed heap the GC holds, both sampled once per window
        var workingSetMb = Environment.WorkingSet >> 20;
        var heapMb = GC.GetTotalMemory(false) >> 20;

        _lines.Clear();
        _lines.Add($"frame {frameMs,5:F2} ms  {fps,3} fps");
        _lines.Add($"cpu {cpuMs,5:F2}  gpu {gpuText,6}");
        _lines.Add($"gc {gc0 - _gcBase0}/{gc1 - _gcBase1}/{gc2 - _gcBase2} per s");
        _lines.Add($"chunks {_chunkCount} vis {_visibleChunkCount}");
        _lines.Add($"mem {workingSetMb} MB  heap {heapMb} MB");

        for (var i = 0; i < SectionCount; i++)
            _lines.Add(FormatRow(Labels[i], ToMilliseconds(_accumTicks[i]) / frames,
                ToMilliseconds(_maxTicks[i]),
                gpuSamples[i] > 0 ? gpuAvgMs[i].ToString("F2") : "--"));

        _lines.Add(FormatRow(OtherLabel, ToMilliseconds(_accumOtherTicks) / frames,
            ToMilliseconds(_maxOtherTicks), "--"));

        _consoleLine =
            $"perf frame {frameMs:F2}ms {fps}fps cpu {cpuMs:F2} gpu {gpuText} " +
            $"gc {gc0 - _gcBase0}/{gc1 - _gcBase1}/{gc2 - _gcBase2} " +
            $"gcp {gcPauseMs:F1}ms max {_gcMaxPauseMs:F1}ms g{_gcMaxPauseGen} " +
            $"chunks {_chunkCount}/{_visibleChunkCount} " +
            $"mem {workingSetMb}/{heapMb}MB " +
            // LodGen throughput instrument: cumulative builds / live regions. Console line ONLY —
            // the overlay rows are fixed-width, and every gate screenshot passes hideHud:true while
            // perf-fly bakes the HUD in, so keeping this off _lines guarantees it cannot move a
            // gate pixel. The token is `regions`, never `lod`: `lod` is already a ProfileSection
            // label inside JoinSections and a scraper keyed on it would match the wrong field.
            $"regions {_lodBuildCount}/{_lodRegionCount} " +
            // Worldgen instrument (tree rework baseline): chunk generation, the tree stamp and the
            // shape builds, from WorldgenStats. Console line ONLY, like `regions`; `wgen` collides
            // with no Labels entry.
            wgenText +
            // Geometry free-list instrument (item D5), opaque/translucent/lod throughout: current
            // free blocks, this window's largest free-block count, the lifetime peak, this window's
            // scan steps, and the window's worst single frame with its three-way split. The raw
            // frame count is mandatory and not redundant with fps: fps is a rounded rate, and
            // _frames is zeroed below, so this is the only exact denominator for steps-per-frame.
            // Console line ONLY, for the same reason the `regions` token above is: the overlay rows
            // are fixed-width and perf-fly bakes the HUD into every gate screenshot, so a token that
            // never reaches _lines cannot move a gate pixel. The name `geo` collides with no Labels
            // entry, so a scraper keyed on it cannot match a JoinSections field.
            $"geo f {_geoFree[0]}/{_geoFree[1]}/{_geoFree[2]} " +
            $"pkw {_geoFreeWindowMax[0]}/{_geoFreeWindowMax[1]}/{_geoFreeWindowMax[2]} " +
            $"pk {_geoPeak[0]}/{_geoPeak[1]}/{_geoPeak[2]} " +
            $"scan {_geoScanWindow[0]}/{_geoScanWindow[1]}/{_geoScanWindow[2]} " +
            $"worst {_geoWorstFrameSteps}={_geoWorstFrameSplit[0]}/{_geoWorstFrameSplit[1]}/{_geoWorstFrameSplit[2]} " +
            $"frames {frames} | " +
            $"{JoinSections(frames, gpuAvgMs, gpuMaxMs, gpuSamples)}";
        _consolePending = true;

        _gcBase0 = gc0;
        _gcBase1 = gc1;
        _gcBase2 = gc2;
        _gcMaxPauseMs = 0;
        _gcMaxPauseGen = 0;

        Array.Clear(_accumTicks);
        Array.Clear(_maxTicks);
        Array.Clear(_accumCalls);
        Array.Clear(_maxCalls);
        _accumWallTicks = 0;
        _accumOtherTicks = 0;
        _maxOtherTicks = 0;
        _frames = 0;
        Array.Clear(_gpuAccumNs);
        Array.Clear(_gpuMaxNs);
        Array.Clear(_gpuSamples);
        // Window-scoped geometry state only. _geoScanPrev is NOT cleared — it tracks the pools'
        // cumulative counters across windows, and zeroing it would report every step ever taken as
        // one frame's delta. _geoPeak is NOT cleared either: the allocator owns that lifetime
        // high-water mark and simply re-pushes it every frame.
        Array.Clear(_geoScanWindow);
        Array.Clear(_geoFreeWindowMax);
        _geoWorstFrameSteps = 0;
        Array.Clear(_geoWorstFrameSplit);
    }

    // `wgen {chunks} {rate}/s {ms}ms/c trees {ms}/s {ms}/c grow {n} {ms}/s {ms}/t miss {n}
    // batch {n} shared {n} brot {n} tot ...`: this window's generated chunks, their mean
    // GenerateBlockData cost, the tree/cactus stamp's share per second and per chunk, the trees
    // grown (one entry per tree, solo or in a cell batch, on any thread), the SOLO shape-cache
    // misses, the cell-batch cache's misses, the batch misses that waited for a peer's build of the
    // same cell instead of building it again (SharedCacheBuilds) and its generation rotations
    // (thrash), then the lifetime totals. Every ratio is 0 on an empty window.
    private static string FormatWorldgen(double seconds)
    {
        WorldgenStats.TakeWindow(out var treeTicks, out var genTicks, out var chunks,
            out var growTicks, out var grows);
        var misses = TreeBatches.ShapeCacheMisses;
        var missDelta = misses - _shapeMissesPrev;
        _shapeMissesPrev = misses;
        var batchMisses = TreeBatches.BatchCacheMisses;
        var batchMissDelta = batchMisses - _batchMissesPrev;
        _batchMissesPrev = batchMisses;
        var shared = TreeBatches.BatchSharedMisses;
        var sharedDelta = shared - _batchSharedPrev;
        _batchSharedPrev = shared;
        var rotations = TreeBatches.BatchCacheRotations;
        var rotDelta = rotations - _batchRotationsPrev;
        _batchRotationsPrev = rotations;

        var genMs = ToMilliseconds(genTicks);
        var treeMs = ToMilliseconds(treeTicks);
        var growMs = ToMilliseconds(growTicks);
        var chunkRate = seconds > 0 ? chunks / seconds : 0;
        var msPerChunk = chunks > 0 ? genMs / chunks : 0;
        var treeMsPerSecond = seconds > 0 ? treeMs / seconds : 0;
        var treeMsPerChunk = chunks > 0 ? treeMs / chunks : 0;
        var growMsPerSecond = seconds > 0 ? growMs / seconds : 0;
        var growMsPerTree = grows > 0 ? growMs / grows : 0;

        return $"wgen {chunks} {chunkRate:F1}/s {msPerChunk:F2}ms/c " +
               $"trees {treeMsPerSecond:F1}ms/s {treeMsPerChunk:F2}ms/c " +
               $"grow {grows} {growMsPerSecond:F1}ms/s {growMsPerTree:F3}ms/t " +
               $"miss {missDelta} batch {batchMissDelta} shared {sharedDelta} brot {rotDelta} " +
               $"tot {WorldgenStats.TotalChunks} {ToMilliseconds(WorldgenStats.TotalGenTicks):F0}ms " +
               $"{ToMilliseconds(WorldgenStats.TotalTreeTicks):F0}ms {WorldgenStats.TotalGrows} " +
               $"{ToMilliseconds(WorldgenStats.TotalGrowTicks):F0}ms ";
    }

    // "label     avg   max   gpu" — 29 characters, inside DrawText's 32-glyph budget
    private static string FormatRow(string label, double avgMs, double maxMs, string gpuMs) =>
        $"{label,-10}{avgMs,6:F2}{maxMs,7:F2}{gpuMs,6}";

    // One section per `label avg~max`, with a `/gpuAvg~gpuMax` suffix where a render
    // pass reported GPU samples and an `xCalls^maxCalls` suffix (Begin/End pairs per frame,
    // window average and worst frame), which tells one large call from many small ones.
    // `~` is the worst single frame in the publish window, `/` separates the CPU pair from
    // the GPU pair — the overlay's fixed-width rows cannot fit the GPU max or the call counts,
    // so this console line is the record for spike hunting.
    private static string JoinSections(int frames, double[] gpuAvgMs, double[] gpuMaxMs, int[] gpuSamples)
    {
        var parts = new string[SectionCount];
        for (var i = 0; i < SectionCount; i++)
        {
            var calls = $" x{_accumCalls[i] / (double)frames:F1}^{_maxCalls[i]}";
            parts[i] = gpuSamples[i] > 0
                ? $"{Labels[i]} {ToMilliseconds(_accumTicks[i]) / frames:F2}~{ToMilliseconds(_maxTicks[i]):F2}/{gpuAvgMs[i]:F2}~{gpuMaxMs[i]:F2}{calls}"
                : $"{Labels[i]} {ToMilliseconds(_accumTicks[i]) / frames:F2}~{ToMilliseconds(_maxTicks[i]):F2}{calls}";
        }
        return string.Join(" | ", parts)
               + $" | {OtherLabel} {ToMilliseconds(_accumOtherTicks) / frames:F2}~{ToMilliseconds(_maxOtherTicks):F2}";
    }

    private static double ToMilliseconds(long ticks) => ticks / TicksPerMillisecond;
}
