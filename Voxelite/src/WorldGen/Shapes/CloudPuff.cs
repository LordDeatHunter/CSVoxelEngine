namespace VoxelEngine.WorldGen.Shapes;

/// <summary>One puff of a <see cref="PuffCloud"/>: an ellipsoid round (<see cref="X"/>, <see cref="Y"/>, <see cref="Z"/>),
/// <see cref="Radius"/> wide to every side and <see cref="Half"/> high over and under its middle.</summary>
internal readonly record struct CloudPuff(float X, float Y, float Z, float Radius, float Half);
