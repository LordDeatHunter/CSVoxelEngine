using System;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.VisualTest;

/// <summary>
/// A scenario's <c>statue</c> step: a Lost Garden statue stood anywhere, posed and holding as the step says, so a stage can
/// show every pose without a garden (<see cref="Simulation.Garden.GardenStatues.StandLoose"/>). Its <c>yaw</c> is read like
/// the camera's (-90 faces -z), its <c>headYaw</c> and <c>headPitch</c> as degrees from its body, positive to its left and
/// up. A <c>statuecrumble</c> step breaks them all.
/// </summary>
internal static class ScenarioStatues
{
    /// <summary>The statue a step stands with its lower cell at <paramref name="cell"/>.</summary>
    internal static GardenStatueSpot Read(JsonElement element, Vector3 cell, float yaw, int index)
    {
        var sign = StatueSign.None;
        if (element.TryGetProperty("sign", out var name)
            && (!Enum.TryParse(name.GetString(), ignoreCase: true, out sign) || !Enum.IsDefined(sign)))
            throw new InvalidOperationException($"Step {index} (statue) has the unknown sign '{name}'.");
        var (x, y, z) = cell.BlockCell();
        return new GardenStatueSpot(x, z, y, StatueBody.YawOf(MathUtils.CosDeg(yaw), MathUtils.SinDeg(yaw)),
            Radians(element, "headYaw"), Radians(element, "headPitch"),
            element.TryGetProperty("holds", out var holds) && holds.GetBoolean(), sign);
    }

    /// <summary>Sets the statue's two blocks and its figure over them, holding <paramref name="item"/> (null for
    /// nothing).</summary>
    internal static void Stand(World world, GardenStatueSpot spot, string? item)
    {
        var chunks = world.GetChunkManager();
        Set(chunks, new Vector3(spot.U, spot.Y, spot.V), GardenPalette.StatueOf(spot.Sign));
        Set(chunks, new Vector3(spot.U, spot.Y + 1, spot.V), GardenPalette.StatueUpper);
        var statue = world.Landmarks.Statues.StandLoose(spot);
        if (item != null) world.Landmarks.Statues.SetHeld(statue, ContentRegistry.Require(item));
    }

    private static void Set(ChunkManager chunks, Vector3 cell, ushort block)
    {
        var (x, y, z) = cell.BlockCell();
        var chunk = chunks.ChunkAt(x, y, z)
            ?? throw new InvalidOperationException($"A statue step stands at {cell}, which is not in a loaded chunk.");
        chunk.PlaceBlockAt(cell, block, chunks, 0);
    }

    private static float Radians(JsonElement element, string field) =>
        element.TryGetProperty(field, out var value) && value.TryGetSingle(out var degrees) ? MathUtils.ToRadians(degrees) : 0f;
}
