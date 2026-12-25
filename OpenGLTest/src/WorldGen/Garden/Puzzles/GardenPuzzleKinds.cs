namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>The pool a garden draws its puzzles from. The order only breaks ties in the draw, but changing it, or adding a
/// kind, deals the puzzle rooms of every garden anew.</summary>
public static class GardenPuzzleKinds
{
    public static readonly IGardenPuzzle[] All =
    [
        new FlowerSequence(), new HiddenWall(), new CountingDials(), new Waterfall(),
        new StatueGifts(), new WatchedButton(), new RootChannels(), new SafePath(), new TallClimb(),
    ];
}
