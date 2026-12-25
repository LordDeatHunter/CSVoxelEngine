using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Simulation;

namespace VoxelEngine.Saves;

/// <summary>
/// What is in flight when a world saves, owned by <see cref="WorldPersistence"/>; main thread only. Primed TNT and
/// falling blocks are saved as they are (<see cref="EntitySaveData.PrimedTnt"/>, <see cref="EntitySaveData.FallingBlocks"/>)
/// and resume on load once their chunk is there, a cube burning the fuse it had left; a player's throw still in flight
/// and the loot a falling tree will drop are saved as loose drops where they are now, so neither the thrown item nor the
/// felled wood is lost (the tree's cells are already gone from the world). A mob's missile is not saved: it carries
/// nothing anyone owns. Entries whose chunk never loads are dropped with the mobs' restore timeout.
/// </summary>
/// <param name="thrown">The players' throws in flight (<c>ThrowAction.Thrown</c>), read at each capture.</param>
/// <param name="toppling">The felled trees still falling (<c>World.Toppling</c>), read at each capture.</param>
internal sealed class InFlightSaves(TntManager tnt, FallingBlockManager falling, IReadOnlyList<ThrownProjectile> thrown,
    IReadOnlyList<TopplingTree> toppling)
{
    private readonly List<EntitySaveData.PrimedTntData> _pendingTnt = [];
    private readonly List<EntitySaveData.FallingBlockData> _pendingFalling = [];
    private readonly List<(ushort Id, Vector3 Cell)> _treeLoot = [];

    /// <summary>Whether anything still waits for its chunk.</summary>
    internal bool HasPending => _pendingTnt.Count > 0 || _pendingFalling.Count > 0;

    /// <summary>Takes the saved cubes as pending, each waiting for its chunk (<see cref="RestorePending"/>).</summary>
    internal void Load(EntitySaveData? saved)
    {
        if (saved?.PrimedTnt != null)
            foreach (var cube in saved.PrimedTnt)
                if (cube != null) _pendingTnt.Add(cube);
        if (saved?.FallingBlocks != null)
            foreach (var cube in saved.FallingBlocks)
                if (cube != null) _pendingFalling.Add(cube);
    }

    /// <summary>
    /// Writes what is in flight into <paramref name="into"/>: the live and still-pending cubes, and, as loose drops
    /// appended to its drops, each player throw in flight and every falling tree's loot where it lies now (rolled
    /// afresh, the tree itself still drops its own when it lands, so this only matters to a load of this save).
    /// </summary>
    internal void Capture(EntitySaveData into)
    {
        var primed = new List<EntitySaveData.PrimedTntData>(_pendingTnt);
        foreach (var cube in tnt.Primed)
        {
            if (SaveNames.NameOf(cube.BlockId) is not { } name) continue;
            primed.Add(new EntitySaveData.PrimedTntData
            {
                Block = name, Position = Of(cube.Position), Velocity = Of(cube.Velocity),
                Fuse = cube.FuseDuration, FuseLeft = cube.FuseRemaining,
            });
        }
        var cubes = new List<EntitySaveData.FallingBlockData>(_pendingFalling);
        foreach (var cube in falling.Falling)
        {
            if (SaveNames.NameOf(cube.BlockId) is not { } name) continue;
            cubes.Add(new EntitySaveData.FallingBlockData
            {
                Block = name, Position = Of(cube.Position), Velocity = Of(cube.Velocity),
            });
        }
        into.PrimedTnt = primed;
        into.FallingBlocks = cubes;

        into.Drops ??= [];
        foreach (var projectile in thrown)
            if (!projectile.Conjured && SaveNames.NameOf(projectile.ItemId) is { } name)
                into.Drops.Add(new EntitySaveData.DropData
                    { Item = name, Position = Of(projectile.Position), Velocity = Of(projectile.Velocity) });
        foreach (var tree in toppling)
        {
            _treeLoot.Clear();
            tree.PeekDrops(_treeLoot);
            foreach (var (id, cell, count) in DropManager.PilesWithin(_treeLoot, SimulationConfig.FellPileReachBlocks))
                if (SaveNames.NameOf(id) is { } name)
                    into.Drops.Add(new EntitySaveData.DropData
                        { Item = name, Position = Of(cell + new Vector3(0.5f)), Velocity = [0f, 0f, 0f],
                            Count = count > 1 ? count : null });
        }
        _treeLoot.Clear();
    }

    /// <summary>
    /// Resumes every pending cube whose chunk is loaded (<paramref name="chunks"/>); with <paramref name="expired"/>
    /// (the restore timeout passed) the rest are dropped. Returns how many entries could not be restored (an unknown
    /// block name, no position) or were dropped.
    /// </summary>
    internal int RestorePending(ChunkManager chunks, bool expired)
    {
        var dropped = 0;
        for (var i = _pendingTnt.Count - 1; i >= 0; i--)
        {
            var data = _pendingTnt[i];
            if (!SaveNames.TryResolve(data.Block, out var id) || data.Position is not { Length: 3 })
            {
                dropped++;
                _pendingTnt.RemoveAt(i);
                continue;
            }
            var position = ToVector(data.Position);
            if (!IsLoaded(chunks, position)) continue;
            var fuse = data.Fuse is { } whole && float.IsFinite(whole) && whole > 0f ? whole : TntManager.PlayerFuseSeconds;
            var left = data.FuseLeft is { } rest && float.IsFinite(rest) ? Math.Clamp(rest, 0f, fuse) : fuse;
            var cube = PrimedTnt.Mirror(position, id, fuse, left);
            cube.MirrorSetState(position, left, ToVector(data.Velocity));
            tnt.AddRestored(cube);
            _pendingTnt.RemoveAt(i);
        }
        for (var i = _pendingFalling.Count - 1; i >= 0; i--)
        {
            var data = _pendingFalling[i];
            if (!SaveNames.TryResolve(data.Block, out var id) || data.Position is not { Length: 3 })
            {
                dropped++;
                _pendingFalling.RemoveAt(i);
                continue;
            }
            var position = ToVector(data.Position);
            if (!IsLoaded(chunks, position)) continue;
            var cube = new FallingBlock(position, id);
            cube.MirrorSetState(position, ToVector(data.Velocity));
            falling.AddRestored(cube);
            _pendingFalling.RemoveAt(i);
        }
        if (!expired) return dropped;
        dropped += _pendingTnt.Count + _pendingFalling.Count;
        _pendingTnt.Clear();
        _pendingFalling.Clear();
        return dropped;
    }

    private static bool IsLoaded(ChunkManager chunks, Vector3 position) =>
        chunks.ChunkAt(MathUtils.FloorToInt(position.X), MathUtils.FloorToInt(position.Y), MathUtils.FloorToInt(position.Z))
        != null;

    private static float[] Of(Vector3 v) => [v.X, v.Y, v.Z];

    private static Vector3 ToVector(float[]? v) =>
        v is { Length: 3 } && float.IsFinite(v[0]) && float.IsFinite(v[1]) && float.IsFinite(v[2])
            ? new Vector3(v[0], v[1], v[2])
            : Vector3.Zero;
}
