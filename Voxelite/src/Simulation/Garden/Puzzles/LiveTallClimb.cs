using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>The climb at play: standing on the last ledge opens its flower and solves the room.</summary>
internal sealed class LiveTallClimb(GardenPuzzleRoom room) : LivePuzzle(room)
{
    public override void Step(int piece, IPuzzleStage stage) => Solve();

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks) =>
        looks.Add((Room.Pieces[0][^1], GardenPuzzleBlocks.CrownFlower, (byte)(IsSolved ? 1 : 0)));
}
