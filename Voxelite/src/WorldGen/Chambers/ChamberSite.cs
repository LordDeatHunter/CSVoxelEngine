using VoxelEngine.WorldGen.Chambers.Forms;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// One chamber as carved: its domes (the main one first, then satellites and a sinkhole's lower room), its sinkhole
/// shafts, the passages it owns (each joined pair's passage is owned by the lower cell key of the two), its landforms
/// and the themes they came from. <see cref="Box"/> bounds every cell its domes, shafts and forms can touch, the warp
/// and the blend included; <see cref="Reach"/> adds its passages. Immutable once built.
/// </summary>
internal sealed class ChamberSite(
    (int X, int Y, int Z) cell,
    ChamberCandidate main,
    ChamberDome[] domes,
    ChamberShaft[] shafts,
    ChamberPassage[] passages,
    ChamberForm[] forms,
    ChamberTheme[] themes,
    int links,
    ChamberBox box,
    ChamberBox reach)
{
    /// <summary>The site cell.</summary>
    public (int X, int Y, int Z) Cell { get; } = cell;

    /// <summary>The candidate the site grew from: the main dome's floor center, radius and height.</summary>
    public ChamberCandidate Main { get; } = main;

    public ChamberDome[] Domes { get; } = domes;
    public ChamberShaft[] Shafts { get; } = shafts;
    public ChamberPassage[] Passages { get; } = passages;
    public ChamberForm[] Forms { get; } = forms;
    public ChamberTheme[] Themes { get; } = themes;

    /// <summary>How many neighbors the chamber joins, whichever of the two owns the passage; never 0.</summary>
    public int Links { get; } = links;

    /// <summary>The cells the domes, shafts and forms can touch.</summary>
    public ChamberBox Box { get; } = box;

    /// <summary>The cells anything the site carves or keeps can touch, its passages included.</summary>
    public ChamberBox Reach { get; } = reach;
}
