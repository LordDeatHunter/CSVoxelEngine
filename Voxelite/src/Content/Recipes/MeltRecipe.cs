using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// One compiled melt recipe: what a crucible turns one unit of an input into. There is at most
/// one per input, so <see cref="ContentRegistry.MeltRecipeForInput"/> is both the lookup and the
/// "is this meltable" test.
/// </summary>
public sealed class MeltRecipe
{
    public MeltRecipe(string name, ushort inputId, byte materialId, int amountMl, bool salvage = false)
    {
        Name = name;
        InputId = inputId;
        MaterialId = materialId;
        AmountMl = amountMl;
        Salvage = salvage;
    }

    /// <summary>Recipe file name, or the item's own for a <see cref="Salvage"/>, for error messages.</summary>
    public string Name { get; }

    /// <summary>Block or item id that goes into the crucible, one unit at a time.</summary>
    public ushort InputId { get; }

    /// <summary>Molten material it melts into (<see cref="MoltenMaterial.Id"/>).</summary>
    public byte MaterialId { get; }

    /// <summary>Milliliters one unit yields.</summary>
    public int AmountMl { get; }

    /// <summary>Whether it recycles a finished item (<see cref="MeltSalvage"/>): charged in, the item is scrap, and never
    /// comes back out of the vessel as itself.</summary>
    public bool Salvage { get; }
}
