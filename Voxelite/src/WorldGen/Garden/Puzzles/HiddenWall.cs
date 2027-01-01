using System.Collections.Generic;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A room that looks empty: finding any of its floor's hidden nooks (<see cref="GardenNook"/>) finishes it, whichever room's
/// wall that is behind, and one found before anybody came here counts. The nooks are all alike, but one that is sure to be
/// reached first, the room's own if it has one, is easier to see (<see cref="GardenNookFurnisher"/>). Crumbs on the grass,
/// a draft of dust from the cracks and a scratching tell of each; a mural elsewhere shows a cracked wall and a chest.
/// </summary>
public sealed class HiddenWall : IGardenPuzzle
{
    public string Name => "hidden_wall";
    public bool IsOncePerFloor => true;

    public bool Fits(GardenRoomSketch room) => room.NooksOfFloor().Reached > 0;

    public void Furnish(GardenRoomSketch room)
    {
        var (nooks, _) = room.NooksOfFloor();
        room.AskForNook(nooks);
        // A piece for each: the nook's floor, since whoever stands in it has found it
        foreach (var nook in nooks)
        {
            var inside = new List<GardenCell>();
            for (var u = nook.Box.U0; u <= nook.Box.U1; u++)
            for (var v = nook.Box.V0; v <= nook.Box.V1; v++)
                inside.Add(new GardenCell(u, room.StandY, v));
            room.AddPiece([.. inside]);
        }
        room.WantHint(new GardenGlyph(GardenIcon.CrackedWall), new GardenGlyph(GardenIcon.ArrowRight),
            new GardenGlyph(GardenIcon.Chest));
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveHiddenWall(room);
}
