using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Juice;

namespace VoxelEngine.Particles;

/// <summary>
/// The cosmetic show of the Lost Garden's room mobs, played from the cues their own bodies give
/// (<see cref="GardenMob.TakeCues"/>), so the authoritative world and a client's mirror show the same with no wire of its
/// own: a statue's stone cracks, steps and slams, a thornling bursts out of its bush and leaps, a bloom and a spore shoot,
/// a boar paws, bellows into its charge and crashes. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class GardenMobEffects(World world, BlockDebrisSystem debris)
{
    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye)
    {
        var mobs = world.Populations.GardenMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            var cues = mob.TakeCues();
            if (cues == GardenCue.None) continue;
            var distance = Vector3.Distance(mob.Position, eye);
            if (distance <= GardenMobConfig.EffectRangeBlocks) Show(mob, cues, distance);
        }
    }

    private void Show(GardenMob mob, GardenCue cues, float distance)
    {
        var front = mob.Position + mob.FacingDirection * mob.BodyHalfExtent;
        var ground = mob.Feet + new Vector3(0f, 0.15f, 0f);

        if (cues.HasFlag(GardenCue.Crack))
        {
            debris.Spark(mob.Position, GardenMobConfig.StoneChipColor, mob.BodyHalfExtent, 14, 2.6f, 0.09f);
            Sound(SfxLibrary.StatueWakeGroup, mob);
        }
        if (cues.HasFlag(GardenCue.Step))
        {
            debris.Spark(ground, GardenMobConfig.StoneChipColor, mob.BodyHalfExtent, 8, 2f, 0.08f);
            Sound(SfxLibrary.StatueStepGroup, mob);
            Shake(GardenMobConfig.StepShakeStrength, distance);
        }
        if (cues.HasFlag(GardenCue.Swing)) Sound(SwingOf(mob), mob);
        if (cues.HasFlag(GardenCue.Slam))
        {
            debris.Spark(ground, GardenMobConfig.StoneChipColor, GardenMobConfig.StatueSlamRadius * 0.6f, 26, 4.5f, 0.12f);
            debris.Spark(ground, GardenMobConfig.EarthChipColor, GardenMobConfig.StatueSlamRadius * 0.6f, 16, 3.5f, 0.1f);
            Sound(SfxLibrary.StatueSlamGroup, mob);
            Shake(GardenMobConfig.SlamShakeStrength, distance);
        }
        if (cues.HasFlag(GardenCue.Burst))
        {
            debris.Spark(ground, GardenMobConfig.LeafChipColor, mob.BodyHalfExtent, 12, 3f, 0.08f);
            debris.Spark(ground, GardenMobConfig.EarthChipColor, mob.BodyHalfExtent, 8, 2.5f, 0.08f);
            Sound(SfxLibrary.ThornlingBurstGroup, mob);
        }
        if (cues.HasFlag(GardenCue.Leap)) Sound(SfxLibrary.ThornlingLeapGroup, mob);
        if (cues.HasFlag(GardenCue.Shoot)) ShowShot(mob);
        if (cues.HasFlag(GardenCue.Shut)) Sound(SfxLibrary.SpitterShutGroup, mob);
        if (cues.HasFlag(GardenCue.Paw))
        {
            debris.Spark(ground + mob.FacingDirection * mob.BodyHalfExtent, GardenMobConfig.EarthChipColor, 0.25f, 7, 2.6f, 0.08f);
            Sound(SfxLibrary.BoarPawGroup, mob);
        }
        if (cues.HasFlag(GardenCue.Charge)) Sound(SfxLibrary.MossBoarBellowGroup, mob);
        if (cues.HasFlag(GardenCue.Stun))
        {
            debris.Spark(front, GardenMobConfig.StoneChipColor, mob.BodyHalfExtent, 16, 3.5f, 0.1f);
            Sound(SfxLibrary.BoarCrashGroup, mob);
            Shake(GardenMobConfig.BoarStunShakeStrength, distance);
        }
    }

    private void ShowShot(GardenMob mob)
    {
        if (mob is SpitterBloom bloom)
        {
            debris.Spark(bloom.MouthPoint, GardenMobConfig.PetalChipColor, 0.2f, 6, 2.2f, 0.07f);
            Sound(SfxLibrary.SpitterSpitGroup, mob);
        }
        else if (mob is DriftSpore spore)
        {
            debris.Spark(spore.MouthPoint, GardenMobConfig.GlowChipColor, 0.15f, 5, 1.8f, 0.06f);
            Sound(SfxLibrary.SporeShootGroup, mob);
        }
    }

    private static string SwingOf(GardenMob mob) => mob switch
    {
        WokenStatue => SfxLibrary.StatueSwingGroup,
        MossBoar => SfxLibrary.BoarGoreGroup,
        _ => SfxLibrary.ThornlingSwipeGroup,
    };

    private void Sound(string group, GardenMob mob) => world.Sounds.PlayAt(group, mob.Position);

    private void Shake(float strength, float distance) => world.Camera.AddShake(ShakeFalloff.Trauma(strength,
        GardenMobConfig.ShakeNearBlocks, GardenMobConfig.ShakeRangeBlocks, distance));
}
