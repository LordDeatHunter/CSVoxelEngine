using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.Simulation.Dinosaurs;

/// <summary>
/// The wild dinosaurs on foot roam the underground jungle: every <see cref="DinosaurSpawnConfig.RoamSeconds"/> each group moves
/// the place it strolls about (<see cref="Mob.WanderAnchor"/>) to other open ground of the land. Whoever stands near one of its
/// kind goes along with it. The T-rex stays at its lair, and the flyers wheel by themselves. Authoritative side; main thread only.
/// </summary>
internal sealed class DinosaurRoam
{
    private readonly List<Animal> _moved = [];
    private float _moveIn = DinosaurSpawnConfig.RoamSeconds;

    /// <summary>One frame over the wild animals <paramref name="mobs"/>.</summary>
    public void Update(float deltaTime, IReadOnlyList<Animal> mobs)
    {
        _moveIn -= deltaTime;
        if (_moveIn > 0f) return;
        _moveIn = DinosaurSpawnConfig.RoamSeconds;

        _moved.Clear();
        foreach (var mob in mobs)
        {
            if (!mob.Type.IsDinosaur || mob is TRex || mob.IsDying || mob.IsTamed || WildlifeSpecies.Flies(mob.Kind)) continue;
            mob.WanderAnchor = MateOf(mob)?.WanderAnchor ?? NextGround(mob.Position) ?? mob.WanderAnchor;
            _moved.Add(mob);
        }
    }

    // One of its kind near it that has already moved on this time
    private Animal? MateOf(Animal mob)
    {
        const float range = DinosaurSpawnConfig.RoamGroupBlocks * DinosaurSpawnConfig.RoamGroupBlocks;
        foreach (var other in _moved)
            if (other.Kind == mob.Kind && Vector3.DistanceSquared(other.Position, mob.Position) <= range) return other;
        return null;
    }

    // Open ground of the land some way off, or null for none near (outside the land there is none)
    private static Vector3? NextGround(Vector3 from)
    {
        for (var tries = 0; tries < DinosaurSpawnConfig.RoamTries; tries++)
        {
            MobSpawner.RingColumn(new SpawnOrigin(from, Vector3.Zero), DinosaurSpawnConfig.RoamMinBlocks,
                DinosaurSpawnConfig.RoamMaxBlocks, out var x, out var z);
            var floor = UnderJungleLand.ColumnAt(x, z).Floor;
            if (DinosaurSpawns.IsJungleBelowFloor(x, floor - 1, z)) return new Vector3(x + 0.5f, floor, z + 0.5f);
        }
        return null;
    }
}
