using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player;

/// <summary>
/// What standing on hot ground costs (GL-free): a block with a <c>hotGround</c> (<see cref="BlockType.HotGroundOf"/>: magma,
/// ember crystal) burns the feet resting on it. Worn boots hold off their <see cref="Items.GearInfo.Heatproof"/> share, as
/// gloves do for <see cref="HotCarry"/>. Singleplayer and the server read it alike.
/// </summary>
public static class HotGround
{
    /// <summary>What a player reads as they start to burn.</summary>
    public const string Warning = "The ground burns your feet: get off it, or wear heatproof boots";

    // How far under a block's top the feet may read and still rest on it (a rounded network position)
    private const float FeetTolerance = 0.05f;

    /// <summary>The damage a second of the hottest block the body with its eye at <paramref name="eye"/> rests on, 0 for
    /// none, in the air, or over an unloaded cell (it reads as air).</summary>
    public static float Under(Vector3 eye, ChunkManager chunks)
    {
        var feet = eye.Y - Camera.EyeHeight;
        var y = MathUtils.FloorToInt(feet - NetworkConfig.NetGroundProbeBlocks);
        // Feet lower than the cell's top stand on something else beside it (a slab)
        if (feet < y + 1f - FeetTolerance) return 0f;
        var hottest = 0f;
        for (var x = MathUtils.FloorToInt(eye.X - PlayerPhysics.PlayerRadius); x <= MathUtils.FloorToInt(eye.X + PlayerPhysics.PlayerRadius); x++)
        for (var z = MathUtils.FloorToInt(eye.Z - PlayerPhysics.PlayerRadius); z <= MathUtils.FloorToInt(eye.Z + PlayerPhysics.PlayerRadius); z++)
            hottest = MathF.Max(hottest, BlockType.HotGroundOf(chunks.GetBlockGlobal(x, y, z)));
        return hottest;
    }
}
