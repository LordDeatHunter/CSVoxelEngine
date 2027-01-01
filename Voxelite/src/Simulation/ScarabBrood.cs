using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation;

/// <summary>
/// The giant scarabs a sandworm called out of the sand (<see cref="GiantScarab.IsSummoned"/>): they come out of the mounds
/// the worm marked, or out of its mouth while it stands (<see cref="Retch"/>), no more come while hardly any of the last lot
/// is dead, and they all dig in again once the worm is dead or gone. Authoritative side, main thread only.
/// </summary>
internal sealed class ScarabBrood
{
    private readonly List<GiantScarab> _scarabs = [];

    /// <summary>Puts one scarab, its body center at the given point, into the world; null when there is no room for it.
    /// Unset (a manager with no wildlife beside it) nobody answers the call.</summary>
    public Func<Vector3, GiantScarab?>? Summon { get; set; }

    /// <summary>Whether a call may bring more: hardly any of the last brood left.</summary>
    public bool CanCall
    {
        get
        {
            if (Summon == null) return false;
            _scarabs.RemoveAll(static scarab => scarab.IsDying || scarab.IsDead);
            return _scarabs.Count <= SandwormConfig.CallLeftOver;
        }
    }

    /// <summary>The scarabs come out of the mounds round <paramref name="center"/> (<see cref="ScarabMounds"/>), each on the
    /// ground there; a mound that is no open sand (a wall, water, an unloaded chunk) stays shut.</summary>
    public void Call(Vector3 center, float yaw, ChunkManager chunks)
    {
        if (Summon == null) return;
        for (var i = 0; i < SandwormConfig.CallScarabs; i++)
        {
            var mound = ScarabMounds.At(center, yaw, i);
            if (!TryFindSand(chunks, mound, out var feet)) continue;
            if (Summon(feet + new Vector3(0f, GiantScarabConfig.Height * 0.5f + 0.01f, 0f)) is { } scarab) _scarabs.Add(scarab);
        }
    }

    /// <summary>One scarab leaves the mouth at <paramref name="lips"/> for <paramref name="spot"/>; none when there is a wall in
    /// the way right there.</summary>
    public void Retch(Vector3 lips, Vector3 spot, ChunkManager chunks)
    {
        var (x, y, z) = lips.BlockCell();
        if (Summon == null || !chunks.TryGetCell(x, y, z, out var cell, out _) || cell != BlockType.Air) return;
        if (Summon(lips) is not { } scarab) return;
        scarab.Impel(BodyMotion.Lob(spot - lips, SandwormStandConfig.BroodFlightSeconds));
        _scarabs.Add(scarab);
    }

    /// <summary>Sends every scarab left back into the sand.</summary>
    public void Dismiss()
    {
        foreach (var scarab in _scarabs) scarab.Dismiss();
        _scarabs.Clear();
    }

    // The top of the sand by a mound, a few blocks up or down, with room for a scarab over it
    private static bool TryFindSand(ChunkManager chunks, Vector3 mound, out Vector3 feet)
    {
        var (x, _, z) = mound.BlockCell();
        var top = MathUtils.FloorToInt(SandwormGround.At(chunks, mound.X, mound.Z).SurfaceY) - 1;
        feet = default;
        for (var y = top + SandwormConfig.CallMoundSearch; y >= top - SandwormConfig.CallMoundSearch; y--)
        {
            if (!chunks.TryGetCell(x, y, z, out var ground, out _) || !SandwormGround.IsSand(ground)) continue;
            if (!chunks.TryGetCell(x, y + 1, z, out var above, out _) || above != BlockType.Air) return false;
            feet = new Vector3(x + 0.5f, y + 1f, z + 0.5f);
            return true;
        }
        return false;
    }
}
