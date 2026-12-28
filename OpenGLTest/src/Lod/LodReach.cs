using System;

namespace VoxelEngine.Lod;

/// <summary>
/// How far the far LOD may reach while the GPU has no memory for more: endless until geometry does not fit, then short of
/// the farthest region, step by step, so the far land goes before anything near does. It comes back a little at a time once
/// nothing was short for a while. The main thread moves it, the LodGen workers read it. GL-free.
/// </summary>
internal sealed class LodReach
{
    private const float ShrinkFactor = 0.85f;
    private const float RegrowFactor = 1.2f;

    // Below this the far LOD is not worth keeping at all: the real chunks reach about as far
    private const float LeastBlocks = 192f;

    // The memory a step frees comes back to the pools a few frames later
    private const double SecondsPerStep = 0.25;
    private const double RegrowSeconds = 60;

    private volatile float _blocks = float.PositiveInfinity;
    private double _sinceShort = double.PositiveInfinity;

    /// <summary>The reach in blocks; infinite when nothing limits it, 0 when no region may stay.</summary>
    internal float Blocks => _blocks;

    /// <summary>Geometry did not fit: pulls the reach in past <paramref name="farthest"/>, the distance in blocks of the
    /// farthest region there is.</summary>
    internal void Shorten(float farthest)
    {
        if (_sinceShort < SecondsPerStep) return;
        _sinceShort = 0;
        var next = MathF.Min(_blocks, farthest) * ShrinkFactor;
        if (_blocks > 0) Log.WriteLine($"GPU memory is short: the far land now ends {(next < LeastBlocks ? "at the chunks" : $"at {next:F0} blocks")}");
        _blocks = next < LeastBlocks ? 0 : next;
    }

    internal void Advance(double seconds)
    {
        _sinceShort += seconds;
        if (float.IsPositiveInfinity(_blocks) || _sinceShort < RegrowSeconds) return;
        _sinceShort = SecondsPerStep;
        var next = MathF.Max(_blocks, LeastBlocks) * RegrowFactor;
        _blocks = next > LodRegion.Levels[LodRegion.DistantLevel].RegionRadius * LodRegion.Levels[LodRegion.DistantLevel].RegionBlocks
            ? float.PositiveInfinity : next;
    }

    internal void Reset()
    {
        _blocks = float.PositiveInfinity;
        _sinceShort = double.PositiveInfinity;
    }
}
