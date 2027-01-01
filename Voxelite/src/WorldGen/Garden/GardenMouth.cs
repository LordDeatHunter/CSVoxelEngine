using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// The garden's one way in, GL-free and pure: a hump of mossy rock on the hill's foot with the entrance tunnel's open end
/// in it, a leafy arch over that end with vines hanging from it, a torch on either side, the boss's emblem in the rock
/// beside it at eye height, and outside a short worn path of gravel and stepping stones with a few mushrooms for lights
/// and the garden's waystone. Everything in the garden's own frame: the mouth opens toward -u.
/// </summary>
internal static class GardenMouth
{
    /// <summary>The first column inside: the face of the rock.</summary>
    internal const int FaceU = GardenLayoutBuilder.MouthU;

    /// <summary>The emblem's place in the face, in rows over the ground and columns across.</summary>
    internal const int EmblemRow = 2;
    internal const int EmblemV = 4;

    // The tunnel's half-width and the row of the arch over it
    private const int TunnelHalf = 2;
    private const int ArchRow = 6;
    private const int TorchRow = 3;

    // The rock hump: its height, how far back into the hill it runs, and its half-width with the level part of it
    private const int RockHeight = 13;
    private const int RockBackU = -30;
    private const int RockLevelU = -39;
    private const int RockHalf = 13;
    private const int RockLevelHalf = 7;

    // The flat ground in front, and the path on it
    private const int ApproachHalf = 9;
    private const int ApproachEndU = -66;
    private const int PathEndU = FaceU - 13;
    private const int LightStep = 4;

    private const int WaystoneU = FaceU - 9;
    private const int WaystoneV = 6;

    private const ulong Salt = 0x474D4FUL;

    /// <summary>Whether the local column lies on the level ground in front of the mouth.</summary>
    internal static bool OnApproach(int u, int v) => u >= ApproachEndU && u <= FaceU + 3 && Math.Abs(v) <= ApproachHalf;

    /// <summary>The rows of the mouth's rock over the ground at the local column; 0 off it. Over the tunnel it is high
    /// enough to cover the tunnel's shell with <see cref="GardenConfig.CoverBlocks"/> more, until the hill does.</summary>
    internal static int RockRows(int u, int v)
    {
        var across = Math.Abs(v);
        // Boulders before the face, clear of the path and the emblem
        if (u == FaceU - 1) return across is >= 6 and <= 11 ? 3 + (v & 1) : 0;
        if (u == FaceU - 2) return across is >= 7 and <= 9 ? 1 + (v & 1) : 0;
        if (u < FaceU || u > RockBackU || across >= RockHalf) return 0;

        float rows = RockHeight;
        if (across > RockLevelHalf)
        {
            var t = (across - RockLevelHalf) / (float)(RockHalf - RockLevelHalf);
            rows *= MathF.Sqrt(1f - t * t);
        }
        if (u > RockLevelU) rows *= 1f - (u - RockLevelU) / (float)(RockBackU - RockLevelU + 1);
        // A row more here and there, so the top is not a slab
        return (int)rows + ((u * 7 + v * 13 & 3) == 0 ? 1 : 0);
    }

    /// <summary>The lower cell of the garden's waystone, in the world: beside the path, on a one-block footing where its
    /// two halves would otherwise lie in two chunks stacked one on the other, so one chunk always writes it whole.</summary>
    internal static (int X, int Y, int Z) WaystoneCell(GardenSite site)
    {
        var (x, z) = site.ToWorld(WaystoneU, WaystoneV);
        return (x, site.BaseY + 1 + FootingRows(site), z);
    }

    /// <summary>The cell the mouth writes at local (<paramref name="u"/>, <paramref name="v"/>), world row
    /// <paramref name="y"/>, over the hill's rock and the tunnel's shell, or <see cref="StructureCell.None"/>.</summary>
    internal static int CellAt(GardenSite site, int u, int y, int v)
    {
        var h = y - site.BaseY;
        if (u > FaceU || h < 0 || h > RockHeight) return StructureCell.None;
        if (u == FaceU) return FaceCell(site, u, h, v);
        if (u == FaceU - 1 && h > 0)
        {
            var cell = BeforeFaceCell(site, u, h, v);
            if (cell != StructureCell.None) return cell;
        }
        if (u == WaystoneU && v == WaystoneV) return WaystoneColumn(site, h);
        return PathCell(site, u, h, v);
    }

    // The frame of the opening: leaves over it and, in places, down its sides, rock behind the torches, the emblem
    private static int FaceCell(GardenSite site, int u, int h, int v)
    {
        var across = Math.Abs(v);
        if (h == EmblemRow && v == EmblemV)
        {
            var emblem = site.Layout.Boss == GardenBossKind.OldBloom ? GardenPalette.EmblemBloom : GardenPalette.EmblemAntler;
            return GardenDressing.Turned(site, emblem, -1, 0);
        }
        if (h == ArchRow && across <= TunnelHalf + 1) return GardenPalette.Leaves;
        if (across != TunnelHalf + 1 || h is < 1 or > ArchRow) return StructureCell.None;
        return h != TorchRow && GardenDressing.Hash(site, u, h, v, Salt) % 3 != 0 ? GardenPalette.Leaves : GardenPalette.Cobble;
    }

    // Hung before the face: the arch's outer leaves and the vines under them, a torch on either side, vines on the rock
    private static int BeforeFaceCell(GardenSite site, int u, int h, int v)
    {
        var across = Math.Abs(v);
        if (across <= TunnelHalf + 1)
        {
            if (h == ArchRow) return GardenPalette.Leaves;
            if (across == TunnelHalf + 1 && h == TorchRow) return GardenDressing.Turned(site, GardenPalette.WallTorch, -1, 0);
            // Two rows of vine at the sides of the opening, one toward its middle, none in a body's face
            if (across > 0 && h < ArchRow && h >= ArchRow - across && h > TorchRow) return GardenPalette.HangingVine;
            return StructureCell.None;
        }
        if (across <= EmblemV || h <= RockRows(u, v) || h > RockRows(FaceU, v)) return StructureCell.None;
        return GardenDressing.Hash(site, u, h >> 1, v, Salt) % 5 < 2
            ? GardenDressing.Turned(site, GardenPalette.WallVine, -1, 0)
            : StructureCell.None;
    }

    private static int WaystoneColumn(GardenSite site, int h)
    {
        var footing = FootingRows(site);
        if (h == footing + 1) return GardenDressing.Turned(site, GardenPalette.Waystone, 1, 0);
        if (h == footing + 2) return GardenDressing.Turned(site, GardenPalette.WaystoneUpper, 1, 0);
        return h > 0 && h <= footing ? GardenPalette.Rock : StructureCell.None;
    }

    private static int FootingRows(GardenSite site)
    {
        var row = (site.BaseY + 1) % Chunk.Size;
        return row == Chunk.Size - 1 ? 1 : 0;
    }

    // The worn path, winding a little, its rim broken off here and there, the plants on it gone
    private static int PathCell(GardenSite site, int u, int h, int v)
    {
        if (u < PathEndU || h > 2) return StructureCell.None;
        var middle = (int)MathF.Round(1.2f * MathF.Sin((FaceU - u) * 0.4f));
        var across = v - middle;
        var step = FaceU - u;
        if (h == 1 && step % LightStep == 3 && across == ((step / LightStep & 1) == 0 ? 2 : -2)) return GardenPalette.HoneyMushroom;

        var hash = GardenDressing.Hash(site, u, 0, v, Salt);
        if (Math.Abs(across) > 1 || (across != 0 && hash % 4 == 0 && step > 2)) return StructureCell.None;
        if (h > 0) return BlockType.Air;
        return (hash >> 8) % 3 == 0 ? GardenPalette.Rock : GardenPalette.PathGravel;
    }
}
