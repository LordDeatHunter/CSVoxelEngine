using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Hell;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// What the underground jungle is made of and what grows on it: the ground (moss, grass, mud, overgrown stone), the skin
/// of its walls and roof, the plants on its floor and what hangs from its roof. Every pick is a hash or a noise of the
/// cell's own position, so chunks agree on it.
/// </summary>
internal static class UnderJungleGround
{
    private const ulong GroundSalt = 0x6B31UL;
    private const ulong WallSalt = 0x6B32UL;
    private const ulong PlantSalt = 0x6B33UL;
    private const ulong HangSalt = 0x6B34UL;

    internal static readonly ushort Stone = Block("stone"), Water = Block("water"), Dirt = Block("dirt"), Mud = Block("mud"),
        Overgrown = Block("overgrown_stone");

    private static readonly ushort Grass = Block("grass"), Moss = Block("deep_moss"), GlowMoss = Block("glow_moss"),
        Fern = Block("fern"), TallGrass = Block("tall_grass"), Bush = Block("bush"), TallFern = Block("tall_fern"),
        TallFernTop = Block("tall_fern_top"), GiantLeaf = Block("giant_leaf"), GlowFern = Block("glow_fern"),
        GlowMushroom = Block("glow_mushroom"), Lampbell = Block("lampbell"), Vine = Block("jungle_vine"),
        Root = Block("hanging_root"), Lumen = Block("lumen_cluster");

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    /// <summary>The ground cell <paramref name="under"/> blocks under a column's surface cell (0 is the surface).</summary>
    internal static ushort GroundAt(in LandColumn column, int x, int z, int under)
    {
        var roll = HellBiomes.Hash(x, under, z, GroundSalt) & 0xFF;
        if (column.HasWater) return under == 0 || roll < 90 ? roll < 200 ? Mud : Overgrown : Stone;
        var moss = UnderJungleField.Moss(x, z);
        // Bare rock breaks through on its own patches and at the foot of the walls
        var rocky = moss < -0.42f || column.Edge < 4 && roll < 150;
        if (under > 0) return rocky ? Overgrown : under == 1 || roll < 128 ? Dirt : Stone;
        if (roll == 0) return GlowMoss;
        if (rocky) return roll < 170 ? Overgrown : Moss;
        if (column.Thicket > 150 && moss > 0.12f) return Mud;
        return moss > 0.02f + (roll - 128) * 0.0012f ? Moss : Grass;
    }

    /// <summary>The rock of a wall or roof cell the land opens.</summary>
    internal static ushort WallAt(int x, int y, int z)
    {
        var roll = HellBiomes.Hash(x, y, z, WallSalt) & 0x3FF;
        if (roll < 3) return GlowMoss;
        // Moss runs down the walls in curtains; bare stone shows between them
        var moss = UnderJungleField.Moss(x + (y >> 2), z - (y >> 2));
        return moss > 0.3f || roll < 60 ? Moss : moss > -0.3f || roll < 400 ? Overgrown : Stone;
    }

    /// <summary>What grows <paramref name="above"/> cells over a dry column's floor (0 is the floor cell), or air.</summary>
    internal static ushort PlantAt(in LandColumn column, int x, int z, int above)
    {
        if (above > 1 || column.Burrowed) return BlockType.Air;
        var hash = HellBiomes.Hash(x, 0, z, PlantSalt);
        var thicket = column.Thicket / 255f;
        if (SplitMix64.Unit(hash, 0) >= MathUtils.Lerp(UnderJungleConfig.OpenPlantChance, UnderJungleConfig.ThicketPlantChance, thicket))
            return BlockType.Air;
        var pick = SplitMix64.Unit(hash, 1);
        // The glowing ones are the land's bright points: a few anywhere, more in a bright section
        var glowing = 0.035f + 0.09f * column.Bright / 255f;
        if (pick < glowing)
            return above > 0 ? BlockType.Air : SplitMix64.Unit(hash, 2) switch { < 0.4f => GlowMushroom, < 0.7f => Lampbell, _ => GlowFern };
        pick = SplitMix64.Unit(hash, 3);
        if (pick < 0.05f + 0.12f * thicket && column.Roof - column.Floor > 2) return above == 0 ? TallFern : TallFernTop;
        if (above > 0) return BlockType.Air;
        return pick switch
        {
            < 0.38f => Fern,
            < 0.62f => TallGrass,
            < 0.9f => GiantLeaf,
            _ => Bush,
        };
    }

    /// <summary>What hangs <paramref name="down"/> cells under a column's roof (0 is the roof's own open cell), or air.</summary>
    internal static ushort HangingAt(in LandColumn column, int x, int z, int down)
    {
        if (down >= UnderJungleConfig.MaxHang || column.FallTop != LandColumn.None || column.Spring != LandColumn.None) return BlockType.Air;
        var hash = HellBiomes.Hash(x, 1, z, HangSalt);
        var rate = MathUtils.Lerp(UnderJungleConfig.DimClusterRate, UnderJungleConfig.BrightClusterRate, column.Bright / 255f);
        if (SplitMix64.Unit(hash, 0) * rate < 1f) return down == 0 ? Lumen : BlockType.Air;
        if ((hash >> 8) % UnderJungleConfig.HangRate != 0) return BlockType.Air;
        // Never so long that it bars the way under a low roof
        var room = (column.Roof - column.Surface) / 2;
        var length = Math.Min(1 + (int)(SplitMix64.Unit(hash, 1) * UnderJungleConfig.MaxHang), room);
        if (down >= length) return BlockType.Air;
        return SplitMix64.Unit(hash, 2) < 0.35f ? Root : Vine;
    }
}
