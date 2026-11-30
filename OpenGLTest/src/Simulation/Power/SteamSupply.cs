using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// Whether a steam engine gets steam (plans/TODO.md P-19), GL-free and authoritative: it does while it touches a cell of a
/// lit boiler (a kiln whose profile is <c>Boiler</c>, tracked by <see cref="KilnManager"/>, so it burns fuel like any
/// kiln) with water at it: a water cell (a fluid that does not glow) against any cell of the boiler, or a fluid pipe that
/// brings water to one (<c>FluidPipeManager.SuppliesWater</c>). The water is never used up.
/// </summary>
public static class SteamSupply
{
    /// <summary>Whether the steam engine at <paramref name="engine"/> gets steam; <paramref name="pipedWater"/> says
    /// whether a fluid pipe waters a cell.</summary>
    public static bool Steams(ChunkManager chunks, KilnManager kilns, (int X, int Y, int Z) engine,
        Func<(int X, int Y, int Z), bool> pipedWater)
    {
        foreach (var (dx, dy, dz) in Logistics.SideRoles.Faces)
        {
            var (x, y, z) = (engine.X + dx, engine.Y + dy, engine.Z + dz);
            if (!Multiblock.TryResolveAnchor(chunks, x, y, z, out var anchor, out _, out var type)
                || type?.Kiln is not { Boiler: true }
                || kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is not { Lit: true })
                continue;
            if (Watered(chunks, anchor, type, pipedWater)) return true;
        }
        return false;
    }

    // Water against any cell of the boiler from outside it, or piped to one
    private static bool Watered(ChunkManager chunks, Vector3 anchor, BlockType boiler,
        Func<(int X, int Y, int Z), bool> pipedWater)
    {
        var (ax, ay, az) = ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
        foreach (var (ox, oy, oz) in Multiblock.Offsets(boiler.MultiblockSize))
        {
            var cell = (ax + ox, ay + oy, az + oz);
            if (pipedWater(cell)) return true;
            foreach (var (dx, dy, dz) in Logistics.SideRoles.Faces)
            {
                if (!chunks.TryGetCell(cell.Item1 + dx, cell.Item2 + dy, cell.Item3 + dz, out var id, out _)) continue;
                if (BlockType.IsFluid(id) && BlockType.Emission[id] == 0) return true;
            }
        }
        return false;
    }
}
