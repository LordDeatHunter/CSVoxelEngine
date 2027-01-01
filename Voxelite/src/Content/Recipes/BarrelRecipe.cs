using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// One recipe of the barrel (<c>recipes/barrel</c>): a unit of the input soaks in a liquid, uses that much of it up and makes
/// another liquid (bark turns water into tannin) or a thing (a salted hide in tannin turns into leather). Every unit in the
/// barrel soaks in one run.
/// </summary>
/// <param name="Name">Recipe file name, for error messages.</param>
/// <param name="Liquid">The liquid it soaks in.</param>
/// <param name="LiquidMl">Milliliters of it one unit uses up.</param>
/// <param name="InputId">Id of the input.</param>
/// <param name="ResultLiquid">The liquid it makes; default for a recipe that makes a thing.</param>
/// <param name="ResultMl">Milliliters of <paramref name="ResultLiquid"/> one unit makes.</param>
/// <param name="ResultId">Id a unit becomes, 0 for a recipe that makes a liquid.</param>
/// <param name="ResultCount">How many of it one unit gives.</param>
/// <param name="Seconds">Seconds a run takes.</param>
/// <param name="Working">What the barrel is doing meanwhile ("Tanning").</param>
/// <param name="Verb">What a player is told to do ("Tan").</param>
public sealed record BarrelRecipe(string Name, BarrelLiquid Liquid, int LiquidMl, ushort InputId, BarrelLiquid ResultLiquid,
    int ResultMl, ushort ResultId, int ResultCount, float Seconds, string Working, string Verb);
