namespace VoxelEngine.UI.Forge;

/// <summary>What a <see cref="ForgeView"/> lists: a work station's recipes, or a smeltery's molten metals.</summary>
public enum ForgeListKind
{
    /// <summary>A work station's recipe list (the anvil, the leather table).</summary>
    Recipes,

    /// <summary>A smeltery's molten metals, one card each; a pick is the metal its faucets pour.</summary>
    Metals,
}
