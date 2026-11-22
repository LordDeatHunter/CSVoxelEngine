using System;
using System.Numerics;

namespace VoxelEngine.Entities.TowerMobs;

/// <summary>
/// One Skeleton King bone rain (plans/PROGRESSION.md PR-9), GL-free: <see cref="MobConfig.SkeletonKingRainPoints"/>
/// spots marked on the roof around the king's home for <see cref="MobConfig.SkeletonKingRainDelaySeconds"/>, then bones
/// fall on them. The spots come from the king's home and its attack count (a seed both the server and a client's mirror
/// know), so the mirror marks the same ones.
/// </summary>
public sealed class BoneRain
{
    private float _age;
    private bool _fell;

    /// <summary>Marks the spots of a rain from a king at home <paramref name="home"/> (its feet) whose attack count is
    /// <paramref name="seed"/>: rings round the home at random angles and distances out to the rain radius.</summary>
    public BoneRain(Vector3 home, int seed)
    {
        var random = new Random(seed);
        Points = new Vector3[MobConfig.SkeletonKingRainPoints];
        for (var i = 0; i < Points.Length; i++)
        {
            var angle = MathF.Tau * (i + (float)random.NextDouble()) / Points.Length;
            var radius = MobConfig.SkeletonKingRainRadius * MathF.Sqrt((float)random.NextDouble());
            var (sin, cos) = MathF.SinCos(angle);
            Points[i] = home + new Vector3(cos * radius, 0f, sin * radius);
        }
    }

    /// <summary>The marked spots, at the home's feet level.</summary>
    public Vector3[] Points { get; }

    /// <summary>How far the marking is, 0..1 (1 when the bones fall).</summary>
    public float Marking01 => Math.Clamp(_age / MobConfig.SkeletonKingRainDelaySeconds, 0f, 1f);

    /// <summary>Whether the bones have fallen.</summary>
    public bool Done => _fell;

    /// <summary>Ages it by <paramref name="dt"/>; true once, on the step the bones fall.</summary>
    public bool Tick(float dt)
    {
        _age += Math.Max(0f, dt);
        if (_fell || _age < MobConfig.SkeletonKingRainDelaySeconds) return false;
        _fell = true;
        return true;
    }
}
