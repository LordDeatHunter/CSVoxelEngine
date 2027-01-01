using System;
using System.Numerics;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>A level circle in the air: its <paramref name="Center"/> and its <paramref name="Radius"/>.</summary>
internal readonly record struct WingCircle(Vector3 Center, float Radius)
{
    /// <summary>The point of it at <paramref name="angle"/>, from +X toward +Z.</summary>
    public Vector3 PointAt(float angle) => Center + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * Radius;

    /// <summary>The angle at which <paramref name="position"/> lies round it.</summary>
    public float AngleOf(Vector3 position) => MathF.Atan2(position.Z - Center.Z, position.X - Center.X);
}
