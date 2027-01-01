using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// One gate, or the vines over one doorway, while it moves: its nine cells are out of the chunk mesh
/// (<see cref="ChunkManager.SwingingCells"/>) and drawn by <c>GardenPass</c> from the same blocks' models, posed by its
/// clock. A show that ends with the cells empty waits for the world to have emptied them, and one that ends with them
/// standing hands them back to the chunk mesh with one remesh, so the change of hands never shows. GL-free; main thread only.
/// </summary>
internal sealed class GardenGateShow
{
    private const float FallRingSeconds = 0.2f;

    private readonly ChunkManager _chunks;

    internal GardenGateShow(ChunkManager chunks, GardenSite site, GardenLink link, GardenShowMode mode)
    {
        _chunks = chunks;
        Garden = site.Key;
        Link = link;
        Mode = mode;
        var vines = mode is GardenShowMode.Growing or GardenShowMode.Falling;
        Kind = vines ? GardenGateKind.Fight : link.Kind;
        // A gate shows its face to the way in, the vines theirs into the room they shut
        var (du, dv) = link.Facing;
        var (dx, dz) = site.DirectionToWorld(vines ? du : -du, vines ? dv : -dv);
        Outward = new Vector3(dx, 0f, dz);
        Cells = new GardenShowCell[GardenConfig.GateRows * 3];
        var i = 0;
        for (var row = 1; row <= GardenConfig.GateRows; row++)
        for (var across = -1; across <= 1; across++)
        {
            var (u, v) = link.ColumnAt(vines ? 1 : 0, across);
            var (x, z) = site.ToWorld(u, v);
            var y = link.FloorY + row;
            var block = vines ? GardenPalette.VineBlock(row, across) : GardenPalette.GateBlock(link, u, y, v);
            Cells[i++] = new GardenShowCell(x, y, z, block, GardenWither.RingOf(across, row));
        }
        Hide();
    }

    internal (int CellX, int CellZ, int Set) Garden { get; }
    internal GardenLink Link { get; }
    internal GardenShowMode Mode { get; }

    /// <summary>What the heart is: a gate's kind, a thorn knot for vines.</summary>
    internal GardenGateKind Kind { get; }

    /// <summary>The world direction the heart's front looks to.</summary>
    internal Vector3 Outward { get; }

    internal GardenShowCell[] Cells { get; }

    /// <summary>Seconds since it began.</summary>
    internal float Time { get; private set; }

    /// <summary>The middle of the gate.</summary>
    internal Vector3 Middle => Cells[Cells.Length / 2].Center;

    /// <summary>Whether the cells still stand once the show is over.</summary>
    private bool EndsStanding => Mode is GardenShowMode.Rattling or GardenShowMode.Growing;

    private float Seconds => Mode switch
    {
        GardenShowMode.Opening => GardenPlayConfig.GateOpenSeconds,
        GardenShowMode.Rattling => GardenPlayConfig.GateRattleSeconds,
        GardenShowMode.Growing => GardenPlayConfig.VinesRiseSeconds,
        _ => GardenPlayConfig.VinesFallSeconds,
    };

    /// <summary>When the leaves of <paramref name="ring"/> start to wither.</summary>
    internal float RingStart(int ring) => Mode == GardenShowMode.Opening
        ? GardenPlayConfig.GateHeartSeconds + ring * GardenPlayConfig.GateRingSeconds
        : ring * FallRingSeconds;

    /// <summary>How far the cells of <paramref name="ring"/> are withered now: 0 whole, 1 gone.</summary>
    internal float WitheredAt(int ring) => Mode switch
    {
        GardenShowMode.Rattling => 0f,
        // Vines close in from the frame of the doorway to its middle
        GardenShowMode.Growing => 1f - MathUtils.EaseOutCubic(MathUtils.Clamp01(
            Time / Seconds * 1.6f - (2 - ring) * 0.3f)),
        _ => GardenWither.Progress(Time, RingStart(ring)),
    };

    /// <summary>How far a rattling gate is shaken off its place now, along its face.</summary>
    internal Vector3 Shake
    {
        get
        {
            if (Mode != GardenShowMode.Rattling) return Vector3.Zero;
            var left = MathUtils.Clamp01(1f - Time / Seconds);
            return new Vector3(Outward.Z, 0f, -Outward.X) * (MathF.Sin(Time * 52f) * 0.045f * left);
        }
    }

    /// <summary>Runs the show on; false once it is over and the cells are the chunk mesh's again.</summary>
    internal bool Update(float deltaTime)
    {
        Time += deltaTime;
        if (Time < Seconds || (Time < Seconds + GardenPlayConfig.GateHoldSeconds && IsWaiting())) return true;
        Release();
        return false;
    }

    /// <summary>Gives the cells back to the chunk mesh.</summary>
    internal void Release()
    {
        foreach (var cell in Cells) _chunks.SwingingCells.Remove(cell.X, cell.Y, cell.Z);
        Remesh();
    }

    // Whether the world has yet to write what the show ends on: the blocks gone, or standing
    private bool IsWaiting()
    {
        foreach (var cell in Cells)
            if (_chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && (id == cell.Block) != EndsStanding) return true;
        return false;
    }

    private void Hide()
    {
        foreach (var cell in Cells) _chunks.SwingingCells.Add(cell.X, cell.Y, cell.Z);
        Remesh();
    }

    // Every chunk that holds one of the cells, each once
    private void Remesh()
    {
        using var _ = _chunks.BatchRemesh();
        foreach (var cell in Cells)
        {
            var at = new Vector3(cell.X, cell.Y, cell.Z);
            var chunk = VoxelCoords.ChunkPosOf(at);
            if (_chunks.Chunks.ContainsKey(chunk)) _chunks.ImmediateRemeshWithBorders(chunk, at);
        }
    }
}
