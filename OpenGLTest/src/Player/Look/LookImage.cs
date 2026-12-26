namespace VoxelEngine.Player.Look;

/// <summary>A decoded picture: top-first RGBA pixels.</summary>
public sealed record LookImage(byte[] Pixels, int Width, int Height);
