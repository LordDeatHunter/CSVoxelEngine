using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Structures.Citadels;

/// <summary>
/// One accepted sky citadel (<see cref="SkyCitadels"/>): its keep, its towers on neighboring islands and the bridges from
/// the keep to each, with the bounds of every cell it writes. Immutable.
/// </summary>
public sealed record CitadelSite(CitadelBuilding Keep, IReadOnlyList<CitadelBuilding> Towers, IReadOnlyList<CitadelBridge> Bridges)
{
    /// <summary>Every building, the keep first.</summary>
    public CitadelBuilding[] Buildings { get; } = [Keep, .. Towers];

    /// <summary>Whether any of its cells can lie in the column (<paramref name="x"/>, <paramref name="z"/>): a building's
    /// footprint or a bridge's box, rails included.</summary>
    internal bool Reaches(int x, int z)
    {
        foreach (var b in Buildings)
            if (Math.Abs(x - b.X) <= b.Template.Half && Math.Abs(z - b.Z) <= b.Template.Half) return true;
        for (var i = 0; i < Bridges.Count; i++)
        {
            var r = Bridges[i];
            if (x >= Math.Min(r.FromX, r.ToX) - 1 && x <= Math.Max(r.FromX, r.ToX) + 1
                && z >= Math.Min(r.FromZ, r.ToZ) - 1 && z <= Math.Max(r.FromZ, r.ToZ) + 1) return true;
        }
        return false;
    }

    /// <summary>The bounds of every cell it writes, inclusive (a bridge's rails and head room included).</summary>
    public int MinX { get; } = Bound(Keep, Towers, Bridges, b => b.X - b.Template.Half, r => Math.Min(r.FromX, r.ToX) - 1, Math.Min);

    /// <inheritdoc cref="MinX"/>
    public int MaxX { get; } = Bound(Keep, Towers, Bridges, b => b.X + b.Template.Half, r => Math.Max(r.FromX, r.ToX) + 1, Math.Max);

    /// <inheritdoc cref="MinX"/>
    public int MinZ { get; } = Bound(Keep, Towers, Bridges, b => b.Z - b.Template.Half, r => Math.Min(r.FromZ, r.ToZ) - 1, Math.Min);

    /// <inheritdoc cref="MinX"/>
    public int MaxZ { get; } = Bound(Keep, Towers, Bridges, b => b.Z + b.Template.Half, r => Math.Max(r.FromZ, r.ToZ) + 1, Math.Max);

    /// <inheritdoc cref="MinX"/>
    public int MinY { get; } = Bound(Keep, Towers, Bridges, b => b.OriginY, r => Math.Min(r.FromY, r.ToY), Math.Min);

    /// <inheritdoc cref="MinX"/>
    public int MaxY { get; } = Bound(Keep, Towers, Bridges, b => b.OriginY + b.Template.Height - 1, r => Math.Max(r.FromY, r.ToY) + 4, Math.Max);

    private static int Bound(CitadelBuilding keep, IReadOnlyList<CitadelBuilding> towers, IReadOnlyList<CitadelBridge> bridges,
        Func<CitadelBuilding, int> ofBuilding, Func<CitadelBridge, int> ofBridge, Func<int, int, int> pick)
    {
        var v = ofBuilding(keep);
        foreach (var t in towers) v = pick(v, ofBuilding(t));
        foreach (var b in bridges) v = pick(v, ofBridge(b));
        return v;
    }
}
