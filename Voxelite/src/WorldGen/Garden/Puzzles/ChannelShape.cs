namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>The ways a channel tile leads the water (<see cref="ChannelGrid"/>), in the order of
/// <see cref="GardenPuzzleBlocks.Channels"/>.</summary>
internal enum ChannelShape : byte
{
    Straight,
    Bend,
    Tee,
}
