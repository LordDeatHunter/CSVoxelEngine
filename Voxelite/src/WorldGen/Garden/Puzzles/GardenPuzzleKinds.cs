namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>The pool a garden draws its puzzles from. The order only breaks ties in the draw, but changing it, or adding a
/// kind, deals the puzzle rooms of every garden anew.</summary>
public static class GardenPuzzleKinds
{
    public static readonly IGardenPuzzle[] All =
    [
        new FlowerSequence(), new HiddenWall(), new CountingDials(),
        new StatueGifts(), new WatchedButton(), new RootChannels(), new SafePath(), new TallClimb(),
    ];

    /// <summary>What furnishes a <see cref="GardenRoomPurpose.Falls"/> room. It hides a key and opens no gate, so no puzzle
    /// room is ever dealt it.</summary>
    public static readonly IGardenPuzzle Falls = new Waterfall();
}
