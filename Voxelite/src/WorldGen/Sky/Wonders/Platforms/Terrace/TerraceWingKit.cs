using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

/// <summary>The builder's hands of one <see cref="TerraceWing"/>: a <see cref="PlatformKit"/> in the wing's own cells (a, b), rows counted
/// from its floor.</summary>
internal readonly record struct TerraceWingKit(PlatformKit Kit, TerraceWing Wing)
{
    /// <summary>The states of a beam along a and along b.</summary>
    internal byte AlongA => Wing.OutU != 0 ? Kit.AlongU : Kit.AlongV;
    internal byte AlongB => Wing.OutU != 0 ? Kit.AlongV : Kit.AlongU;

    internal void Put(int a, int row, int b, ushort block, byte state = 0)
    {
        var (u, v) = Wing.At(a, b);
        Kit.Put(u, Wing.Row + row, v, block, state);
    }

    internal void PutFacing(int a, int row, int b, ushort block, int da, int db)
    {
        var (u, v) = Wing.At(a, b);
        var (du, dv) = Wing.Turned(da, db);
        Kit.PutFacing(u, Wing.Row + row, v, block, du, dv);
    }

    internal void HangFromRock(int a, int b, int row)
    {
        var (u, v) = Wing.At(a, b);
        Kit.HangFromRock(u, v, Wing.Row + row);
    }

    internal void FlowerBed(int a, int b)
    {
        var (u, v) = Wing.At(a, b);
        PlatformGoods.FlowerBed(Kit, u, v, Planks, Wing.Row);
    }
}
