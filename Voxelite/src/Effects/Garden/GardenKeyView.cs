using System.Numerics;

namespace VoxelEngine.Effects.Garden;

/// <summary>A small key floating in a room as it is drawn this frame: its middle, its turn about the upright axis and its
/// size against the model's own.</summary>
internal readonly record struct GardenKeyView(Vector3 Position, float Yaw, float Scale);
