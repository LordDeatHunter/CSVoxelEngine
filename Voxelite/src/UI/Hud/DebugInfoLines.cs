using System;
using System.Globalization;
using System.Numerics;
using VoxelEngine.Core;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The text lines of the X overlay's info block (biome, light, chunk and local cell, facing), formatted from plain
/// values so the rules (the facing's compass octant, the chunk/local split, "-" for what a client does not know)
/// are testable without a window. The targeted block's lines live on the look-at label.
/// </summary>
internal static class DebugInfoLines
{
    private static readonly string[] Octants = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

    /// <summary>The compass octant (N, NE, E, ...) a yaw in degrees faces, with the same heading convention as the compass strip.</summary>
    internal static string Cardinal(float yawDegrees)
    {
        var heading = Compass.HeadingFromYaw(yawDegrees);
        return Octants[(int)MathF.Round(heading / 45f) % Octants.Length];
    }

    /// <summary>
    /// The info lines. <paramref name="biome"/> and <paramref name="light"/> are null when unknown and then read "-";
    /// the light pair is the sun and block level (0..15) at the eye cell.
    /// </summary>
    internal static string[] Build(Vector3 feet, float yaw, float pitch, string? biome, (float Sun, float Block)? light)
    {
        var cell = feet.BlockCell();
        var chunk = VoxelCoords.ChunkPosOf(cell.X, cell.Y, cell.Z);
        var local = VoxelCoords.LocalOf(cell.X, cell.Y, cell.Z);
        var heading = Compass.HeadingFromYaw(yaw);
        var lightText = light is { } l
            ? string.Create(CultureInfo.InvariantCulture, $"sun {l.Sun:0}   block {l.Block:0}")
            : "light -";
        return
        [
            $"biome {biome ?? "-"}",
            lightText,
            $"chunk {(int)chunk.X} {(int)chunk.Y} {(int)chunk.Z}   local {local.X} {local.Y} {local.Z}",
            string.Create(CultureInfo.InvariantCulture,
                $"facing {Cardinal(yaw)}   yaw {heading:0}   pitch {pitch:0}"),
        ];
    }
}
