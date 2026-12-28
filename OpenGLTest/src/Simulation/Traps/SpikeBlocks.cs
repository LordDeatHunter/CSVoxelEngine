namespace VoxelEngine.Simulation.Traps;

/// <summary>The blocks of one structure's spike tiles: the tile at rest, the armed one, and the spikes over it.</summary>
internal readonly record struct SpikeBlocks(ushort Tile, ushort Armed, ushort Spikes);
