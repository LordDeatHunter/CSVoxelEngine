using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>The hidden wall at play: solved once one hole of the patch is dug through both its layers, or somebody stands in
/// the nook however they got there. The dug cells are the world's to remember.</summary>
internal sealed class LiveHiddenWall(GardenPuzzleRoom room) : LivePuzzle(room)
{
    private float _untilLook;

    public override void Step(int piece, IPuzzleStage stage) => Solve();

    public override void Tick(float deltaTime, IPuzzleStage stage)
    {
        if (IsSolved) return;
        _untilLook -= deltaTime;
        if (_untilLook > 0f) return;
        _untilLook = GardenConfig.PatchLookSeconds;
        if (IsDugThrough(stage)) Solve();
    }

    // The patch lists its holes one after another, each layer by layer
    private bool IsDugThrough(IPuzzleStage stage)
    {
        var open = 0;
        var layer = 0;
        foreach (var (u, y, v) in Room.Nook!.PatchCells)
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
