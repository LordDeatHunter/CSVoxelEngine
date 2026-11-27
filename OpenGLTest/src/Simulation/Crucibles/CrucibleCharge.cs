using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Crucibles;

/// <summary>
/// The pieces a crucible's pending (charged, not yet melted) metal stands for: what the kiln draws over the rim, and
/// what comes back out when the vessel leaves the hearth. GL-free.
/// </summary>
public static class CrucibleCharge
{
    /// <summary>The item a waiting piece of <paramref name="material"/> stands for: the last thing charged in when it
    /// melts into that metal, else an input that does (a crushed ore first, the lowest id on a tie); 0 when none
    /// melts into it.</summary>
    public static ushort PieceOf(CrucibleComponent contents, byte material)
    {
        var last = contents.PendingInputId;
        if (last != 0 && ContentRegistry.MeltRecipeForInput(last)?.MaterialId == material) return last;
        ushort best = 0;
        var bestCrushed = false;
        foreach (var melt in ContentRegistry.MeltRecipes)
        {
            if (melt.MaterialId != material) continue;
            var crushed = ContentRegistry.CrushRecipes.Exists(c => c.ResultId == melt.InputId);
            if (best != 0 && (bestCrushed && !crushed || bestCrushed == crushed && melt.InputId > best)) continue;
            best = melt.InputId;
            bestCrushed = crushed;
        }
        return best;
    }

    /// <summary>
    /// Takes the unmelted charge out of <paramref name="contents"/>: each metal's pending ml goes back into
    /// <paramref name="pieces"/> as whole pieces of <see cref="PieceOf"/> (then of the metal's plain input for what a
    /// partly melted cast leaves), and the vessel keeps only its molten metal. A sliver smaller than any piece of the
    /// metal is lost, so taking a vessel out never makes metal. Returns the molten-only contents.
    /// </summary>
    public static CrucibleComponent TakeUnmelted(CrucibleComponent contents, List<ushort> pieces)
    {
        if (contents.PendingMl == 0) return contents;
        foreach (var metal in contents.Metals)
        {
            var left = metal.PendingMl;
            if (left <= 0) continue;
            var piece = PieceOf(contents, metal.MaterialId);
            left = AddPieces(piece, left, pieces);
            var plain = PieceOf(default, metal.MaterialId);
            if (plain != piece) AddPieces(plain, left, pieces);
        }
        return new CrucibleComponent(contents.Metals.Select(m => m with { PendingMl = 0 }));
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
