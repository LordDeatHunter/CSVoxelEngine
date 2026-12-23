using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Juice;
using VoxelEngine.Particles.Heave;

namespace VoxelEngine.Particles;

/// <summary>
/// The cosmetic show of the frost lands' mobs, played from what the bodies themselves report, so the authoritative
/// world and a client's mirror show the same with no wire of its own: a yeti's slam (<see cref="Yeti.TryTakeSlamLanded"/>)
/// heaves the ground, throws up snow and jolts a camera near it; its roar (<see cref="Yeti.TryTakeRoarShown"/>) breathes
/// frost and sounds; and each of its boulders (a projectile in the world's draw list on both sides) bursts into chips
/// of packed snow where it ends, which is seen when it leaves the draw list. Never built on a headless server. Main
/// thread only.
/// </summary>
internal sealed class FrostMobEffects(World world, BlockDebrisSystem debris, ChunkManager chunks, GroundHeave heave,
    IReadOnlyList<ThrownProjectile> projectiles)
{
    private readonly ushort _boulderId = ContentRegistry.RequireItem(Yeti.BoulderItemName).Id;
    private List<ThrownProjectile> _flying = [];
    private List<ThrownProjectile> _stillFlying = [];

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye)
    {
        var animals = world.Wildlife;
        for (var i = 0; i < animals.Count; i++)
        {
            if (animals[i] is not Yeti yeti) continue;
            var near = Vector3.Distance(yeti.Position, eye) <= YetiConfig.EffectRangeBlocks;
            if (yeti.TryTakeSlamLanded(out var strike) && near) Slam(strike, eye);
            if (yeti.TryTakeRoarShown() && near) Roar(yeti);
        }

        _stillFlying.Clear();
        for (var i = 0; i < projectiles.Count; i++)
            if (projectiles[i].ItemId == _boulderId) _stillFlying.Add(projectiles[i]);
        for (var i = 0; i < _flying.Count; i++)
            if (!_stillFlying.Contains(_flying[i])) Burst(_flying[i].Position, eye);
        (_flying, _stillFlying) = (_stillFlying, _flying);
    }

    private void Slam(Vector3 strike, Vector3 eye)
    {
        heave.Raise(chunks, strike);
        debris.Spark(strike + new Vector3(0f, 0.25f, 0f), YetiConfig.SnowChipColor, YetiConfig.SlamRadiusBlocks * 0.5f,
            YetiConfig.SlamChipCount, 5f, 0.14f);
        world.Camera.AddShake(ShakeFalloff.Trauma(YetiConfig.SlamShakeStrength, YetiConfig.SlamShakeNearBlocks,
            YetiConfig.SlamShakeRangeBlocks, Vector3.Distance(strike, eye)));
        world.Sounds.PlayAt(SlamSound, strike);
    }

    // The breath leaves the mouth: in front of the head, which sits at the top of the body
    private void Roar(Yeti yeti)
    {
        var mouth = yeti.Position + new Vector3(0f, yeti.BodyHalfHeight * 0.6f, 0f) + yeti.FacingDirection * 1.1f;
        debris.Spark(mouth, YetiConfig.ShockRingColor, 0.5f, YetiConfig.RoarChipCount, 3.5f, 0.1f);
        world.Sounds.PlayAt(RoarSound, yeti.Position);
    }

    private void Burst(Vector3 at, Vector3 eye)
    {
        debris.Spark(at, YetiConfig.SnowChipColor, YetiConfig.BoulderTouchHalfExtent, YetiConfig.BoulderChipCount, 4f, 0.13f);
        world.Camera.AddShake(ShakeFalloff.Trauma(YetiConfig.BoulderShakeStrength, YetiConfig.SlamShakeNearBlocks,
            YetiConfig.SlamShakeRangeBlocks, Vector3.Distance(at, eye)));
        world.Sounds.PlayAt(BurstSound, at);
    }

    // Existing sounds standing in until the yeti has its own (see the wanted list in docs/agents/realm-mobs.md)
    private const string SlamSound = "land_stone";
    private const string RoarSound = SfxLibrary.DireBoarAmbientGroup;
    private const string BurstSound = "break_stone";
}
