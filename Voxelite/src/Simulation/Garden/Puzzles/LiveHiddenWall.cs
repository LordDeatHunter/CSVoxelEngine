using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>The hidden wall at play: solved once one hole of any of the floor's patches is dug through all its layers, or
/// somebody stands in one of the nooks however they got there. The dug cells are the world's to remember, so a nook opened
/// before anybody came to the room counts as soon as it is looked at.</summary>
internal sealed class LiveHiddenWall(GardenPuzzleRoom room) : LivePuzzle(room)
{
    private float _untilLook;

    public override void Step(int piece, IPuzzleStage stage) => Find(Room.Nooks[piece], stage);

    public override void Tick(float deltaTime, IPuzzleStage stage)
    {
        if (IsSolved) return;
        _untilLook -= deltaTime;
        if (_untilLook > 0f) return;
        _untilLook = GardenConfig.PatchLookSeconds;
        foreach (var nook in Room.Nooks)
        {
            if (!IsDugThrough(nook, stage)) continue;
            Find(nook, stage);
            return;
        }
    }

    // The room may be far off, so whoever found the nook hears it there too
    private void Find(GardenNook nook, IPuzzleStage stage)
    {
        if (IsSolved) return;
        if (nook.Room != Room.Room.Index)
        {
            var (u, v) = nook.Wall.ColumnAt(-1, nook.PatchAt);
            stage.Sound("garden_puzzle_solved", new GardenCell(u, nook.FloorY + 1, v));
        }
        Solve();
    }

    // The patch lists its holes one after another, each layer by layer
    private static bool IsDugThrough(GardenNook nook, IPuzzleStage stage)
    {
        var open = 0;
        var layer = 0;
        foreach (var (u, y, v) in nook.PatchCells)
        {
            if (stage.TryGetBlock(new GardenCell(u, y, v), out var block) && !BlockType.IsSolid(block)) open++;
            if (++layer < GardenConfig.ShellBlocks) continue;
            if (open == GardenConfig.ShellBlocks) return true;
            open = 0;
            layer = 0;
        }
        return false;
    }
}
