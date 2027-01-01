using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Interaction;

/// <summary>
/// Where a mined block's damage is kept between hits: a natural tree's wood for good (<see cref="WoodDamage"/>, drawn as
/// the bite in its face), any other block for a while (<see cref="BlockWear"/>, drawn as its cracks). The local player's
/// mining, a server judging its players' and a client mirroring its server's all read and write it here, so whoever hits
/// a block next counts on from what everyone dealt. GL-free; main thread only.
/// </summary>
public static class MinedDamage
{
    /// <summary>Whether the cell is wood a tree grew (never a placed, detached log), which keeps its damage for good.</summary>
    public static bool IsNaturalWood(ushort id, byte state) => BlockType.IsTreeWood(id) && !WoodState.IsDetached(state);

    /// <summary>The damage the block <paramref name="id"/> in state <paramref name="state"/> at the cell already took.</summary>
    public static float Of(ChunkManager chunks, int x, int y, int z, ushort id, byte state)
    {
        if (!IsNaturalWood(id, state)) return chunks.Wear.DamageOf(x, y, z, id);
        return chunks.ChopDamage.TryGet(x, y, z, out var chop) ? chop.Damage : 0f;
    }

    /// <summary>Keeps <paramref name="damage"/> (in all, not a delta) on that block; <paramref name="face"/> is the side
    /// face hit (0..3, else <see cref="WoodDamage.NoFace"/>). Returns whether the bite drawn in its face got deeper or
    /// shallower, so its chunk needs a remesh.</summary>
    public static bool Keep(ChunkManager chunks, int x, int y, int z, ushort id, byte state, float damage, int face)
    {
        if (!IsNaturalWood(id, state))
        {
            chunks.Wear.Set(x, y, z, id, damage);
            return false;
        }
        var hardness = Mining.HardnessOf(id, state);
        var before = BiteDepth(chunks.ChopDamage, x, y, z, hardness);
        chunks.ChopDamage.Set(x, y, z, damage, face);
        return BiteDepth(chunks.ChopDamage, x, y, z, hardness) != before;
    }

    // How deep the slit of the cell's stored damage is (0 with no damage or no side face)
    private static int BiteDepth(WoodDamage damage, int x, int y, int z, float hardness) =>
        damage.TryGet(x, y, z, out var entry) && entry.Face != WoodDamage.NoFace
            ? WoodDamage.BiteDepthPx(entry.Damage, hardness) : 0;
}
