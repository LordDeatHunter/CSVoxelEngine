using System;
using System.Numerics;
using static VoxelEngine.Config.StationDisplayConfig;

namespace VoxelEngine.Juice;

/// <summary>
/// GL-free twin of a pool station's shaping (<see cref="Rendering.Actors.SmithingPasses"/>, a potter's table): one
/// lump of clay sits where the picked piece will be and gives itself up to it, shrinking as the piece grows out of it
/// in the same spot, so the table shows one lump becoming the piece rather than two things side by side. Every hit
/// eases the progress on instead of stepping it, squashes both flat and lets them stretch back, and throws off a few
/// bits of clay that arc out and land on the table. It reads only the hit count and the time since the last hit
/// (<see cref="Simulation.WorkStations.WorkHitPulses"/>), which a client mirrors, so every player sees the same.
/// </summary>
public static class ClayShaping
{
    /// <summary>The look of the work at one moment: the lump's and the piece's sizes in blocks (0 when not shown) and
    /// the share of its height both stand at (below 1 squashed, above 1 stretched; their width goes the other way).</summary>
    public readonly record struct Pose(float LumpSize, float PieceSize, float Height)
    {
        /// <summary>The share of its width a squashed or stretched shape spreads to, keeping its volume.</summary>
        public float Width => 1f / MathF.Sqrt(Height);
    }

    /// <summary>One bit of clay: where it is relative to the foot of the lump, its edge in blocks and its tumble in
    /// radians. A size of 0 is a bit not shown.</summary>
    public readonly record struct Bit(Vector3 Offset, float Size, float Spin);

    /// <summary>
    /// The share of the piece done, 0..1, as shown: <paramref name="hits"/> of <paramref name="totalHits"/>, eased on
    /// from the hit before over <see cref="HitSeconds"/> after a hit <paramref name="sinceHit"/> seconds ago. Never
    /// falls back as the hit settles.
    /// </summary>
    public static float Progress(int hits, int totalHits, float sinceHit)
    {
        if (totalHits <= 0) return 0f;
        var done = MathUtils.Clamp01(hits / (float)totalHits);
        if (hits <= 0 || !(sinceHit >= 0f) || sinceHit >= HitSeconds) return done;
        var before = MathUtils.Clamp01((hits - 1) / (float)totalHits);
        return MathUtils.Lerp(before, done, MathUtils.EaseOutCubic(sinceHit / HitSeconds));
    }

    /// <summary>
    /// The lump and the piece at <paramref name="progress"/> (<see cref="Progress"/>), <paramref name="sinceHit"/>
    /// seconds after the last hit. The lump starts whole and is gone at 1; the piece shows from the first progress on,
    /// growing to full at 1; between hits both stand at their own height.
    /// </summary>
    public static Pose At(float progress, float sinceHit)
    {
        progress = MathUtils.Clamp01(progress);
        var lump = LumpSize * MathF.Sqrt(1f - progress);
        var piece = progress > 0f ? PieceSize * MathUtils.Lerp(PieceStartScale, 1f, progress) : 0f;
        var height = 1f;
        if (sinceHit >= 0f && sinceHit < HitSeconds)
            height += Squash * MathUtils.SquashStretch(sinceHit / HitSeconds, SquashCycles);
        return new Pose(lump, piece, height);
    }

    /// <summary>
    /// Bit <paramref name="index"/> (of <see cref="Bits"/>) thrown off by hit number <paramref name="seed"/> (any value
    /// that changes from hit to hit and is the same on every client) <paramref name="sinceHit"/> seconds ago, from the
    /// edge of a lump <paramref name="radius"/> blocks wide: it flies out and up, falls back and lies on the table,
    /// shrinking away by the end of the hit. Before the hit and from <see cref="HitSeconds"/> on, none.
    /// </summary>
    public static Bit BitAt(int index, int seed, float sinceHit, float radius)
    {
        if (!(sinceHit >= 0f) || sinceHit >= HitSeconds) return default;
        var roll = Hash(index, seed);
        var angle = (index + roll) * MathF.Tau / Bits;
        var speed = BitSpeed * (0.5f + 0.5f * Hash(index + 31, seed));
        var outward = new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle));
        var t = sinceHit;
        var rise = MathF.Max(0f, BitLift * t - 0.5f * BitGravity * t * t);
        var offset = outward * (radius + speed * t) + new Vector3(0f, rise, 0f);
        var size = BitSize * (1f - MathUtils.EaseInCubic(t / HitSeconds));
        return new Bit(offset, size, (roll - 0.5f) * 12f * t);
    }

    // A repeatable 0..1 roll per bit and hit
    private static float Hash(int index, int seed)
    {
        var h = (uint)(index * 73856093) ^ (uint)(seed * 19349663) ^ 0x9E3779B9u;
        h ^= h >> 15;
        h *= 0x2C1B3C6Du;
        h ^= h >> 12;
        return (h & 0xFFFF) / 65535f;
    }
}
