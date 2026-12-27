using System;
using VoxelEngine.Map;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// How a 2x2x2 group of blocks, or of finer cells, becomes one far-LOD cell: the one rule the whole far LOD reads.
/// A member is clear, solid or fluid by <see cref="MapColors.KindOf"/> (air, plants and torches are clear); a cover
/// (snow) is solid here, since <see cref="LodSnow"/> has already turned the thin layers into the block they lie on. The cell
/// is solid when at least the given number of its 8 members are; otherwise fluid when its fluid members are at least
/// as many as its clear ones; otherwise air. A solid cell takes the most common block among its exposed solid members
/// (a solid member with no solid member above it), falling back to the most common solid member, so a grass top
/// stays grass while the cells under it turn dirt and stone. A fluid cell takes its most common fluid and remembers
/// how high its fluid reaches, so a water sheet sits at the real surface. GL-free and thread-safe.
/// </summary>
internal static class LodCellRules
{
    /// <summary>
    /// Halves a cube grid of side <paramref name="inSide"/>: every 2x2x2 group of <paramref name="ids"/> becomes one
    /// entry of <paramref name="outIds"/> (side <c>inSide / 2</c>). Both grids index <c>(x * side + y) * side + z</c>.
    /// <paramref name="fluidTop"/> holds each input member's fluid height above its own bottom in blocks (null at the
    /// block level, where a fluid block's height is 0); <paramref name="outFluidTop"/> gets the same for the output,
    /// with an input member <paramref name="inCellBlocks"/> blocks tall. Returns whether any output cell is fluid.
    /// </summary>
    internal static bool Halve(ReadOnlySpan<ushort> ids, ReadOnlySpan<byte> fluidTop, int inSide, int inCellBlocks,
        int solidMinOfEight, Span<ushort> outIds, Span<byte> outFluidTop)
    {
        var outSide = inSide / 2;
        Span<ushort> members = stackalloc ushort[8];
        Span<bool> exposed = stackalloc bool[8];
        var anyFluid = false;
        for (var ox = 0; ox < outSide; ox++)
        for (var oy = 0; oy < outSide; oy++)
        for (var oz = 0; oz < outSide; oz++)
        {
            var o = (ox * outSide + oy) * outSide + oz;
            if (TryHalveUniform(ids, inSide, solidMinOfEight, ox * 2, oy * 2, oz * 2, out var uniform))
            {
                outIds[o] = uniform;
                outFluidTop[o] = 0;
                continue;
            }

            int solid = 0, fluid = 0, clear = 0, frayed = 0, top = -1;
            var m = 0;
            for (var dx = 0; dx < 2; dx++)
            for (var dy = 0; dy < 2; dy++)
            for (var dz = 0; dz < 2; dz++, m++)
            {
                var x = ox * 2 + dx;
                var y = oy * 2 + dy;
                var z = oz * 2 + dz;
                var i = (x * inSide + y) * inSide + z;
                var id = ids[i];
                members[m] = id;
                exposed[m] = false;
                switch (KindOf(id))
                {
                    case MapCellKind.Solid:
                        solid++;
                        exposed[m] = y + 1 >= inSide || KindOf(ids[i + inSide]) != MapCellKind.Solid;
                        break;
                    case MapCellKind.Fluid:
                        fluid++;
                        if (BlockType.IsFrayingFluid(id)) frayed++;
                        top = Math.Max(top, dy * inCellBlocks + (fluidTop.IsEmpty ? 0 : fluidTop[i]));
                        break;
                    default:
                        clear++;
                        break;
                }
            }

            outFluidTop[o] = 0;
            if (solid >= solidMinOfEight)
            {
                outIds[o] = MostCommon(members, exposed, MapCellKind.Solid, exposedOnly: true)
                    ?? MostCommon(members, exposed, MapCellKind.Solid, exposedOnly: false)!.Value;
            }
            // A fall is a few blocks thin, so one strand of it keeps the cell where a pool needs half
            else if (fluid > 0 && (fluid >= clear || frayed >= 2))
            {
                outIds[o] = MostCommon(members, exposed, MapCellKind.Fluid, exposedOnly: false)!.Value;
                outFluidTop[o] = (byte)top;
                anyFluid = true;
            }
            else
            {
                outIds[o] = 0;
            }
        }

        return anyFluid;
    }

    /// <summary>What block <paramref name="id"/> is in a far cell: a cover fills its cell like any solid block.</summary>
    internal static MapCellKind KindOf(ushort id) =>
        MapColors.KindOf(id) is var kind && kind == MapCellKind.Cover ? MapCellKind.Solid : kind;

    // The common case of deep stone and open air: all 8 members one solid or clear block. The full rule gives that
    // block (solid: every member is the most common, exposed or not) or air (clear), with no fluid top, so it is
    // answered without the member counts. A fluid group still takes the full rule, which works out its top.
    private static bool TryHalveUniform(ReadOnlySpan<ushort> ids, int inSide, int solidMinOfEight, int x0, int y0,
        int z0, out ushort id)
    {
        var i0 = (x0 * inSide + y0) * inSide + z0;
        id = ids[i0];
        var x1 = i0 + inSide * inSide;
        if (ids[i0 + 1] != id || ids[i0 + inSide] != id || ids[i0 + inSide + 1] != id ||
            ids[x1] != id || ids[x1 + 1] != id || ids[x1 + inSide] != id || ids[x1 + inSide + 1] != id)
            return false;

        var kind = KindOf(id);
        if (kind == MapCellKind.Fluid || (kind == MapCellKind.Solid && solidMinOfEight > 8)) return false;
        if (kind == MapCellKind.Clear) id = 0;
        return true;
    }

    // The most common member of the given kind (only the exposed ones if asked), the first seen winning a tie so the
    // pick never depends on anything but the members' order; null when there is none.
    private static ushort? MostCommon(ReadOnlySpan<ushort> members, ReadOnlySpan<bool> exposed, MapCellKind kind,
        bool exposedOnly)
    {
        ushort? best = null;
        var bestCount = 0;
        for (var a = 0; a < members.Length; a++)
        {
            if (exposedOnly && !exposed[a]) continue;
            if (KindOf(members[a]) != kind) continue;
            var count = 0;
            for (var b = 0; b < members.Length; b++)
                if (members[b] == members[a] && (!exposedOnly || exposed[b])) count++;
            if (count <= bestCount) continue;
            best = members[a];
            bestCount = count;
        }

        return best;
    }
}
