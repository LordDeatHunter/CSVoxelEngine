using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// One accepted waterfall (<see cref="WaterfallSites"/>), in its own frame: the spring's first lane column
/// (<see cref="SpringX"/>, <see cref="SpringZ"/>), the unit step (<see cref="DirX"/>, <see cref="DirZ"/>) from the cliff toward the
/// water ("along") and the unit step (<see cref="AcrossX"/>, <see cref="AcrossZ"/>) to the next lane ("across"). Along 0 is the
/// spring's row, along 1 the fall's own column at the cliff foot and along 1..<see cref="Slot"/> the slot cut down to
/// the water; across 0..<see cref="Width"/>-1 are the lanes. The water stands at <see cref="Level"/>, and the spring
/// opens at <see cref="SpringY"/>, one block under the cliff top. <c>default</c> (not <see cref="Accepted"/>) is a
/// cell with no waterfall.
/// </summary>
internal readonly record struct WaterfallSite(bool Accepted, int SpringX, int SpringZ, int DirX, int DirZ,
    int AcrossX, int AcrossZ, int Width, int Slot, int Level, int SpringY)
{
    /// <summary>How far along the cliff-to-water axis the column (x, z) lies from the spring's row.</summary>
    internal int Along(int x, int z) => (x - SpringX) * DirX + (z - SpringZ) * DirZ;

    /// <summary>Which lane the column (x, z) lies in (0..<see cref="Width"/>-1 inside the fall).</summary>
    internal int Across(int x, int z) => (x - SpringX) * AcrossX + (z - SpringZ) * AcrossZ;

    /// <summary>The world column at (<paramref name="along"/>, <paramref name="across"/>) in the site's frame.</summary>
    internal (int X, int Z) At(int along, int across) =>
        (SpringX + along * DirX + across * AcrossX, SpringZ + along * DirZ + across * AcrossZ);

    /// <summary>Whether lane <paramref name="across"/> is one the slot cuts: the fall's own lanes and
    /// <see cref="BigWaterConfig.WaterfallSlotPad"/> more on each side.</summary>
    internal bool InSlot(int across) =>
        across >= -BigWaterConfig.WaterfallSlotPad && across < Width + BigWaterConfig.WaterfallSlotPad;

    /// <summary>The site's world box: the slot, its walls, the spring row and the row behind it.</summary>
    internal (int MinX, int MinZ, int MaxX, int MaxZ) Box
    {
        get
        {
            var (ax, az) = At(-1, -BigWaterConfig.WaterfallSlotPad - 1);
            var (bx, bz) = At(Slot, Width + BigWaterConfig.WaterfallSlotPad);
            return (Math.Min(ax, bx), Math.Min(az, bz), Math.Max(ax, bx), Math.Max(az, bz));
        }
    }
}
