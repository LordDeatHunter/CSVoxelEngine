using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// One liquid a barrel holds: a world fluid (water) or a cold molten material (tannin), never both. Saves and recipe files
/// name it by <see cref="Name"/>. Which liquids go into a barrel is what its recipes take and make
/// (<see cref="ContentRegistry.IsBarrelLiquid"/>).
/// </summary>
/// <param name="FluidId">The world fluid's block id, 0 for a molten material.</param>
/// <param name="MaterialId">The molten material's id, 0 for a world fluid.</param>
public readonly record struct BarrelLiquid(ushort FluidId, byte MaterialId)
{
    /// <summary>The world fluid <paramref name="id"/>.</summary>
    public static BarrelLiquid Fluid(ushort id) => new(id, 0);

    /// <summary>The molten material <paramref name="id"/>.</summary>
    public static BarrelLiquid Material(byte id) => new(0, id);

    /// <summary>Its content name (<c>water</c>, <c>tannin</c>).</summary>
    public string Name => FluidId != 0 ? BlockType.ById[FluidId]!.Name : Molten!.Name;

    /// <summary>Its name as a player reads it.</summary>
    public string DisplayName => FluidId != 0 ? BlockType.ById[FluidId]!.DisplayName : Molten!.DisplayName;

    /// <summary>The molten material it is, or null for a world fluid.</summary>
    public MoltenMaterial? Molten => ContentRegistry.MoltenMaterialById(MaterialId);

    /// <summary>The liquid of that content name; false for a name that is neither a fluid nor a cold material.</summary>
    public static bool TryResolve(string? name, out BarrelLiquid liquid)
    {
        liquid = default;
        if (string.IsNullOrEmpty(name)) return false;
        if (ContentRegistry.TryResolveBlock(name, out var block) && BlockType.IsFluid(block)) liquid = Fluid(block);
        else if (ContentRegistry.MoltenMaterialByName(name) is { Hot: false } material) liquid = Material(material.Id);
        return liquid != default;
    }
}
