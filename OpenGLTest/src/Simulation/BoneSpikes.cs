using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation;

/// <summary>
/// The bone-breaker's spikes (plans/PROGRESSION.md PR-8): a shrapnel fragment that comes down stays stuck in the ground
/// as a <c>bone</c> drop (<see cref="DropManager.SpawnStuck"/>, so the drop renderer, saves and the wire show it with
/// nothing new) that no one can pick up while it stands. A mob whose body touches it takes
/// <see cref="ShrapnelConfig.SpikeDamage"/> at most once per <see cref="ShrapnelConfig.SpikeHitCooldownSeconds"/>,
/// credited to the player whose blow threw it; it never hurts a player. A spike breaks once it dealt
/// <see cref="ShrapnelConfig.SpikeDurability"/> or crumbles after <see cref="ShrapnelConfig.SpikeLifeSeconds"/>, and
/// its drop is removed either way. Owned by <see cref="BoneShrapnel"/>, authoritative worlds only; main thread only.
/// </summary>
internal sealed class BoneSpikes(World world, ChunkManager chunks, ushort boneId)
{
    private readonly List<Spike> _spikes = [];

    /// <summary>The spikes standing, for tests and diagnostics.</summary>
    internal int Count => _spikes.Count;

    /// <summary>Plants a spike where a fragment stopped at <paramref name="position"/> heading along
    /// <paramref name="heading"/>: in the terrain it struck when it <paramref name="landed"/>, else on the first ground
    /// within <see cref="ShrapnelConfig.SpikeGroundSearchBlocks"/> under it, point down; nothing over a drop.</summary>
    internal void Plant(Vector3 position, Vector3 heading, bool landed, PlayerHealth? striker)
    {
        if (!landed)
        {
            if (!TryGround(position, out var ground)) return;
            position = ground;
            heading = -Vector3.UnitY;
        }
        if (_spikes.Count >= ShrapnelConfig.MaxSpikes) Remove(0);
        var drop = world.DropSpawner.SpawnStuck(boneId, position, heading,
            pickupDelaySeconds: ShrapnelConfig.SpikeLifeSeconds + 1f);
        if (drop != null)
            _spikes.Add(new Spike(drop, striker));
    }

    /// <summary>Ages every spike and bills the mobs touching one; a spent or worn-out spike is removed with its drop.</summary>
    internal void Update(float deltaTime, IReadOnlyList<Mob> mobs)
    {
        for (var i = _spikes.Count - 1; i >= 0; i--)
        {
            var spike = _spikes[i];
            spike.Age += deltaTime;
            for (var m = 0; m < mobs.Count && spike.DamageLeft > 0; m++)
            {
                var mob = mobs[m];
                if (mob.IsDead || !mob.OverlapsBox(spike.Drop.Position, ShrapnelConfig.SpikeHalfExtent)
                    || (spike.LastHit.TryGetValue(mob, out var at) && spike.Age - at < ShrapnelConfig.SpikeHitCooldownSeconds))
                    continue;
                spike.LastHit[mob] = spike.Age;
                world.Strikes.StrikeMob(mob, ShrapnelConfig.SpikeDamage, spike.Drop.Position, spike.Striker);
                spike.DamageLeft -= ShrapnelConfig.SpikeDamage;
            }
            if (spike.Age >= ShrapnelConfig.SpikeLifeSeconds || spike.DamageLeft <= 0) Remove(i);
        }
    }

    private void Remove(int index)
    {
        world.DropSpawner.Remove(_spikes[index].Drop);
        _spikes.RemoveAt(index);
    }

    // The top of the first solid cell under a point, within the search depth
    private bool TryGround(Vector3 position, out Vector3 ground)
    {
        var (x, y, z) = position.BlockCell();
        for (var dy = 0; dy <= ShrapnelConfig.SpikeGroundSearchBlocks; dy++)
        {
            if (!chunks.TryGetCell(x, y - dy, z, out var id, out _)) break;
            if (!BlockType.IsSolid(id)) continue;
            ground = new Vector3(position.X, y - dy + 1f, position.Z);
            return true;
        }
        ground = default;
        return false;
    }

    private sealed class Spike(ItemDrop drop, PlayerHealth? striker)
    {
        internal ItemDrop Drop { get; } = drop;
        internal PlayerHealth? Striker { get; } = striker;
        internal float Age;
        internal int DamageLeft = ShrapnelConfig.SpikeDurability;

        /// <summary>When (in the spike's <see cref="Age"/>) it last hurt each mob.</summary>
        internal Dictionary<Mob, float> LastHit { get; } = new();
    }
}
