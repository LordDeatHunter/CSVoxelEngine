using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// A deck whose far corner has lost its rope: the floor sinks toward it half a block at a time, boards have fallen, what was
/// left of the rope hangs in the rock over it, and the goods have slid down into that corner.
/// </summary>
internal static class BrokenPlatform
{
    internal static void Build(PlatformKit kit)
    {
        int u1 = kit.Site.HalfU, v1 = kit.Site.HalfV, wayV = kit.Site.WayV;
        var low = wayV > 0 ? -1 : 1;
        float alongU = MathUtils.Lerp(0.65f, 1f, kit.Roll(2)), alongV = MathUtils.Lerp(0.4f, 0.7f, kit.Roll(3));

        for (var u = -u1; u <= u1; u++)
        for (var v = -v1; v <= v1; v++)
        {
            var corner = Math.Abs(u) == u1 && Math.Abs(v) == v1;
            var half = Sunk(u, v);
            // The posts stand on whole boards
            if (corner) half -= half % 2;
            var row = -(half / 2);
            var fallen = !corner && !kit.IsLane(u, v) && kit.RollAt(u, 0, v, 2) < HangingPlatformConfig.FallenShare;
            if (!fallen) kit.Put(u, row, v, half % 2 == 0 ? Planks : PlankSlab);
            if (Math.Abs(v) == v1 || v == 0) kit.Put(u, row - 1, v, Beam, kit.AlongU);

            if (corner && (u, v) == (-u1, low * v1))
            {
                kit.HangStub(u, v, 2 + (int)(kit.Roll(4) * 4f));
                kit.Hang(u, v, row - 2, row - 3 - (int)(kit.Roll(5) * 4f), kit.StrandBlock);
            }
            else if (corner)
            {
                kit.HangCorner(u, v, Beam, row + 1);
            }
            else if (!fallen && half % 2 == 0 && (Math.Abs(u) == u1 || Math.Abs(v) == v1) && !kit.IsLane(u, v) && kit.RollAt(u, 1, v, 3) < 0.6f)
            {
                kit.Put(u, row + 1, v, Fence);
            }
            else if (!fallen && kit.RollAt(u, 1, v, 4) < 0.14f && kit.IsOpen(u, row - 1, v))
            {
                kit.Hang(u, v, row - 1, row - 1 - (int)(kit.RollAt(u, 1, v, 5) * 4f), Vine);
            }
        }

        Slide(kit, -u1, low * v1);
        return;

        // How many half blocks a cell has sunk: none where the way comes in, one more at a time from there
        int Sunk(int u, int v) => Math.Max(0, (int)((u1 - u) * alongU + (v - wayV) * low * alongV));
    }

    // The goods lie on the whole boards nearest the low corner
    private static void Slide(PlatformKit kit, int cornerU, int cornerV)
    {
        var left = 3 + (int)(kit.Roll(6) * 3f);
        var chest = kit.Roll(8) < HangingPlatformConfig.ChestChance;
        for (var away = 1; away <= 4 && left > 0; away++)
        for (var i = 0; i <= away && left > 0; i++)
        {
            int u = cornerU - Math.Sign(cornerU) * i, v = cornerV - Math.Sign(cornerV) * (away - i);
            if (kit.IsLane(u, v)) continue;
            for (var row = 0; row > -HangingSite.Under / 2; row--)
            {
                if (kit.At(u, row, v) != Planks) continue;
                if (!kit.IsOpen(u, row + 1, v)) break;
                if (chest) kit.PutFacing(u, row + 1, v, PlatformGoods.Better(kit, HomeChest), 0, -Math.Sign(cornerV));
                else PlatformGoods.PutStore(kit, u, row + 1, v, kit.RollAt(u, row, v, 6) < 0.4f ? Provisions : kit.RollAt(u, row, v, 6) < 0.8f ? Crate : Pot);
                chest = false;
                left--;
                break;
            }
        }
    }
}
