using System.Numerics;

namespace VoxelEngine.Effects.Flora;

/// <summary>A body that pushes plants aside this frame.</summary>
/// <param name="Owner">Whose it is, the same object every frame.</param>
/// <param name="Feet">The middle of its underside.</param>
/// <param name="Radius">Half its width, in blocks.</param>
/// <param name="Height">From its feet to its top, in blocks.</param>
public readonly record struct FloraBody(object Owner, Vector3 Feet, float Radius, float Height);
