using System;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Smithing;

/// <summary>
/// Live state of one coke oven and the rules of its batch, GL-free. The chamber holds whole charges of one recipe
/// (<see cref="DryBurnRecipe"/>) that char together: the oven owes <see cref="CokeOvenProfile.KindleSeconds"/> and then the
/// recipe's seconds for each charge. The fire pauses the batch when it goes out and never loses progress. Units short of
/// a charge stay in the chamber.
/// </summary>
public sealed class CokeOvenState
{
    /// <summary>Block id of the anchor it was registered with, so a sweep can revert it after the anchor cell is gone.</summary>
    public ushort AnchorId;

    /// <summary>How it behaves, derived from <see cref="AnchorId"/>; never saved or sent.</summary>
    public CokeOvenProfile Profile = CokeOvenProfile.Default;

    /// <summary>Which way the firebox opens (engine face index 0..3).</summary>
    public int Facing;

    /// <summary>What the chamber holds, 0 when empty.</summary>
    public ushort InputId;

    /// <summary>Units of <see cref="InputId"/> in the chamber.</summary>
    public int Load;

    /// <summary>Unburnt fuel units in the firebox.</summary>
    public int Fuel;

    /// <summary>Item id of the stored (or last burnt) fuel.</summary>
    public ushort FuelItemId;

    /// <summary>Seconds one stored unit burns.</summary>
    public float FuelSeconds;

    /// <summary>Whether the fire burns.</summary>
    public bool Lit;

    /// <summary>Seconds left on the unit burning now.</summary>
    public float BurnLeft;

    /// <summary>Seconds of fire the batch has had.</summary>
    public float Progress;

    /// <summary>What a finished batch left, 0 when nothing waits.</summary>
    public ushort ResultId;

    /// <summary>Units of <see cref="ResultId"/> waiting.</summary>
    public int ResultCount;

    /// <summary>Milliliters of liquid in the trough.</summary>
    public int LiquidMl;

    /// <summary>The recipe of the load, or null.</summary>
    public DryBurnRecipe? Recipe => Load > 0 ? ContentRegistry.DryBurnRecipeForInput(InputId) : null;

    /// <summary>Whole charges in the chamber: what a fire would char.</summary>
    public int Charges => Recipe is { } recipe ? Load / recipe.InputCount : 0;

    /// <summary>Seconds of fire the batch takes in all.</summary>
    public float BatchSeconds => Recipe is { } recipe ? Profile.KindleSeconds + recipe.Seconds * Charges : 0f;

    /// <summary>How far the batch is, 0..1.</summary>
    public float Progress01 => BatchSeconds > 0f ? MathUtils.Clamp01(Progress / BatchSeconds) : 0f;

    /// <summary>Loads up to <paramref name="count"/> units of <paramref name="id"/> and returns how many went in: none
    /// without a recipe, beside another input, past the cap or while a finished batch still waits.</summary>
    public int AddLoad(ushort id, int count)
    {
        if (ContentRegistry.DryBurnRecipeForInput(id) is not { } recipe || ResultCount > 0) return 0;
        if (Load > 0 && InputId != id) return 0;
        var taken = Math.Clamp(count, 0, Math.Max(0, recipe.InputCount * Profile.LoadCap - Load));
        if (taken == 0) return 0;
        InputId = id;
        Load += taken;
        return taken;
    }

    /// <summary>Burns for <paramref name="dt"/> seconds. Returns whether the fire went out.</summary>
    internal bool Tick(float dt)
    {
        while (Lit && dt > 0f)
        {
            var step = Math.Min(dt, BurnLeft);
            dt -= step;
            BurnLeft -= step;
            if (Charges > 0)
            {
                Progress += step;
                if (Progress >= BatchSeconds) Finish();
            }
            if (BurnLeft > 0f) continue;
            // An empty chamber takes no more fuel: the fire dies with the unit it is on
            if (Charges > 0 && Fuel > 0)
            {
                Fuel--;
                BurnLeft = FuelSeconds;
                continue;
            }
            Lit = false;
            BurnLeft = 0f;
            return true;
        }
        return false;
    }

    // What the trough has no room for burns off, so a full one never holds the batch back
    private void Finish()
    {
        var recipe = Recipe!;
        var charges = Charges;
        ResultId = recipe.ResultId;
        ResultCount += charges * recipe.ResultCount;
        LiquidMl = Math.Min(Profile.TankMl, LiquidMl + charges * recipe.LiquidMl);
        Load -= charges * recipe.InputCount;
        if (Load == 0) InputId = 0;
        Progress = 0f;
    }

    /// <summary>Pulls restored or received numbers into the profile's range. The load itself is kept whatever the recipes
    /// say today, so a changed recipe never eats it.</summary>
    internal void Clamp()
    {
        Load = Math.Clamp(Load, 0, CokeOvenProfile.MaxCap * DryBurnRecipe.MaxInputCount);
        if (Load == 0) InputId = 0;
        Fuel = Math.Clamp(Fuel, 0, Profile.FuelCap);
        ResultCount = Math.Clamp(ResultCount, 0, ushort.MaxValue);
        if (ResultCount == 0) ResultId = 0;
        LiquidMl = Math.Clamp(LiquidMl, 0, Profile.TankMl);
        FuelSeconds = Positive(FuelSeconds);
        BurnLeft = Positive(BurnLeft);
        Progress = Positive(Progress);

        static float Positive(float value) => float.IsFinite(value) ? Math.Max(0f, value) : 0f;
    }
}
