namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>A sarcophagus of a pyramid (<see cref="PyramidFeatures.Coffins"/>), one block two cells long: the cell of
/// its head half, the cell of its foot half behind it, and the state byte (the facing) both are generated with.</summary>
public readonly record struct PyramidCoffin((int X, int Y, int Z) Head, (int X, int Y, int Z) Foot, byte State);
