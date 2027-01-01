using System;
using Silk.NET.Maths;
using VoxelEngine.Settings;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering;

/// <summary>
/// Picks the size the world renders at from the Render Scale option (<see cref="GameSettings.RenderScale"/>): a fixed
/// level's share of the window, or Auto's (<see cref="AutoRenderScale"/>), which <see cref="GpuPassTimer"/> feeds each
/// timed frame's GPU time against the frame budget (the Max FPS cap, or
/// <see cref="PostProcessConfig.AutoRenderScaleTargetFps"/> uncapped). <see cref="RenderManager.BeginFrame"/> asks for
/// the frame's size before anything draws. Client-side rendering only. Render thread only.
/// </summary>
internal sealed class RenderScaler
{
    private readonly AutoRenderScale _auto = new();
    private int _level = -1;

    /// <summary>One timed frame's GPU time in ms (<see cref="GpuPassTimer"/>'s callback); only Auto listens.</summary>
    internal void OnFrameGpuMs(double gpuMs)
    {
        if (_level == RenderScales.Auto)
            _auto.Sample(gpuMs, BudgetMs());
    }

    /// <summary>The scale the frame about to start renders at; a change of level starts Auto over at full scale.</summary>
    internal float Scale()
    {
        var level = GameSettings.RenderScale;
        if (level != _level)
        {
            _level = level;
            _auto.Reset();
        }
        return RenderScales.FixedScale(level) ?? _auto.Scale;
    }

    /// <summary>The render size for a window of <paramref name="output"/> pixels at <paramref name="scale"/>.</summary>
    internal static Vector2D<int> RenderSize(Vector2D<int> output, float scale) =>
        new(RenderScales.RenderLength(output.X, scale), RenderScales.RenderLength(output.Y, scale));

    // The GPU time one frame may take: the frame cap's period, or the Auto target's uncapped
    private static double BudgetMs()
    {
        var cap = GameSettings.MaxFpsOptions[Math.Clamp(GameSettings.MaxFpsIndex, 0, GameSettings.MaxFpsOptions.Length - 1)];
        return 1000.0 / (cap > 0 ? cap : PostProcessConfig.AutoRenderScaleTargetFps);
    }
}
