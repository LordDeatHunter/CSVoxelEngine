using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Rendering;
using VoxelEngine.Settings;
using VoxelEngine.UI;

namespace VoxelEngine.App;

/// <summary>The developer diagnostics: the startup build line, the VOXEL_TIME read, the VOXEL_GRAPHICS override, the live debug flag (the X key, VOXEL_DEBUG) and the X debug line it gates. Owned by Program; main thread only.</summary>
internal sealed class DevDiagnostics
{
    // Set to a number of seconds to jump the day/night cycle at startup
    private const string TimeOffsetVariable = "VOXEL_TIME";

    // Set to 1 to start with the X debug line on, so a scripted run logs FPS and the profiler
    // breakdown once a second without anyone pressing a key
    internal const string DebugVariable = "VOXEL_DEBUG";

    private bool debugEnabled;

    /// <summary>The live X debug state, read by the GPU timer gate, the HUD and the network log.</summary>
    internal bool DebugEnabled { get => debugEnabled; set => debugEnabled = value; }

    private double debugLogTimer;

    private double fpsTimer;
    private int fpsFrames;

    /// <summary>The frame rate the HUD shows, counted over the last whole second (<see cref="CountFrame"/>).</summary>
    internal int ShownFps { get; private set; }

    /// <summary>Counts one rendered frame toward <see cref="ShownFps"/>.</summary>
    internal void CountFrame(double deltaTime)
    {
        fpsTimer += deltaTime;
        fpsFrames++;
        if (fpsTimer < 1.0) return;
        ShownFps = (int)(fpsFrames / fpsTimer);
        fpsTimer = 0.0;
        fpsFrames = 0;
    }

    /// <summary>
    /// One line naming the build the timings were taken on. A Debug build, an attached
    /// debugger and workstation GC each cost enough that a measurement without them recorded
    /// cannot be compared against anything.
    /// </summary>
    internal static void PrintBuildDiagnostics()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        Log.WriteLine(
            $"Build: {configuration} | .NET {Environment.Version} | debugger {Debugger.IsAttached} | serverGC {GCSettings.IsServerGC}"
            + $" | latency {GCSettings.LatencyMode} | cpus {Environment.ProcessorCount}");
    }

    /// <summary>
    /// Dev override: VOXEL_TIME="seconds" offsets the clock the lighting pass reads, so noon,
    /// dusk or night can be photographed straight away instead of after minutes of orbit.
    /// Parsed once here; an unparseable value is ignored with a warning, like VOXEL_SPAWN.
    /// </summary>
    internal static double? ReadTimeOffset() => ParseTimeOffset(Environment.GetEnvironmentVariable(TimeOffsetVariable));

    /// <summary>
    /// Dev override: VOXEL_GRAPHICS (<see cref="GraphicsOverride"/>) sets graphics options for this run only, after
    /// the saved or recommended ones are in, and is never saved (unless the settings page is opened and saved).
    /// The leaf style is handed to the mesher here because a scripted run skips the frame that would sync it.
    /// </summary>
    internal static void ApplyGraphicsOverride()
    {
        var spec = Environment.GetEnvironmentVariable(GraphicsOverride.Variable);
        if (string.IsNullOrWhiteSpace(spec))
            return;

        var rejected = new List<string>();
        GameSettings.Graphics = GraphicsOverride.Apply(GameSettings.Graphics, spec, RecommendedGraphics.Preset, rejected);
        GameSettings.PickedPreset = GraphicsPresets.Matching(GameSettings.Graphics);
        LeafStyle.Apply(GameSettings.Leaves, null);
        if (rejected.Count > 0)
            Log.WriteLine($"Ignoring {GraphicsOverride.Variable} tokens: {string.Join(", ", rejected)}");
        Log.WriteLine($"Graphics: {GraphicsOverride.Variable}=\"{spec}\" -> {GameSettings.Graphics}");
    }

    // The graphics options the arms build on, and the arm whose options are in
    private GraphicsOptions? armBase;
    private int appliedArm = -1;

    /// <summary>
    /// Dev override: puts in the graphics options of the frame's VOXEL_ARMS arm (<see cref="FrameArms"/>) when it
    /// changed since the last frame. An option that rebuilds something (leaf style, render scale) costs that rebuild on
    /// every switch, so arms are for options read per frame.
    /// </summary>
    internal void ApplyGraphicsArm()
    {
        if (!FrameArms.Enabled || FrameArms.Current == appliedArm) return;
        appliedArm = FrameArms.Current;
        var spec = FrameArms.Specs[appliedArm];
        if (spec.Length == 0) return;

        var from = armBase ??= GameSettings.Graphics;
        var rejected = new List<string>();
        GameSettings.Graphics = GraphicsOverride.Apply(from, spec, RecommendedGraphics.Preset, rejected);
        if (rejected.Count > 0) throw new InvalidOperationException($"VOXEL_ARMS has unknown tokens: {string.Join(", ", rejected)}");
    }

    internal static double? ParseTimeOffset(string? timeOverride)
    {
        if (string.IsNullOrWhiteSpace(timeOverride))
            return null;

        if (double.TryParse(timeOverride.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture,
                out var offset) && double.IsFinite(offset))
            return offset;

        Log.WriteLine(
            $"Ignoring {TimeOffsetVariable}=\"{timeOverride}\": expected a number of seconds, e.g. 150");
        return null;
    }

    /// <summary>
    /// The X debug line: FPS and camera state five times a second plus one profiler snapshot a
    /// second. Shared by the interactive and the scripted update paths, so a VOXEL_DEBUG run logs
    /// the same numbers a player would see.
    /// </summary>
    internal void LogDebugLine(double deltaTime, World? world, RenderManager renderManager)
    {
        if (!debugEnabled) return;

        if (FrameProfiler.TryTakeSnapshotForConsole(out var profilerLine))
        {
            Log.WriteLine(profilerLine);
            Log.WriteLine(renderManager.DescribeMemory());
        }

        debugLogTimer += deltaTime;
        if (debugLogTimer < 0.2) return;

        // The camera line needs a world; the profiler snapshot above prints on every screen
        if (world == null)
        {
            debugLogTimer = 0;
            return;
        }

        var fps = deltaTime > 0 ? (int)(1 / deltaTime) : 0;
        var camera = world.Camera;
        var position = camera.Position;
        Log.WriteLine(
            $"FPS {fps} | Pos ({position.X:F2}, {position.Y:F2}, {position.Z:F2}) | Grounded {camera.IsGrounded} | Vy {camera.VerticalVelocity:F2} | Water {camera.IsInWater}/{camera.IsEyeInWater} | Move {camera.MovementFactor:F2} | Fly {camera.IsFlying}");
        debugLogTimer = 0;
    }
}
