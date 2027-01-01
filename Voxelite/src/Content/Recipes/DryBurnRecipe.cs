namespace VoxelEngine.Content.Recipes;

/// <summary>
/// One dry-burn recipe of the coke oven (<c>recipes/dry_burn</c>): <paramref name="InputCount"/> units of an input, one
/// charge, char into a result and sweat out a liquid. A recipe over a tag stands once for every member.
/// </summary>
/// <param name="Name">Recipe file name, for error messages.</param>
/// <param name="InputId">Id of the input.</param>
/// <param name="InputCount">Units of the input in one charge.</param>
/// <param name="ResultId">Id a charge becomes.</param>
/// <param name="ResultCount">How many of the result a charge gives.</param>
/// <param name="Seconds">Seconds of fire a charge adds to its batch.</param>
/// <param name="LiquidMl">Milliliters of the oven's liquid a charge sweats out.</param>
public sealed record DryBurnRecipe(string Name, ushort InputId, int InputCount, ushort ResultId, int ResultCount,
    float Seconds, int LiquidMl)
{
    /// <summary>Most units one charge may take.</summary>
    public const int MaxInputCount = 64;
}
