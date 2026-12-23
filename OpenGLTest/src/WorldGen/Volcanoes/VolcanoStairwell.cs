namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// A square stairwell of the volcano dungeon, pure integer geometry: a stair <see cref="Width"/> wide winding down round
/// a solid brick core, four straight runs a loop with a flat landing in every corner. A run falls half a block per cell
/// (a slab on every other one), so a loop falls <see cref="WorldGenerationConfig.VolcanoStairwellLoopDrop"/> blocks and
/// a whole number of loops brings the stair back to the corner it left: the doors of both floors stand in the same
/// wall. Each flight is a sloped tunnel <see cref="Headroom"/> high under the one above, and a magma stud glows in the
/// core at every landing. Cells are (p, q) from the stairwell's low corner, the door corner; heights are standing cells.
/// </summary>
internal static class VolcanoStairwell
{
    /// <summary>The stair's width, and the side of each corner landing.</summary>
    internal const int Width = 3;

    private const int Run = 2 * WorldGenerationConfig.VolcanoStairwellLoopDrop / 4;
    private const int Loop = 4 * Run;
    private const int Headroom = 4;
    private const int Lining = WorldGenerationConfig.VolcanoShaftLining;

    /// <summary>The side of the stairwell's square footprint.</summary>
    internal const int Side = 2 * Width + Run;

    /// <summary>
    /// A stairwell cell: a flight's air, slab or floor (<paramref name="open"/>, which wins over any neighbor's
    /// shell), the core, its studs and the shell round the well, or <see cref="VolcanoCell.None"/> outside it.
    /// <paramref name="top"/> is the standing height of the upper door's landing.
    /// </summary>
    internal static VolcanoCell Cell(int p, int q, int y, int top, int loops, out bool open)
    {
        open = false;
        var bottom = top - loops * WorldGenerationConfig.VolcanoStairwellLoopDrop;
        if (p < -Lining || q < -Lining || p >= Side + Lining || q >= Side + Lining
            || y < bottom - 1 - Lining || y >= top + Headroom + Lining) return VolcanoCell.None;
        if (p < 0 || q < 0 || p >= Side || q >= Side) return VolcanoCell.Brick;
        if (!TryPhase(p, q, out var phase)) return CoreCell(p, q, y, top);

        // The flight whose surface lies nearest under this cell, counted in half-steps down from the top landing
        var need = 2 * top - 2 * y - phase;
        var turn = FloorDiv(need + Loop - 1 - 4, Loop);
        var along = phase + Loop * turn;
        var rel = Loop * turn - need;
        if (along < 0 || along > loops * Loop || rel >= 2 * Headroom) return VolcanoCell.Brick;
        open = true;
        if (rel >= 0) return VolcanoCell.Air;
        return rel == -1 ? VolcanoCell.Slab : VolcanoCell.Paving;
    }

    // How far down a loop a stair column lies, in half-steps: 0 on the door corner, Run more on each next corner, and
    // Loop on the last cells of the fourth run, level with the door corner of the loop below
    private static bool TryPhase(int p, int q, out int phase)
    {
        const int far = Side - Width;
        phase = 0;
        if (p < Width) phase = q < Width ? 0 : q >= far ? Run : q - Width + 1;
        else if (q >= far) phase = p >= far ? 2 * Run : Run + p - Width + 1;
        else if (p >= far) phase = q < Width ? 3 * Run : 2 * Run + far - q;
        else if (q < Width) phase = 3 * Run + far - p;
        else return false;
        return true;
    }

    // The core: brick, with a magma stud at head height in its corner beside every landing
    private static VolcanoCell CoreCell(int p, int q, int y, int top)
    {
        const int far = Side - Width - 1;
        var corner = (p == Width, q == Width, p == far, q == far) switch
        {
            (true, true, _, _) => 0,
            (true, _, _, true) => 1,
            (_, _, true, true) => 2,
            (_, true, true, _) => 3,
            _ => -1
        };
        if (corner < 0) return VolcanoCell.Brick;
        return VolcanoShaft.Mod(top + 1 - corner * Run / 2 - y, WorldGenerationConfig.VolcanoStairwellLoopDrop) == 0
            ? VolcanoCell.Ember : VolcanoCell.Brick;
    }

    private static int FloorDiv(int value, int divisor) => (value - VolcanoShaft.Mod(value, divisor)) / divisor;
}
