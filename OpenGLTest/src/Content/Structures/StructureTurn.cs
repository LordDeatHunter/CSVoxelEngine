using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Structures;

/// <summary>
/// How a template cell's state byte turns with its building by one clockwise quarter turn seen from above: a facing walks
/// north, east, south, west; a squared timber lying along X lies along Z and back; a block whose stages are its quarter
/// turns (a root channel) moves on to the next; a multiblock's cells turn about its volume, so another of them may become the
/// anchor (<see cref="MultiblockPattern.AnchorAt"/>). A brace of framed plaster keeps its state: a full cube wears one tile on
/// all four sides, so its brace leans the same way from outside whichever side of the building it stands on.
/// </summary>
internal static class StructureTurn
{
    /// <summary>Engine facing after one clockwise quarter turn: north to east, south to west, west to north, east to south.</summary>
    public static readonly byte[] Facing = [3, 2, 0, 1];

    // The stages of a squared timber (Placement.LogState): upright, along Z, along X
    private const byte AlongZ = 1;
    private const byte AlongX = 2;

    private const byte LookStages = 4;

    /// <summary>The state of <paramref name="cell"/> after the turn. <paramref name="faces"/> tells whether its palette
    /// entry gave it a facing.</summary>
    public static int Turned(int cell, bool faces)
    {
        if (cell < 0) return cell;
        var state = StructureCell.StateOf(cell);
        var block = StructureCell.BlockOf(cell);
        if (Multiblock.IsMultiblockCell(block)) return TurnedVolume(block, state);
        return StructureCell.Pack(block, faces ? (byte)((state & ~3) | Facing[state & 3]) : TurnedStage(block, state));
    }

    /// <summary>The cell of the multiblock <paramref name="anchor"/> at an offset from its volume's low corner: the anchor
    /// where its pattern has it, else its part, the offset in the state byte.</summary>
    public static int VolumeCell(BlockType anchor, int facing, int dx, int dy, int dz) =>
        StructureCell.Pack((dx, dy, dz) == anchor.Multiblock!.AnchorAt(facing) ? anchor.Id : anchor.MultiblockPartId, Multiblock.EncodeState(facing, dx, dy, dz));

    private static int TurnedVolume(ushort block, byte state)
    {
        var type = BlockType.ById[block]!;
        var anchor = type.MultiblockAnchorId != 0 ? BlockType.ById[type.MultiblockAnchorId]! : type;
        Multiblock.DecodeState(state, out var facing, out var dx, out var dy, out var dz);
        return VolumeCell(anchor, Facing[facing], anchor.Multiblock!.SizeAt(facing).Z - 1 - dz, dy, dx);
    }

    private static byte TurnedStage(ushort block, byte state)
    {
        if (BlockType.ById[block] is not { StageCount: > 0 } type) return state;
        if (type.AxisFromFace)
            return state switch { AlongZ => AlongX, AlongX => AlongZ, _ => state };
        if (!type.StageFromLook || BlockType.Occludes(block)) return state;
        return (byte)(state / LookStages * LookStages + (state + 1) % LookStages);
    }
}
