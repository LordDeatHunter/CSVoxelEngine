using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>The world as a living puzzle sees it, in its garden's own frame. Only the authoritative side has one.</summary>
public interface IPuzzleStage
{
    /// <summary>Plays <paramref name="group"/> at the cell for every player near.</summary>
    void Sound(string group, GardenCell at);

    /// <summary>Drops one <paramref name="item"/> from the middle of the cell, for anybody to take.</summary>
    void Drop(ushort item, GardenCell from);

    /// <summary>The block now in the cell; false while its chunk is not loaded.</summary>
    bool TryGetBlock(GardenCell cell, out ushort block);
}
