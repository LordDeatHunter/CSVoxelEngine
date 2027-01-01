using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;

namespace VoxelEngine.Simulation;

/// <summary>
/// A kiln's bake chamber (<c>recipes/bake</c>): beside the crucible a lit kiln bakes solid charges, raw fire bricks into
/// fire bricks. It holds up to the profile's <see cref="Content.Stations.KilnProfile.BakeCap"/>
/// units of one input, bakes them one at a time while the kiln burns (pausing, never losing progress, when it goes out)
/// and keeps what it baked until it is collected; a load whose result would mix with a different waiting result is
/// refused. A cold metal piece loaded here comes out as its hot form (<see cref="HotMetals.ReheatRecipeFor"/>); a smeltery
/// and a bloomery have a chamber for that alone. GL-free and registry-light: only <see cref="RecipeFor"/> looks anything up.
/// </summary>
public sealed class KilnBakeChamber
{
    /// <summary>Id of the input waiting to bake; 0 when none.</summary>
    public ushort InputId;

    /// <summary>Units of <see cref="InputId"/> still to bake.</summary>
    public int InputCount;

    /// <summary>Seconds of fire still owed on the unit baking now.</summary>
    public float BakeLeft;

    /// <summary>Id of the baked result waiting to be collected; 0 when none.</summary>
    public ushort ResultId;

    /// <summary>Units of <see cref="ResultId"/> waiting.</summary>
    public int ResultCount;

    /// <summary>Whether nothing is loaded or waiting.</summary>
    public bool IsEmpty => InputCount == 0 && ResultCount == 0;

    /// <summary>What a chamber does with <paramref name="inputId"/>: bakes it, or heats it when it is a cold metal piece;
    /// null when neither.</summary>
    public static CookRecipe? RecipeFor(ushort inputId) =>
        ContentRegistry.BakeRecipeForInput(inputId) ?? HotMetals.ReheatRecipeFor(inputId);

    /// <summary>The recipe of the input baking now, or null.</summary>
    public CookRecipe? Recipe => InputCount > 0 ? RecipeFor(InputId) : null;

    /// <summary>How far the unit baking now is, 0..1 (0 when nothing bakes).</summary>
    public float Progress01 => Recipe is { } recipe ? 1f - MathUtils.Clamp01(BakeLeft / recipe.CookSeconds) : 0f;

    /// <summary>Whether one unit of <paramref name="inputId"/> may go in under <paramref name="cap"/>: it has a bake
    /// recipe, matches the input already loaded, its result matches any result waiting, and there is room.</summary>
    public bool CanLoad(ushort inputId, int cap)
    {
        var recipe = RecipeFor(inputId);
        if (recipe == null || InputCount >= cap) return false;
        if (InputCount > 0 && InputId != inputId) return false;
        return ResultCount == 0 || ResultId == recipe.ResultId;
    }

    /// <summary>Loads one unit of <paramref name="inputId"/> when <see cref="CanLoad"/> allows it.</summary>
    public bool TryLoad(ushort inputId, int cap)
    {
        if (!CanLoad(inputId, cap)) return false;
        if (InputCount == 0)
            BakeLeft = RecipeFor(inputId)!.CookSeconds;
        InputId = inputId;
        InputCount++;
        return true;
    }

    /// <summary>Bakes for <paramref name="deltaTime"/> seconds of fire; the timer carries its overshoot, so one long
    /// step bakes several units.</summary>
    public void Tick(float deltaTime)
    {
        if (deltaTime <= 0f || Recipe is not { } recipe) return;
        BakeLeft -= deltaTime;
        while (BakeLeft <= 0f && InputCount > 0)
        {
            InputCount--;
            ResultId = recipe.ResultId;
            ResultCount += recipe.ResultCount;
            BakeLeft += recipe.CookSeconds;
        }
        if (InputCount == 0)
        {
            InputId = 0;
            BakeLeft = 0f;
        }
    }

    /// <summary>Hands every waiting result to <paramref name="output"/> (one id per unit) and empties it, and so an input
    /// nothing here bakes anymore (coal loaded before coke moved to the coke oven). False when nothing waits.</summary>
    public bool TryCollect(List<ushort> output)
    {
        var stranded = InputCount > 0 && Recipe == null;
        if (stranded) TakeInputs(output);
        if (ResultCount <= 0) return stranded;
        for (var i = 0; i < ResultCount; i++)
            output.Add(ResultId);
        ResultCount = 0;
        ResultId = 0;
        return true;
    }

    /// <summary>Takes the input still to bake back out into <paramref name="output"/>, one id per unit; the fire the unit
    /// baking now has had is lost.</summary>
    public void TakeInputs(List<ushort> output)
    {
        for (var i = 0; i < InputCount; i++)
            output.Add(InputId);
        (InputId, InputCount, BakeLeft) = (0, 0, 0f);
    }

    /// <summary>Everything the chamber holds, unbaked input and waiting result, one id per unit: what a broken kiln
    /// drops. Empties it.</summary>
    public void Spill(List<ushort> output)
    {
        TakeInputs(output);
        TryCollect(output);
    }

    /// <summary>Clamps restored or received numbers into range: counts to 0..<paramref name="cap"/> (the result to
    /// what a full chamber can make) and the timer to a finite non-negative value.</summary>
    public void Clamp(int cap)
    {
        InputCount = Math.Clamp(InputCount, 0, cap);
        ResultCount = Math.Clamp(ResultCount, 0, cap * 64);
        if (InputCount == 0) InputId = 0;
        if (ResultCount == 0) ResultId = 0;
        if (!float.IsFinite(BakeLeft) || BakeLeft < 0f) BakeLeft = 0f;
    }
}
