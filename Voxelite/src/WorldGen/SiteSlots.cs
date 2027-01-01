using System;

namespace VoxelEngine.WorldGen;

/// <summary>Where a cell's candidate stands and how far from there it can change a column, before its verdict; a
/// <paramref name="reach"/> of 0 where the cell rolls none.</summary>
internal delegate void SiteRoll(int gx, int gz, out float x, out float z, out float reach);

/// <summary>
/// One thread's memo of the hashed-site cells its last columns asked for (keep it in a <c>[ThreadStatic]</c> field), in front
/// of the shared cache of verdicts: one slot to each place of a square that repeats over the world. A slot holds the cell's
/// roll at once and its verdict only when a column lies within the candidate's reach (<see cref="Judged"/>), so scattered
/// columns never pay for the verdicts of candidates too far off to matter. Slots are stamped with the owner's cache epoch,
/// which it raises whenever its verdicts are dropped; epoch 0 is never valid.
/// </summary>
internal sealed class SiteSlots<TSite>(SiteRoll roll, Func<int, int, TSite> siteAt)
{
    // More than the cells one lookup spans on an axis, so a lookup's cells never share a slot
    private const int Side = 8;

    internal struct Slot
    {
        internal int Epoch, GX, GZ;
        internal float X, Z, Reach;
        internal bool IsJudged;
        internal TSite Site;
    }

    private readonly Slot[] _slots = new Slot[Side * Side];

    /// <summary>The slot of cell (<paramref name="gx"/>, <paramref name="gz"/>), rolled but not always judged.</summary>
    internal ref Slot At(int gx, int gz, int epoch)
    {
        ref var slot = ref _slots[(gx & (Side - 1)) * Side + (gz & (Side - 1))];
        if (slot.Epoch == epoch && slot.GX == gx && slot.GZ == gz) return ref slot;
        slot = new Slot { Epoch = epoch, GX = gx, GZ = gz };
        roll(gx, gz, out slot.X, out slot.Z, out slot.Reach);
        return ref slot;
    }

    /// <summary><paramref name="slot"/> with its verdict in <see cref="Slot.Site"/>.</summary>
    internal ref Slot Judged(ref Slot slot)
    {
        if (slot.IsJudged) return ref slot;
        var (gx, gz, epoch) = (slot.GX, slot.GZ, slot.Epoch);
        var site = siteAt(gx, gz);
        // A verdict reads the land, which may have taken this slot for another cell
        slot = ref At(gx, gz, epoch);
        (slot.Site, slot.IsJudged) = (site, true);
        return ref slot;
    }
}
