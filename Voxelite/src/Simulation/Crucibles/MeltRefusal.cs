using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;

namespace VoxelEngine.Simulation.Crucibles;

/// <summary>What the player is told when a kiln does not take something that melts.</summary>
public static class MeltRefusal
{
    /// <summary>Why <paramref name="kiln"/> refuses one unit of <paramref name="heldId"/>, which melts by
    /// <paramref name="recipe"/>: no crucible (cold metal would only heat, and the chamber has no room for it), another
    /// metal in it, or too little room.</summary>
    public static string Text(KilnManager.KilnState kiln, MeltRecipe recipe, ushort heldId)
    {
        if (!KilnManager.HoldsMetal(kiln))
            return HotMetals.CanHeat(heldId) ? "No room to heat more: collect with an empty hand" : "Set a crucible in the kiln first";
        var capacity = KilnManager.CrucibleCapacityOf(kiln);
        if (recipe.AmountMl > capacity) return $"Melts into {recipe.AmountMl} ml, more than the {capacity} ml that fit here";
        var room = capacity - kiln.Contents.TotalMl;
        if (!AlloyRules.CanMix(kiln.Contents, recipe.MaterialId, kiln.Profile.CanAlloy))
            return $"{ContentRegistry.MoltenMaterialById(recipe.MaterialId)?.MetalName} does not mix with what is in the crucible";
        return $"Melts into {recipe.AmountMl} ml, and there is room for {room} ml";
    }
}
