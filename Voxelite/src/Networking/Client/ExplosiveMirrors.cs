using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Explosives;

namespace VoxelEngine.Networking.Client;

/// <summary>
/// A client's copies of everything the server has a fuse burning on: the primed blocks and the lit sticks, each kept by
/// network id across snapshots so its flash and its flight go on evenly, and handed to the client's own
/// <see cref="ExplosionManager"/>, which only moves and draws them. A stick this client threw is shown the moment it leaves
/// the hand (<see cref="Predict"/>) and becomes the server's copy of it when that first turns up. Main thread only.
/// </summary>
internal sealed class ExplosiveMirrors(ExplosionManager explosions)
{
    private readonly Dictionary<int, PrimedBlock> _blocks = [];
    private readonly Dictionary<int, LitStick> _sticks = [];
    // This client's own throws the server has not listed yet, oldest first
    private readonly List<LitStick> _predicted = [];
    private readonly HashSet<int> _seen = [];

    /// <summary>Shows a stick this client just threw, ahead of the server's answer.</summary>
    internal void Predict(LitStick stick)
    {
        _predicted.Add(stick);
        HandOver();
    }

    /// <summary>Takes back the stick that predicted intent <paramref name="seq"/>, which the server refused.</summary>
    internal void DropRefused(int seq)
    {
        if (seq != 0 && _predicted.RemoveAll(stick => stick.IntentSeq == seq) > 0) HandOver();
    }

    /// <summary>Takes a server snapshot: what is listed moves to where the server has it, what is not has gone off or out.</summary>
    /// <param name="entities">The whole snapshot; only the primed blocks and lit sticks are read.</param>
    /// <param name="selfId">This client's own player id, whose sticks it already flies.</param>
    internal void Apply(IReadOnlyList<NetEntity> entities, int selfId)
    {
        _seen.Clear();
        foreach (var entity in entities)
        {
            if (entity.Kind == NetEntityKind.PrimedBlock) ApplyBlock(entity);
            else if (entity.Kind == NetEntityKind.LitStick) ApplyStick(entity, selfId);
        }
        Forget(_blocks);
        Forget(_sticks);
        // One the server never listed went out or off before it could
        _predicted.RemoveAll(static stick =>
            stick.Charge.FuseSeconds - stick.FuseRemaining > ExplosionConfig.StickPredictSeconds);
        HandOver();
    }

    // Milliseconds on the wire; a fuse is never shorter than what is left of it, so a bad pair cannot divide the flash
    // by zero
    private void ApplyBlock(in NetEntity entity)
    {
        var duration = Math.Max(entity.Ammo, 1) / 1000f;
        var remaining = Math.Clamp(entity.Health, 0, Math.Max(entity.Ammo, 1)) / 1000f;
        _seen.Add(entity.Id);
        if (!_blocks.TryGetValue(entity.Id, out var block))
        {
            // It never goes off here, so all it needs of its charge is the radius, which tells how full a barrel is
            var charge = new ExplosiveProfile(entity.Yaw, 0, duration);
            _blocks[entity.Id] = block = new PrimedBlock(entity.Position, BlockTables.RequireAssigned(entity.ItemId), charge, duration, remaining);
        }
        block.MirrorSetState(entity.Position, remaining, entity.Velocity);
    }

    private void ApplyStick(in NetEntity entity, int selfId)
    {
        var id = BlockTables.RequireAssigned(entity.ItemId);
        if (ItemRegistry.TryGet(id)?.Explosive is not { } charge) return;
        var remaining = Math.Max(entity.Health, 0) / 1000f;
        _seen.Add(entity.Id);
        if (!_sticks.TryGetValue(entity.Id, out var stick))
        {
            stick = TakePredicted(id, entity.Ammo != 0 && entity.Ammo == selfId)
                    ?? new LitStick(id, charge, entity.Position, entity.Velocity, remaining);
            _sticks[entity.Id] = stick;
        }
        stick.MirrorSetState(entity.Position, entity.Velocity, remaining);
    }

    private LitStick? TakePredicted(ushort itemId, bool own)
    {
        var at = own ? _predicted.FindIndex(stick => stick.ItemId == itemId) : -1;
        if (at < 0) return null;
        var stick = _predicted[at];
        _predicted.RemoveAt(at);
        return stick;
    }

    private void Forget<T>(Dictionary<int, T> mirrors)
    {
        foreach (var id in mirrors.Keys)
            if (!_seen.Contains(id)) mirrors.Remove(id);
    }

    private void HandOver() => explosions.ReplaceMirrors(_blocks.Values, [.. _sticks.Values, .. _predicted]);
}
