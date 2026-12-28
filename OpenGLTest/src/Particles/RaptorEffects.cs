using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Simulation;

namespace VoxelEngine.Particles;

/// <summary>
/// The tell of a galeraptor's boulder: from the moment it has aimed until the talons open, the rock hanging overhead sheds
/// crumbs that rain down on the very spot it will fall on, so whoever stands there knows without looking up. Read from the
/// raptor's phase and position, which a client's mirror has too, so every player sees it. The boulder is heard breaking
/// up where it ends. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class RaptorEffects(BlockDebrisSystem debris, WorldSounds sounds, IReadOnlyList<ThrownProjectile> projectiles)
{
    private readonly ProjectileEnds _boulders = new(ContentRegistry.RequireItem(RaptorAttacks.BoulderItem).Id, projectiles);
    private readonly ushort _rockId = ContentRegistry.RequireItem(RaptorAttacks.BoulderItem).ThrowBlockId;
    private float _sinceCrumbs;

    /// <summary>One frame of every aiming raptor among <paramref name="mobs"/>, seen from <paramref name="eye"/>.</summary>
    internal void Update(float deltaTime, IReadOnlyList<SkyMob> mobs, Vector3 eye)
    {
        foreach (var boulder in _boulders.Take()) sounds.PlayAt(SfxLibrary.BoulderBurstGroup, boulder.Position);
        _sinceCrumbs += deltaTime;
        if (_sinceCrumbs < GaleraptorConfig.BoulderCrumbSeconds) return;
        _sinceCrumbs = 0f;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not Galeraptor { Phase: RaptorPhase.BoulderAim, IsDying: false } raptor
                || Vector3.Distance(raptor.Position, eye) > GaleraptorConfig.BoulderCrumbRangeBlocks) continue;
            var under = raptor.RockPoint - new Vector3(0f, GaleraptorConfig.BoulderHalfExtent, 0f);
            debris.Puff(under, under, _rockId, GaleraptorConfig.BoulderCrumbCount, GaleraptorConfig.BoulderCrumbSpeed,
                GaleraptorConfig.BoulderCrumbSize);
        }
    }
}
