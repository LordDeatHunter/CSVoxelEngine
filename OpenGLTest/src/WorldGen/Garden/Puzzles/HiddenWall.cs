using System.Collections.Generic;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A room that looks empty: behind a patch of loose earth in one of its walls lies a nook with a small chest, and finding it
/// finishes the room. Crumbs on the grass, a draft of dust from the cracks and a scratching tell where; a mural elsewhere
/// shows a cracked wall and a chest.
/// </summary>
public sealed class HiddenWall : IGardenPuzzle
{
    public string Name => "hidden_wall";
    public bool FillsNook => true;

    public bool Fits(GardenRoomSketch room) => room.Nook != null;

    public void Furnish(GardenRoomSketch room)
    {
        var nook = room.Nook!;
        GardenFurnisher.PutChest(room.Put, nook);
        // Crumbs swept out over the grass
        for (var k = 0; k < nook.PatchWidth; k++)
        {
            var (u, v) = nook.Wall.ColumnAt(-2 - room.Rng.NextInt(2), nook.PatchAt + k);
            var cell = new GardenCell(u, room.StandY, v);
            if (!room.IsTaken(cell)) room.Put(cell, GardenPuzzleBlocks.Crumbs);
        }

        // Its one piece is the nook's floor: whoever stands in it has found it
        var inside = new List<GardenCell>();
        for (var u = nook.Box.U0; u <= nook.Box.U1; u++)
        for (var v = nook.Box.V0; v <= nook.Box.V1; v++)
            inside.Add(new GardenCell(u, room.StandY, v));
        room.AddPiece([.. inside]);
        room.WantHint(new GardenGlyph(GardenIcon.CrackedWall), new GardenGlyph(GardenIcon.ArrowRight),
            new GardenGlyph(GardenIcon.Chest));
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveHiddenWall(room);
}
