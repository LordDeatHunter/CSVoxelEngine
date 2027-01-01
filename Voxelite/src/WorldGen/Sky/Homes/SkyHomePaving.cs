using VoxelEngine.Content;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>What the paths and yards of the sky people are laid with: worn tiles with the turf coming through at their edges,
/// brick stairs where they climb, rough stone under them.</summary>
internal static class SkyHomePaving
{
    private const int Salt = 0x50415645;

    /// <summary>The rough stone a path stands on over falling land.</summary>
    internal static readonly ushort Foot = ContentRegistry.RequireBlock("cobbled_skystone").Id;

    private static readonly ushort Tiles = ContentRegistry.RequireBlock("skystone_tiles").Id;
    private static readonly ushort Bricks = ContentRegistry.RequireBlock("skystone_bricks").Id;
    private static readonly ushort Stairs = ContentRegistry.RequireBlock("skystone_bricks_stairs").Id;

    /// <summary>The paving of a path column: whole along its middle, gone to turf in places at its edges where the path lies
    /// on the land itself (<paramref name="onLand"/>).</summary>
    internal static int Path(int x, int z, bool middle, bool onLand)
    {
        var roll = Roll(x, z);
        if (onLand && roll < (middle ? 0.08f : 0.45f)) return StructureCell.None;
        return StructureCell.Pack(roll > 0.86f ? Foot : Tiles, 0);
    }

    /// <summary>The paving of a yard column <paramref name="far"/> of the way from its middle to its edge: a ring of bricks
    /// halfway, tiles inside it, more and more turf outside.</summary>
    internal static int Yard(int x, int z, float far, bool onLand)
    {
        var roll = Roll(x, z);
        if (far is > 0.52f and < 0.68f) return StructureCell.Pack(roll > 0.9f ? Foot : Bricks, 0);
        if (onLand && roll < (far < 0.6f ? 0.06f : 0.35f + 0.4f * far * far)) return StructureCell.None;
        return StructureCell.Pack(roll > 0.88f ? Foot : Tiles, 0);
    }

    /// <summary>A stair rising toward <paramref name="facing"/>.</summary>
    internal static int Step(int facing) => StructureCell.Pack(Stairs, (byte)facing);

    private static float Roll(int x, int z) => SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ Salt), 0);
}
