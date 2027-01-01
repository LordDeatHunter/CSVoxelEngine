using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Player;
using VoxelEngine.Player.Riding;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// A pyramid's burial chamber as its fight sees it: who stands in it, the nine cells of its one doorway that the slab fills
/// (the middle of the three-deep passage, so the slab stands back in the wall on both sides), and free places to stand in
/// it or outside it. Points along the hall are given from the doorway wall in, up from the floor and across from the
/// middle. A pure view of the site. Main thread only.
/// </summary>
internal sealed class BurialChamber
{
    /// <summary>The slab's cells each way across and up.</summary>
    internal const int SlabRows = 3;
    // The slab's column and the last column of the hall outside it, out from the chamber's first column
    private const int SlabOut = 2;
    private const int OutsideFrom = 4;
    private const int OutsideTo = 9;

    private static readonly Vector3 StandingHalf = new(PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight * 0.5f,
        PlayerPhysics.PlayerRadius);

    private readonly PyramidSite _site;
    private readonly PyramidRoom _room;

    internal BurialChamber(PyramidSite site)
    {
        _site = site;
        _room = site.Layout.Chamber;
        SlabCells = BuildSlab();
    }

    /// <summary>The slab's cells, the lowest row first, each with its block.</summary>
    internal IReadOnlyList<SlabCell> SlabCells { get; }

    /// <summary>The middle of the doorway, at the slab.</summary>
    internal Vector3 Doorway => PointAt(-SlabOut + 0.5f, SlabRows * 0.5f, 0f);

    /// <summary>How far in from the doorway wall the throne stands.</summary>
    internal float ThroneIn => Math.Abs(Vector3.Dot(_site.Features.ThroneFeet - PointAt(0f, 0f, 0f), Inward));

    /// <summary>The unit direction in through the doorway to the throne.</summary>
    internal Vector3 Inward
    {
        get
        {
            var (x, z) = _site.DirectionToWorld(1, 0);
            return new Vector3(x, 0f, z);
        }
    }

    /// <summary>The world point <paramref name="along"/> blocks in from the doorway wall, <paramref name="up"/> over the
    /// floor and <paramref name="across"/> from the middle of the hall.</summary>
    internal Vector3 PointAt(float along, float up, float across)
    {
        var (x, z) = _site.ToWorld(_room.U0, 0);
        var (sideX, sideZ) = _site.DirectionToWorld(0, 1);
        return new Vector3(x + 0.5f, _room.FloorY + 1 + up, z + 0.5f) + Inward * (along - 0.5f)
               + new Vector3(sideX, 0f, sideZ) * across;
    }

    /// <summary>The hall as its pharaoh's fight sees it.</summary>
    internal PharaohArena Arena => new(PointAt(0f, 0f, 0f), Inward, _room.U1 - _room.U0 + 1, (_room.V1 - _room.V0 + 1) * 0.5f,
        _room.Height);

    /// <summary>Whether an eye is in the chamber, the shallow recess before the slab included.</summary>
    internal bool Holds(Vector3 eye)
    {
        var (u, y, v) = LocalOf(eye);
        if (y <= _room.FloorY || y > _room.FloorY + _room.Height) return false;
        return _room.Covers(u, v) || (u == _room.U0 - 1 && Math.Abs(v) <= SlabRows / 2 && y <= _room.FloorY + SlabRows);
    }

    /// <summary>Whether an eye is in the chamber proper, so that no part of its body reaches the slab's cells.</summary>
    internal bool IsWellInside(Vector3 eye)
    {
        var (u, _, v) = LocalOf(eye);
        return Holds(eye) && _room.Covers(u, v);
    }

    /// <summary>Whether an eye is anywhere inside the pyramid: in one of its rooms or passages, not on its steps.</summary>
    internal bool IsIndoors(Vector3 eye)
    {
        var (x, y, z) = eye.BlockCell();
        if (!_site.OnFootprint(x, z)) return false;
        var (u, v) = _site.ToLocal(x, z);
        return PyramidCells.CellAtLocal(_site, u, y, v) != StructureCell.None;
    }

    /// <summary>The eye of a player standing free in the chamber, as near <paramref name="anchor"/> as there is room and
    /// apart from everybody of <paramref name="taken"/>; null when there is none.</summary>
    internal Vector3? FindInside(Vector3 anchor, IReadOnlyList<Vector3> taken, ChunkManager chunks) =>
        FindSpot(_room.U0, _room.U1, _room.V0, _room.V1, anchor, taken, chunks);

    /// <summary>The same in the hall before the doorway.</summary>
    internal Vector3? FindOutside(IReadOnlyList<Vector3> taken, ChunkManager chunks) =>
        FindSpot(_room.U0 - OutsideTo, _room.U0 - OutsideFrom, -SlabRows, SlabRows, PointAt(-OutsideFrom, 0f, 0f), taken, chunks);

    private Vector3? FindSpot(int u0, int u1, int v0, int v1, Vector3 anchor, IReadOnlyList<Vector3> taken, ChunkManager chunks)
    {
        Vector3? best = null;
        var nearest = float.MaxValue;
        for (var u = u0; u <= u1; u++)
        for (var v = v0; v <= v1; v++)
        for (var up = 0; up <= 1; up++)
        {
            var (x, z) = _site.ToWorld(u, v);
            var center = new Vector3(x + 0.5f, _room.FloorY + 1 + up + StandingHalf.Y + 0.01f, z + 0.5f);
            var distance = Vector3.DistanceSquared(center, anchor);
            if (distance >= nearest || IsTaken(center, taken) || !StandingSpot.Fits(center, StandingHalf, chunks)) continue;
            nearest = distance;
            best = center + new Vector3(0f, Camera.EyeHeight - StandingHalf.Y, 0f);
        }
        return best;
    }

    private static bool IsTaken(Vector3 center, IReadOnlyList<Vector3> taken)
    {
        foreach (var eye in taken)
        {
            var dx = eye.X - center.X;
            var dz = eye.Z - center.Z;
            if (dx * dx + dz * dz < PharaohFightConfig.GatherSpacing * PharaohFightConfig.GatherSpacing) return true;
        }
        return false;
    }

    private (int U, int Y, int V) LocalOf(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        var (u, v) = _site.ToLocal(x, z);
        return (u, y, v);
    }

    private SlabCell[] BuildSlab()
    {
        var cells = new SlabCell[SlabRows * SlabRows];
        var i = 0;
        for (var row = 0; row < SlabRows; row++)
        for (var across = -1; across <= 1; across++)
        {
            var (x, z) = _site.ToWorld(_room.U0 - SlabOut, across);
            var (dx, dz) = _site.DirectionToWorld(0, across);
            cells[i++] = new SlabCell(x, _room.FloorY + 1 + row, z, row, PyramidPalette.SlabBlock(row, dx + dz));
        }
        return cells;
    }
}
