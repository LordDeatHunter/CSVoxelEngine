using System.Collections.Generic;
using Voxelite.Entities;
using Voxelite.Entities.Goblins;
using Voxelite.Entities.Slimes;
using Voxelite.Player;
using Voxelite.Simulation;
using Voxelite.Simulation.Explosives;

namespace Voxelite.Rendering;

/// <summary>
/// The live entities <see cref="ReflectionPass.RenderReflection"/> may draw into the water mirror,
/// handed over in one bundle so the mirror pass can filter them (near the eye, above the plane)
/// and feed their positions to the reuse cache's motion signal
/// (<see cref="ReflectionReuse.EntitiesMoved"/>). The lists are the world's own, read only; <c>Rigged</c> holds every
/// clip-animated kind's list (realm, cave and tower mobs, the Skeleton King, wildlife), drawn like the entity pass draws them.
/// </summary>
public readonly record struct ReflectionEntities(
    IReadOnlyList<ItemDrop> Drops,
    IReadOnlyList<ThrownProjectile> Thrown,
    ExplosionManager Explosions,
    IReadOnlyList<FallingBlock> Falling,
    IReadOnlyList<Slime> Slimes,
    IReadOnlyList<Goblin> Goblins,
    IReadOnlyList<TopplingTree> Toppling,
    PlayerModel? Player,
    IReadOnlyList<IReadOnlyList<RiggedMob>>? Rigged = null);
