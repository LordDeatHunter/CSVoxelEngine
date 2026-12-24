using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Chambers.Forms;
using VoxelEngine.WorldGen.Features.Underground;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// The chamber caves (tuning <see cref="ChamberConfig"/>, Dynamic only): the larger caves, carved from signed distances
/// instead of thresholded noise. Domed rooms on a jittered 3D grid (<see cref="ChamberSites"/>) join their neighbors by
/// passages (<see cref="ChamberPassages"/>) and are furnished with landforms (<see cref="ChamberLayout"/>); the field
/// (<see cref="ChamberField"/>) blends them smoothly and warps them. <see cref="Carve"/> runs before the noise caves and
/// the worms: it opens its air in the freshly filled chunk and marks the landform cells it keeps, which those carvers
/// then leave alone, so a pillar is never undercut. <see cref="CellAt"/> is its point twin: it gathers the same sites
/// for the cell's chunk, reads the same lattice floats and decides by the same rule, so its answer is exactly the
/// chunk's, across every seam. Both evaluate the field exactly only in the lattice cells its surface can cross: a cell
/// whose corners all lie <see cref="ChamberField.SureMargin"/> outside is rock, one whose corners all lie that far inside
/// and that no form reaches is open.
/// </summary>
internal static class ChamberCaves
{
    private const int Stride = ChamberField.Stride;
    private const int Grid = Chunk.Size / Stride + 1;
    private const int GridCount = Grid * Grid * Grid;

    [ThreadStatic] private static List<ChamberSite>? t_sites;
    [ThreadStatic] private static List<ChamberForm>? t_forms;
    [ThreadStatic] private static List<int>? t_formSites;
    [ThreadStatic] private static float[]? t_lattice;
    [ThreadStatic] private static float[]? t_corners;
    [ThreadStatic] private static float[]? t_siteDistance;

    // What a lattice cell's corners say about its cells
    private enum Span8 { Rock, Open, Exact }

    /// <summary>Whether the current world digs chambers.</summary>
    internal static bool Active => ChamberConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>
    /// Opens the chambers' air in the chunk whose lowest corner is (x0, y0, z0) and sets the bit (index
    /// <see cref="Chunk.Idx"/>) of every landform cell it keeps in <paramref name="keep"/> (64 words, cleared by the
    /// caller). Returns whether it kept any cell. Only <paramref name="blocks"/> and <paramref name="keep"/> are written.
    /// </summary>
    internal static bool Carve(ushort[] blocks, ColumnData column, int x0, int y0, int z0, ulong[] keep)
    {
        var sites = t_sites ??= [];
        sites.Clear();
        var chunkBox = ChunkBox(x0, y0, z0);
        ChamberSites.Gather(chunkBox, sites);
        if (sites.Count == 0) return false;
        var forms = t_forms ??= [];
        var formSites = t_formSites ??= [];
        GatherForms(sites, chunkBox, forms, formSites);

        var lattice = t_lattice ??= new float[GridCount * ChamberField.Channels];
        var corners = t_corners ??= new float[GridCount];
        var distance = SiteDistances(sites.Count);
        for (var gx = 0; gx < Grid; gx++)
        for (var gy = 0; gy < Grid; gy++)
        for (var gz = 0; gz < Grid; gz++)
        {
            var g = (gx * Grid + gy) * Grid + gz;
            int px = x0 + gx * Stride, py = y0 + gy * Stride, pz = z0 + gz * Stride;
            var ch = lattice.AsSpan(g * ChamberField.Channels, ChamberField.Channels);
            ChamberField.SamplePoint(px, py, pz, ch);
            corners[g] = ChamberField.Evaluate(sites, px, py, pz, px, py, pz, ch, distance, out _);
        }

        Span<float> eight = stackalloc float[8];
        Span<float> cell = stackalloc float[ChamberField.Channels];
        var kept = false;
        for (var gx = 0; gx < Grid - 1; gx++)
        for (var gy = 0; gy < Grid - 1; gy++)
        for (var gz = 0; gz < Grid - 1; gz++)
        {
            for (var k = 0; k < 8; k++)
                eight[k] = corners[((gx + (k >> 2)) * Grid + gy + ((k >> 1) & 1)) * Grid + gz + (k & 1)];
            var span = Classify(eight, x0 + gx * Stride, y0 + gy * Stride, z0 + gz * Stride, forms);
            if (span == Span8.Rock) continue;
            for (var lx = 0; lx < Stride; lx++)
            for (var lz = 0; lz < Stride; lz++)
            {
                int x = gx * Stride + lx, z = gz * Stride + lz;
                var carveTop = column.CarveTop((x << Chunk.SizeShift) | z);
                for (var ly = 0; ly < Stride; ly++)
                {
                    var y = gy * Stride + ly;
                    if (carveTop - (y0 + y) < ChamberConfig.MinCellCover) continue;
                    var idx = Chunk.Idx(x, y, z);
                    if (span == Span8.Open)
                    {
                        blocks[idx] = BlockType.Air;
                        continue;
                    }
                    for (var c = 0; c < ChamberField.Channels; c++)
                    {
                        for (var k = 0; k < 8; k++)
                            eight[k] = lattice[((gx + (k >> 2)) * Grid + gy + ((k >> 1) & 1)) * Grid * ChamberField.Channels
                                               + (gz + (k & 1)) * ChamberField.Channels + c];
                        cell[c] = Blend(eight, lx, ly, lz);
                    }
                    switch (Decide(sites, distance, x0 + x, y0 + y, z0 + z, cell, forms, formSites))
                    {
                        case ChamberCell.Kept:
                            keep[idx >> 6] |= 1UL << (idx & 63);
                            kept = true;
                            break;
                        case ChamberCell.Open:
                            blocks[idx] = BlockType.Air;
                            break;
                    }
                }
            }
        }
        return kept;
    }

    /// <summary>
    /// The point twin of <see cref="Carve"/>: what carving the chunk holding world cell (x, y, z) makes of it.
    /// <paramref name="column"/> is that cell's chunk column and <paramref name="li"/> its column index.
    /// </summary>
    internal static ChamberCell CellAt(int x, int y, int z, ColumnData column, int li)
    {
        if (!Active || column.CarveTop(li) - y < ChamberConfig.MinCellCover) return ChamberCell.Rock;
        var sites = new List<ChamberSite>();
        var chunkBox = ChunkBox(x & ~Chunk.SizeMask, y & ~Chunk.SizeMask, z & ~Chunk.SizeMask);
        ChamberSites.Gather(chunkBox, sites);
        if (sites.Count == 0) return ChamberCell.Rock;
        var forms = new List<ChamberForm>();
        var formSites = new List<int>();
        GatherForms(sites, chunkBox, forms, formSites);

        var distance = new float[sites.Count];
        int bx = x & ~(Stride - 1), by = y & ~(Stride - 1), bz = z & ~(Stride - 1);
        var lattice = new float[8 * ChamberField.Channels];
        Span<float> eight = stackalloc float[8];
        for (var k = 0; k < 8; k++)
        {
            int px = bx + (k >> 2) * Stride, py = by + ((k >> 1) & 1) * Stride, pz = bz + (k & 1) * Stride;
            var ch = lattice.AsSpan(k * ChamberField.Channels, ChamberField.Channels);
            ChamberField.SamplePoint(px, py, pz, ch);
            eight[k] = ChamberField.Evaluate(sites, px, py, pz, px, py, pz, ch, distance, out _);
        }
        switch (Classify(eight, bx, by, bz, forms))
        {
            case Span8.Rock: return ChamberCell.Rock;
            case Span8.Open: return ChamberCell.Open;
        }

        Span<float> cell = stackalloc float[ChamberField.Channels];
        for (var c = 0; c < ChamberField.Channels; c++)
        {
            for (var k = 0; k < 8; k++) eight[k] = lattice[k * ChamberField.Channels + c];
            cell[c] = Blend(eight, x - bx, y - by, z - bz);
        }
        return Decide(sites, distance, x, y, z, cell, forms, formSites);
    }

    /// <summary>Whether bit <paramref name="idx"/> of a keep mask is set.</summary>
    internal static bool IsKept(ulong[]? keep, int idx) => keep is not null && (keep[idx >> 6] & (1UL << (idx & 63))) != 0;

    // The lattice cell with lowest corner (x, y, z) and the field at its eight corners: rock or open throughout when
    // the corners lie surely to one side (open only where no form reaches in), otherwise decided cell by cell
    private static Span8 Classify(ReadOnlySpan<float> corners, int x, int y, int z, List<ChamberForm> forms)
    {
        float min = float.MaxValue, max = float.MinValue;
        foreach (var c in corners)
        {
            min = MathF.Min(min, c);
            max = MathF.Max(max, c);
        }
        if (min > ChamberField.SureMargin) return Span8.Rock;
        if (max >= -ChamberField.SureMargin) return Span8.Exact;
        var box = new ChamberBox(x, y, z, x + Stride - 1, y + Stride - 1, z + Stride - 1);
        foreach (var form in forms)
            if (form.Bounds.Intersects(box)) return Span8.Exact;
        return Span8.Open;
    }

    // The rule both twins share: a landform keeps its cell inside its own chamber (and the thin shell round it) unless a
    // passage runs through it; otherwise the field opens what it holds
    private static ChamberCell Decide(List<ChamberSite> sites, Span<float> distance, int x, int y, int z, ReadOnlySpan<float> ch,
        List<ChamberForm> forms, List<int> formSites)
    {
        var total = ChamberField.Evaluate(sites, x, y, z, x + 0.5f, y + 0.5f, z + 0.5f, ch, distance, out var inPassage);
        if (!inPassage)
        {
            for (var j = 0; j < forms.Count; j++)
            {
                var own = distance[formSites[j]];
                if (own >= 2f) continue;
                var form = forms[j];
                if (form.Bounds.Contains(x, y, z) && form.Contains(x, y, z, own)) return ChamberCell.Kept;
            }
        }
        return total < 0f ? ChamberCell.Open : ChamberCell.Rock;
    }

    // The forms of the gathered sites that reach into the chunk's box, each with its site's index
    private static void GatherForms(List<ChamberSite> sites, in ChamberBox box, List<ChamberForm> forms, List<int> formSites)
    {
        forms.Clear();
        formSites.Clear();
        for (var i = 0; i < sites.Count; i++)
            foreach (var form in sites[i].Forms)
            {
                if (!form.Bounds.Intersects(box)) continue;
                forms.Add(form);
                formSites.Add(i);
            }
    }

    // The box a chunk gathers its sites for: its cells and the lattice points on its far faces
    private static ChamberBox ChunkBox(int x0, int y0, int z0) =>
        new(x0, y0, z0, x0 + Chunk.Size, y0 + Chunk.Size, z0 + Chunk.Size);

    private static float Blend(ReadOnlySpan<float> c, int lx, int ly, int lz) => OreNoiseLattice.Trilinear(
        c[0], c[1], c[2], c[3], c[4], c[5], c[6], c[7],
        (lx + 0.5f) / Stride, (ly + 0.5f) / Stride, (lz + 0.5f) / Stride);

    private static float[] SiteDistances(int count)
    {
        var d = t_siteDistance;
        if (d is null || d.Length < count) t_siteDistance = d = new float[Math.Max(count, 32)];
        return d;
    }
}
