using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Crucibles;

/// <summary>
/// The pieces a crucible's pending (charged, not yet melted) metal stands for: what the kiln draws over the rim, and
/// what comes back out when the vessel leaves the hearth. GL-free.
/// </summary>
public static class CrucibleCharge
{
    /// <summary>The item a waiting piece of <paramref name="material"/> stands for: the last thing charged in when it
    /// melts into that metal, else an input that does (a crushed ore first, then the smallest, the lowest id on a tie);
    /// 0 when none melts into it. A salvaged item is scrap the moment it is charged (<see cref="MeltRecipe.Salvage"/>), so
    /// taking the vessel back out never hands a worn tool over as a new one.</summary>
    public static ushort PieceOf(CrucibleComponent contents, byte material)
    {
        var last = contents.PendingInputId;
        if (last != 0 && ContentRegistry.MeltRecipeForInput(last) is { Salvage: false } charged && charged.MaterialId == material)
            return last;
        return ContentRegistry.MeltRecipes
            .Where(melt => melt.MaterialId == material && !melt.Salvage)
            .OrderByDescending(melt => ContentRegistry.CrushRecipes.Exists(crush => crush.ResultId == melt.InputId))
            .ThenBy(melt => melt.AmountMl)
            .ThenBy(melt => melt.InputId)
            .FirstOrDefault()?.InputId ?? 0;
    }

    /// <summary>
    /// Takes the unmelted charge out of <paramref name="contents"/>: each metal's pending ml goes back into
    /// <paramref name="pieces"/> as whole pieces of <see cref="PieceOf"/> (then of the metal's plain input for what a
    /// partly melted cast leaves), and the vessel keeps only its molten metal. A sliver smaller than any piece of the
    /// metal is lost, so taking a vessel out never makes metal, unless <paramref name="keepSlivers"/> leaves it in to melt
    /// on (a charge taken out of a vessel that stays in the fire). Returns what the vessel holds now.
    /// </summary>
    public static CrucibleComponent TakeUnmelted(CrucibleComponent contents, List<ushort> pieces, bool keepSlivers = false)
    {
        if (contents.PendingMl == 0) return contents;
        var kept = new List<CrucibleMetal>();
        foreach (var metal in contents.Metals)
        {
            var left = metal.PendingMl;
            if (left <= 0)
            {
                kept.Add(metal);
                continue;
            }
            var piece = PieceOf(contents, metal.MaterialId);
            left = AddPieces(piece, left, pieces);
            var plain = PieceOf(default, metal.MaterialId);
            if (plain != piece) left = AddPieces(plain, left, pieces);
            kept.Add(metal with { PendingMl = keepSlivers ? left : 0 });
        }
        return new CrucibleComponent(kept, keepSlivers ? contents.PendingInputId : (ushort)0);
    }

    // Adds as many whole pieces of item as the ml pay for and returns what is left over
    private static int AddPieces(ushort item, int ml, List<ushort> pieces)
    {
        if (item == 0 || ContentRegistry.MeltRecipeForInput(item) is not { AmountMl: > 0 } melt) return ml;
        for (; ml >= melt.AmountMl; ml -= melt.AmountMl)
            pieces.Add(item);
        return ml;
    }
}
