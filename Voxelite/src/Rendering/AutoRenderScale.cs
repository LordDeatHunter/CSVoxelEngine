using System;
using VoxelEngine.Settings;

namespace VoxelEngine.Rendering;

/// <summary>
/// The Auto render scale (<see cref="RenderScales.Auto"/>): a GL-free controller fed the GPU's own time for whole
/// frames (<see cref="GpuPassTimer"/>'s summed pass queries) that picks the scale the next frames render at. It judges a
/// window of <see cref="PostProcessConfig.AutoRenderScaleWindow"/> samples at a time: over the budget it steps down at
/// once, by as much as the pixel count says it must (the GPU time taken as all per-pixel, so the step never
/// overshoots far), and only under <see cref="PostProcessConfig.AutoRenderScaleRaiseShare"/> of the budget does it step
/// back up, one <see cref="PostProcessConfig.AutoRenderScaleStep"/> per window, so a scene on the edge settles instead of
/// pumping. The scale moves in whole steps between <see cref="RenderScales.Min"/> and 1, which bounds how often the
/// targets are reallocated. Samples taken just after a change still carry frames of the old size, so the first window
/// after a change is dropped.
/// </summary>
public sealed class AutoRenderScale
{
    private double _sum;
    private int _count;
    private bool _settling;

    /// <summary>The scale to render at, in whole steps from <see cref="RenderScales.Min"/> to 1.</summary>
    public float Scale { get; private set; } = 1f;

    /// <summary>Starts over at full scale (a world opened, or Auto picked again).</summary>
    public void Reset()
    {
        Scale = 1f;
        _sum = 0;
        _count = 0;
        _settling = false;
    }

    /// <summary>Feeds one frame's GPU time against the frame budget (both in ms) and returns whether
    /// <see cref="Scale"/> changed.</summary>
    public bool Sample(double gpuMs, double budgetMs)
    {
        if (!(gpuMs > 0) || !(budgetMs > 0)) return false;
        _sum += gpuMs;
        if (++_count < PostProcessConfig.AutoRenderScaleWindow) return false;

        var mean = _sum / _count;
        _sum = 0;
        _count = 0;
        if (_settling)
        {
            _settling = false;
            return false;
        }

        var next = Next(Scale, mean, budgetMs);
        if (next == Scale) return false;
        Scale = next;
        _settling = true;
        return true;
    }

    // The scale after a window whose mean GPU time was meanMs against budgetMs
    internal static float Next(float scale, double meanMs, double budgetMs)
    {
        var step = PostProcessConfig.AutoRenderScaleStep;
        if (meanMs > budgetMs)
        {
            // Pixels scale with the square of the scale; shrink to the size that would fit if all of the time were
            // per pixel, at least one step
            var fit = scale * Math.Sqrt(budgetMs / meanMs);
            return (float)Math.Max(RenderScales.Min, Quantize(Math.Min(scale - step, fit), step));
        }
        if (meanMs < budgetMs * PostProcessConfig.AutoRenderScaleRaiseShare)
            return (float)Math.Min(1.0, Quantize(scale + step, step));
        return scale;
    }

    // value rounded down to a whole number of steps, with a little slack so float sums land on their step
    private static double Quantize(double value, double step) => Math.Floor(value / step + 1e-3) * step;
}
