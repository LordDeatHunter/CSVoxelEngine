using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Juice;
using VoxelEngine.Particles.Heave;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of the Skeleton King's fight, played from what a body itself reports, so the authoritative world and a
/// client's mirror show the same with no wire of its own: a winding-up attack's ground (<see cref="SkeletonKing.Telegraph"/>)
/// shivers until the blow lands, under its ground marks; the club, landed (<see cref="SkeletonKing.TryTakeSlamLanded"/>),
/// heaves the ground round the strike; every spike of an eruption or a cage throws up the ground, bone-white chips, a small
/// jolt and a sound, and a rain is heard coming down; a warded king sheds chips. The sounds of his body and club are his
/// entity file's <c>voice</c>. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class SkeletonKingEffects(World world, BlockDebrisSystem debris, ChunkManager chunks, GroundHeave heave)
{
    private float _chipDebt;
    private float _untilBurst;

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye, float deltaTime)
    {
        _untilBurst -= deltaTime;
        var kings = world.Populations.SkeletonKings;
        for (var i = 0; i < kings.Count; i++)
        {
            var king = kings[i];
            var landed = king.TryTakeSlamLanded(out var strike);
            if (Vector3.Distance(king.Position, eye) > JuiceConfig.SlamHeaveEffectRangeBlocks) continue;
            if (king.TryTakeTelegraphStarted()) heave.Tremble(chunks, king.Telegraph, king.TelegraphLeft);
            foreach (var burst in king.NewBursts) Spike(burst, eye);
            Sound(king, eye);
            ShedChips(king, deltaTime);
            if (!landed) continue;
            heave.Raise(chunks, strike);
            Shake(JuiceConfig.SlamShakeStrength, strike, eye);
        }
    }

    private void Spike(Vector3 at, Vector3 eye)
    {
        heave.Spike(chunks, at);
        debris.Spark(at + new Vector3(0f, 0.3f, 0f), ShrapnelConfig.BurstSparkColor, 0.6f, 14, 6f, 0.14f);
        Shake(JuiceConfig.EruptionShakeStrength, at, eye);
    }

    // An eruption's lines run as a row of bursts, the nearest of the moment heard and never two at once; a cage goes up as
    // one, and a rain is heard where it comes down nearest
    private void Sound(SkeletonKing king, Vector3 eye)
    {
        if (king.EruptionBurstCount > 0 && _untilBurst <= 0f)
        {
            _untilBurst = JuiceConfig.KingBurstSoundSeconds;
            world.Sounds.PlayAt(SfxLibrary.KingBurstGroup, Nearest(king.NewBursts, king.EruptionBurstCount, eye));
        }
        if (king.BurstCage is { } cage) world.Sounds.PlayAt(SfxLibrary.KingCageGroup, cage.Center);
        if (king.FallenRain is { } rain) world.Sounds.PlayAt(SfxLibrary.KingRainGroup, Nearest(rain.Points, rain.Points.Length, eye));
    }

    private static Vector3 Nearest(IReadOnlyList<Vector3> points, int count, Vector3 eye)
    {
        var nearest = points[0];
        for (var i = 1; i < count; i++)
            if (Vector3.DistanceSquared(points[i], eye) < Vector3.DistanceSquared(nearest, eye)) nearest = points[i];
        return nearest;
    }

    private void ShedChips(SkeletonKing king, float deltaTime)
    {
        _chipDebt += deltaTime * JuiceConfig.KingChipsPerSecond;
        var chips = (int)_chipDebt;
        _chipDebt -= chips;
        if (chips > 0 && king.Warded)
            debris.Spark(king.Position, ShrapnelConfig.BurstSparkColor, king.BodyHalfExtent, chips, 1f, 0.06f);
    }

    private void Shake(float strength, Vector3 at, Vector3 eye) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, JuiceConfig.SlamShakeNearBlocks, JuiceConfig.SlamShakeRangeBlocks,
            Vector3.Distance(at, eye)));
}
