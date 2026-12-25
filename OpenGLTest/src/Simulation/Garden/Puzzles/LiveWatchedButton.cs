using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>The watched button at play: pressing it lays it bare and solves the room. A tuft that hides nothing only
/// rustles.</summary>
internal sealed class LiveWatchedButton(GardenPuzzleRoom room) : LivePuzzle(room)
{
    public override bool TakesUse(int piece) => true;

    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        var isButton = piece == Room.Answer[0];
        stage.Sound(isButton ? "garden_pull_stone" : "garden_rustle", Room.Pieces[piece][0]);
        if (isButton) Solve();
    }

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks)
    {
        if (IsSolved) looks.Add((Room.Pieces[Room.Answer[0]][0], GardenPuzzleBlocks.Button, 0));
    }

    public override bool MayReplace(ushort standing, ushort look) => standing == GardenPuzzleBlocks.ButtonHidden;
}
