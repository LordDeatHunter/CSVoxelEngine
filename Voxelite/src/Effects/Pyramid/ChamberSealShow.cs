using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Effects.Pyramid;

/// <summary>
/// The slab of a burial chamber while it slides: down out of the lintel over the doorway, or back up into it. Its cells are
/// out of the chunk mesh meanwhile (<see cref="ChunkManager.SwingingCells"/>) and drawn by <c>SealSlabPass</c>, all of them
/// shifted up by <see cref="Lift"/>; what is in the lintel is inside its bricks and hidden by them. The cells come one by
/// one, as the world's changes do. When it is over the show waits until the world holds what it ends on and hands the cells
/// back with one remesh. GL-free; main thread only.
/// </summary>
internal sealed class ChamberSealShow(ChunkManager chunks, bool rises)
{
    private readonly List<Tile> _tiles = [];
    private bool _remesh;

    /// <summary>One cell of the slab: where it stands and the block it is.</summary>
    internal readonly record struct Tile(int X, int Y, int Z, ushort Block)
    {
        internal Vector3 Center => new(X + 0.5f, Y + 0.5f, Z + 0.5f);
    }

    internal IReadOnlyList<Tile> Tiles => _tiles;

    /// <summary>Whether it goes up, out of the way.</summary>
    internal bool Rises => rises;

    /// <summary>Seconds since it began.</summary>
    internal float Time { get; private set; }

    /// <summary>Whether the slab is under way: before it lands, or before it is gone.</summary>
    internal bool IsMoving => Time < Seconds;

    /// <summary>The middle of the doorway it slides in.</summary>
    internal Vector3 Middle { get; private set; }

    /// <summary>The direction one of the slab's faces looks to; the other looks away from it.</summary>
    internal Vector3 Front => _tiles.Exists(tile => tile.X != _tiles[0].X) ? Vector3.UnitZ : Vector3.UnitX;

    private float Seconds => rises ? PharaohFightConfig.SlabLiftSeconds : PharaohFightConfig.SlabFallSeconds;

    /// <summary>How far over its place the slab hangs now, in blocks. Up it goes at an even pace, as its cells open; down it
    /// starts slowly and comes in hard.</summary>
    internal float Lift
    {
        get
        {
            var along = MathUtils.Clamp01(Time / Seconds);
            return Simulation.Pyramids.BurialChamber.SlabRows * (rises ? along : 1f - MathF.Pow(along, 1.7f));
        }
    }

    /// <summary>Whether the cell belongs to the slab this show moves: one it has, or one beside those.</summary>
    internal bool Reaches(int x, int y, int z)
    {
        foreach (var tile in _tiles)
            if (Math.Abs(tile.X - x) <= 2 && Math.Abs(tile.Y - y) <= 2 && Math.Abs(tile.Z - z) <= 2) return true;
        return false;
    }

    /// <summary>Takes a cell of the slab out of the chunk mesh and into the show.</summary>
    internal void Add(Tile tile)
    {
        foreach (var own in _tiles)
            if ((own.X, own.Y, own.Z) == (tile.X, tile.Y, tile.Z)) return;
        _tiles.Add(tile);
        chunks.SwingingCells.Add(tile.X, tile.Y, tile.Z);
        _remesh = true;
        var sum = Vector3.Zero;
        foreach (var own in _tiles) sum += own.Center;
        Middle = sum / _tiles.Count;
    }

    /// <summary>Runs the show on; false once it is over and the cells are the chunk mesh's again.</summary>
    internal bool Update(float deltaTime)
    {
        if (_remesh) Remesh();
        Time += deltaTime;
        if (IsMoving || (Time < Seconds + PharaohFightConfig.SlabHoldSeconds && IsWaiting())) return true;
        Release();
        return false;
    }

    /// <summary>Gives the cells back to the chunk mesh.</summary>
    internal void Release()
    {
        foreach (var tile in _tiles) chunks.SwingingCells.Remove(tile.X, tile.Y, tile.Z);
        Remesh();
    }

    // Whether the world has yet to write what the show ends on: the slab gone, or standing
    private bool IsWaiting()
    {
        foreach (var tile in _tiles)
            if (chunks.TryGetCell(tile.X, tile.Y, tile.Z, out var id, out _) && (id == tile.Block) == rises) return true;
        return false;
    }

    private void Remesh()
    {
        _remesh = false;
        using var _ = chunks.BatchRemesh();
        foreach (var tile in _tiles)
        {
            var at = new Vector3(tile.X, tile.Y, tile.Z);
            var chunk = VoxelCoords.ChunkPosOf(at);
            if (chunks.Chunks.ContainsKey(chunk)) chunks.ImmediateRemeshWithBorders(chunk, at);
        }
    }
}
