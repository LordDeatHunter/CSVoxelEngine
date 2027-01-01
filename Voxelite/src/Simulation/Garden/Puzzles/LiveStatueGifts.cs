using System;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The holding statues at play. They keep their own gifts (<see cref="GardenStatues"/>), so the puzzle only looks at the
/// three pairs of hands after each one: the right things solve it and close the hands for good, three wrong ones groan and
/// can be taken back.
/// </summary>
internal sealed class LiveStatueGifts(GardenPuzzleRoom room) : LivePuzzle(room)
{
    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        var (isFull, isRight) = (true, true);
        for (var i = 0; i < Room.Answer.Length; i++)
        {
            var held = stage.HeldAt(Room.Pieces[i][0]);
            isFull &= held != 0;
            isRight &= held == Room.Answer[i];
        }
        if (isRight)
        {
            foreach (var statue in Room.Pieces) stage.Seal(statue[0]);
            Solve();
        }
        else if (isFull)
        {
            stage.Sound("garden_flowers_close", Room.Pieces[piece][^1]);
        }
    }
}
