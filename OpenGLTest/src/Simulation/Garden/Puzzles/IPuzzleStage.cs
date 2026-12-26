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

    /// <summary>Whether the body of a living player who does not fly reaches into the cell.</summary>
    bool IsBodyIn(GardenCell cell) => false;

    /// <summary>The item in the hands of the statue whose lower cell this is; 0 for none.</summary>
    ushort HeldAt(GardenCell statue) => 0;

    /// <summary>Closes that statue's hands for good.</summary>
    void Seal(GardenCell statue) { }

    /// <summary>Hides a thornling in the ground at the cell, held back until <see cref="WakeThornling"/>; nothing while the
    /// one hidden there last still lives.</summary>
    void HideThornling(GardenCell at) { }

    /// <summary>Calls the thornling held back at the cell out of the ground.</summary>
    void WakeThornling(GardenCell at) { }
}
