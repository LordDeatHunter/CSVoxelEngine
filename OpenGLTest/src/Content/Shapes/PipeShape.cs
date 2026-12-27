using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// The one shape rule of a <see cref="BlockRenderer.Pipe"/> block (plans/TODO.md P-20), derived from its six neighbors and
/// its own state byte at mesh time: a <see cref="CoreSize"/> core in the middle of the cell plus an arm to the cell edge on
/// every side it connects through (<see cref="ConnectsTo"/>). Directions are the <see cref="Chunk.CubeFaces"/> indices
/// (north -Z = 0, south +Z = 1, west -X = 2, east +X = 3, up = 4, down = 5); bit <c>d</c> of a pipe's state byte switches
/// its connection toward direction <c>d</c> off (the wrench's toggle), and bit <c>d</c> of a mask is an arm toward it. The
/// mesher (<see cref="Chunks.Meshing.PipeEmitter"/>), the raycast, the outline and body collision
/// (<see cref="BlockShape"/>) and the pipe networks all read this, so what is drawn is what is hit and what carries.
/// GL-free.
/// </summary>
public static class PipeShape
{
    /// <summary>Number of directions, and so of arms.</summary>
    public const int Directions = 6;

    /// <summary>The core's side, in pixels of a 16-pixel cell.</summary>
    public const int CoreSize = 6;

    private const float Near = (16 - CoreSize) / 2f / 16f;
    private const float Far = 1f - Near;

    private static readonly BlockHitbox[][] BoxesByMask = BuildBoxes();

    /// <summary>The pipe kind of block <paramref name="id"/> (<see cref="PipeKind.None"/> for anything else).</summary>
    public static PipeKind KindOf(ushort id) => BlockType.PipeKindById[id];

    /// <summary>Whether bit <paramref name="dir"/> of a pipe's <paramref name="state"/> switched that side's connection off.</summary>
    public static bool IsOff(byte state, int dir) => (state >> dir & 1) != 0;

    /// <summary>A pipe <paramref name="state"/> with the side <paramref name="dir"/> switched on or off.</summary>
    public static byte WithOff(byte state, int dir, bool off) =>
        (byte)(off ? state | 1 << dir : state & ~(1 << dir));

    /// <summary>Whether block <paramref name="id"/> is a container a <paramref name="kind"/> pipe reaches into: for an item
    /// pipe a chest, a stamp mill, a sawmill or any station with a port (<see cref="StationPortCatalog"/>); for a fluid pipe a
    /// fluid, a fluid outlet, a tanning vat, an ore washer, a smeltery (a kiln that is its own vessel), a coke oven or a boiler
    /// (any of their cells), or a cast mold or basin; for a gas pipe an alembic (either half), an orb table or a boiler (any of its
    /// cells), whose steam it carries (<c>SteamPipes</c>).</summary>
    public static bool IsPort(PipeKind kind, ushort id) => BlockType.ById[id] is { } type && kind switch
    {
        PipeKind.Item => type.Chest != null || MachineKinds.HasRecipes(MachineOf(type))
                         || StationPortCatalog.PortsOf(id).Count > 0,
        PipeKind.Fluid => type.Fluid || type.FluidOutlet || type.Tanning != null || ContentRegistry.IsCastMold(id)
                          || type.Power?.Machine == MachineKind.Wash
                          || AnchorOf(type)?.Kiln is { IsVessel: true } || AnchorOf(type)?.CokeOven != null || IsBoiler(id),
        PipeKind.Gas => ArcanaWorkProfile.Of(id) != null || IsBoiler(id),
        _ => false,
    };

    /// <summary>Whether block <paramref name="id"/> is a cell of a boiler.</summary>
    public static bool IsBoiler(ushort id) => BlockType.ById[id] is { } type && AnchorOf(type)?.Kiln is { Boiler: true };

    // What machine a block is, a machine structure's part its anchor's
    private static MachineKind MachineOf(BlockType type) => AnchorOf(type)?.Power?.Machine ?? MachineKind.None;

    // The block a structure's part stands for (its anchor), any other block itself
    private static BlockType? AnchorOf(BlockType type) =>
        type.MultiblockAnchorId != 0 ? BlockType.ById[type.MultiblockAnchorId] : type;

    /// <summary>
    /// Whether a pipe of <paramref name="kind"/> with <paramref name="state"/> connects toward <paramref name="dir"/>, whose
    /// cell holds <paramref name="neighbor"/> with <paramref name="neighborState"/>: not when it switched that side off;
    /// to a pipe of its own kind that did not switch the facing side off; or to a container it reaches into.
    /// </summary>
    public static bool ConnectsTo(PipeKind kind, byte state, int dir, ushort neighbor, byte neighborState)
    {
        if (kind == PipeKind.None || IsOff(state, dir)) return false;
        return KindOf(neighbor) == kind ? !IsOff(neighborState, dir ^ 1) : IsPort(kind, neighbor);
    }

    /// <summary>The arm mask of a pipe holding <paramref name="id"/> with <paramref name="state"/> whose neighbors, in
    /// direction order, hold <paramref name="ids"/> with <paramref name="states"/>.</summary>
    public static int ConnectionMask(ushort id, byte state, ReadOnlySpan<ushort> ids, ReadOnlySpan<byte> states)
    {
        var kind = KindOf(id);
        var mask = 0;
        for (var dir = 0; dir < Directions; dir++)
            if (ConnectsTo(kind, state, dir, ids[dir], states[dir]))
                mask |= 1 << dir;
        return mask;
    }

    /// <summary>The arm mask of the pipe at world cell (x, y, z) (an unloaded neighbor reads as air: no arm).</summary>
    public static int ConnectionMaskAt(ChunkManager chunks, int x, int y, int z)
    {
        var id = chunks.GetBlockGlobal(x, y, z);
        var kind = KindOf(id);
        var state = chunks.GetStateGlobal(x, y, z);
        var mask = 0;
        for (var dir = 0; dir < Directions; dir++)
        {
            var normal = Chunk.CubeFaces[dir].normal;
            int nx = x + (int)normal.X, ny = y + (int)normal.Y, nz = z + (int)normal.Z;
            if (ConnectsTo(kind, state, dir, chunks.GetBlockGlobal(nx, ny, nz), chunks.GetStateGlobal(nx, ny, nz)))
                mask |= 1 << dir;
        }
        return mask;
    }

    /// <summary>The core, cell-local.</summary>
    public static void CoreBox(out Vector3 min, out Vector3 max)
    {
        min = new Vector3(Near);
        max = new Vector3(Far);
    }

    /// <summary>The arm from the core to the cell edge toward <paramref name="dir"/>, cell-local.</summary>
    public static void ArmBox(int dir, out Vector3 min, out Vector3 max)
    {
        CoreBox(out min, out max);
        var normal = Chunk.CubeFaces[dir].normal;
        for (var axis = 0; axis < 3; axis++)
        {
            var n = normal[axis];
            if (n > 0f)
            {
                min[axis] = Far;
                max[axis] = 1f;
            }
            else if (n < 0f)
            {
                min[axis] = 0f;
                max[axis] = Near;
            }
        }
    }

    /// <summary>The selection and collision boxes of a pipe with arm mask <paramref name="mask"/>: the core and each arm.
    /// The arrays are shared; never write into them.</summary>
    public static BlockHitbox[] Boxes(int mask) => BoxesByMask[mask & 63];

    /// <summary>The boxes of the pipe at world cell (x, y, z).</summary>
    public static BlockHitbox[] GetBoxesAt(ChunkManager chunks, int x, int y, int z) =>
        Boxes(ConnectionMaskAt(chunks, x, y, z));

    private static BlockHitbox[][] BuildBoxes()
    {
        var all = new BlockHitbox[64][];
        for (var mask = 0; mask < 64; mask++)
        {
            var boxes = new System.Collections.Generic.List<BlockHitbox>();
            CoreBox(out var coreMin, out var coreMax);
            boxes.Add(new BlockHitbox(coreMin, coreMax));
            for (var dir = 0; dir < Directions; dir++)
            {
                if ((mask & 1 << dir) == 0) continue;
                ArmBox(dir, out var min, out var max);
                boxes.Add(new BlockHitbox(min, max));
            }
            all[mask] = boxes.ToArray();
        }
        return all;
    }
}
