using System;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Barrels;

/// <summary>
/// What may go into a barrel and what happens to it there, GL-free. A barrel either keeps things dry
/// (<see cref="BarrelProfile.Stores"/>) or soaks one kind of input in its recipe's liquid
/// (<see cref="BarrelRecipe"/>): every unit in it soaks in one run, which starts by itself once there is liquid enough for
/// all of them and, once started, can neither lose that liquid nor give the units back. What a run makes stays in the barrel
/// until it is taken out. Every refusal is a line for the player.
/// </summary>
public static class BarrelRules
{
    /// <summary>The recipe of the input in it, or null when none is in it.</summary>
    public static BarrelRecipe? RecipeOf(in BarrelContents contents)
    {
        foreach (var stack in contents.Items)
            if (ContentRegistry.BarrelRecipeForInput(stack.Id) is { } recipe) return recipe;
        return null;
    }

    /// <summary>The recipe running in it: its input's, once there is liquid enough for every unit; else null.</summary>
    public static BarrelRecipe? Running(in BarrelContents contents) =>
        RecipeOf(contents) is { } recipe && contents.MlOf(recipe.Liquid) >= NeededMl(contents, recipe) ? recipe : null;

    /// <summary>Milliliters of the recipe's liquid every unit in the barrel uses up together.</summary>
    public static int NeededMl(in BarrelContents contents, BarrelRecipe recipe) => recipe.LiquidMl * contents.CountOf(recipe.InputId);

    /// <summary>How much more liquid fits.</summary>
    public static int RoomMl(in BarrelContents contents, BarrelProfile profile) => Math.Max(0, profile.CapacityMl - contents.LiquidMl);

    /// <summary>Why one more of <paramref name="id"/> does not go in, or null when it does.</summary>
    public static string? WhyNotInsert(in BarrelContents contents, BarrelProfile profile, ushort id)
    {
        var name = Inventory.DisplayName(id);
        var store = profile.StoreOf(id);
        foreach (var stack in contents.Items)
            if (stack.Id != id && (store == null || profile.StoreOf(stack.Id) == null))
                return $"Take the {Inventory.DisplayName(stack.Id)} out first";
        if (store != null)
        {
            if (contents.LiquidMl > 0) return $"{name} only keeps in a dry barrel";
            var fuse = store.FuseSeconds > 0f;
            if (fuse && profile.Powder is { } powder && contents.CountOf(powder.ItemId) == 0)
                return $"{name} makes a fuse: put {Inventory.DisplayName(powder.ItemId)} in first";
            return contents.CountOf(id) < store.Cap ? null : fuse ? "The fuse is as long as it gets" : "The barrel is full";
        }

        if (ContentRegistry.BarrelRecipeForInput(id) is not { } recipe) return $"A barrel does nothing with {name}";
        var need = recipe.LiquidMl * (contents.CountOf(id) + 1);
        // Into a dry barrel goes what a full one could soak; into liquid only what this one can
        if (contents.LiquidMl == 0) return need <= profile.CapacityMl ? null : "The barrel is full";
        var ml = contents.MlOf(recipe.Liquid);
        return need <= ml ? null : $"{contents.CountOf(id) + 1} {name} need {need} ml {recipe.Liquid.DisplayName}, there is {ml}";
    }

    /// <summary>What a barrel goes off as when it is lit: a full one's charge (<see cref="BarrelStore.Charge"/>) cut down to
    /// the powder there is, on the fuse that lies in it (0 seconds without one, so it goes off at once). Null when nothing in
    /// it explodes.</summary>
    public static ExplosiveProfile? ChargeOf(in BarrelContents contents, BarrelProfile profile)
    {
        if (profile.Powder is not { Charge: { } full } powder) return null;
        var count = Math.Min(contents.CountOf(powder.ItemId), powder.Cap);
        if (count == 0) return null;
        var share = count / (float)powder.Cap;
        return new ExplosiveProfile(full.Radius * MathF.Pow(share, BarrelConfig.BlastRadiusPower),
            (int)MathF.Round(full.Damage * MathF.Pow(share, BarrelConfig.BlastDamagePower)), FuseSeconds(contents, profile));
    }

    /// <summary>How long the fuse in it burns.</summary>
    public static float FuseSeconds(in BarrelContents contents, BarrelProfile profile) =>
        profile.Fuse is { } fuse ? contents.CountOf(fuse.ItemId) * fuse.FuseSeconds : 0f;

    /// <summary>How full of powder a barrel is whose blast reaches <paramref name="radius"/> blocks, 0..1: the other way round
    /// from <see cref="ChargeOf"/>, for the look of a lit one, which is known by its charge.</summary>
    public static float PowderShare(BarrelProfile profile, float radius) => profile.Powder?.Charge is { } full
        ? Math.Clamp(MathF.Pow(MathF.Max(0f, radius) / full.Radius, 1f / BarrelConfig.BlastRadiusPower), 0f, 1f)
        : 0f;

    /// <summary>One more of <paramref name="id"/>, which <see cref="WhyNotInsert"/> let in. A unit that joins a run has
    /// not soaked yet, so it sets the whole run back by its share.</summary>
    public static BarrelContents Insert(in BarrelContents contents, ushort id)
    {
        var before = contents.CountOf(id);
        return contents.WithItem(id, 1).WithProgress(contents.Progress * before / (before + 1));
    }

    /// <summary>Why <paramref name="ml"/> of a liquid does not go in, or null when it does.</summary>
    public static string? WhyNotPour(in BarrelContents contents, BarrelProfile profile, BarrelLiquid liquid, int ml)
    {
        if (!ContentRegistry.IsBarrelLiquid(liquid)) return $"A barrel does nothing with {liquid.DisplayName}";
        foreach (var stack in contents.Items)
        {
            if (profile.StoreOf(stack.Id) != null) return $"Take the {Inventory.DisplayName(stack.Id)} out first";
            if (ContentRegistry.BarrelRecipeForInput(stack.Id) is { } recipe && recipe.Liquid != liquid)
                return $"{Inventory.DisplayName(stack.Id)} soaks in {recipe.Liquid.DisplayName}";
        }
        if (contents.LiquidMl > 0 && contents.MlOf(liquid) == 0) return $"There is {contents.Liquids[0].Liquid.DisplayName} in the barrel";
        var room = RoomMl(contents, profile);
        return ml <= room ? null : room == 0 ? "The barrel is full" : $"There is only room for {room} ml";
    }

    /// <summary>How much of a liquid may leave: all of it but what the running recipe soaks in.</summary>
    public static int DrainableMl(in BarrelContents contents, BarrelLiquid liquid) =>
        contents.MlOf(liquid) - (Running(contents) is { } recipe && recipe.Liquid == liquid ? NeededMl(contents, recipe) : 0);

    /// <summary>What a finished run left for whoever empties the barrel (leather), default for nothing.</summary>
    public static BarrelStack Finished(in BarrelContents contents)
    {
        foreach (var stack in contents.Items)
            foreach (var recipe in ContentRegistry.BarrelRecipes)
                if (recipe.ResultId == stack.Id) return stack;
        return default;
    }

    /// <summary>The contents after <paramref name="deltaTime"/> seconds: the running recipe goes on, and at its end every
    /// unit and its share of the liquid become what the recipe makes. Without one nothing changes.</summary>
    public static BarrelContents Step(in BarrelContents contents, float deltaTime)
    {
        if (deltaTime <= 0f || Running(contents) is not { } recipe) return contents;
        var progress = contents.Progress + deltaTime / recipe.Seconds;
        if (progress < 1f) return contents.WithProgress(progress);

        var units = contents.CountOf(recipe.InputId);
        var done = contents.WithLiquid(recipe.Liquid, -units * recipe.LiquidMl).WithItem(recipe.InputId, -units).WithProgress(0f);
        return recipe.ResultId != 0
            ? done.WithItem(recipe.ResultId, units * recipe.ResultCount)
            : done.WithLiquid(recipe.ResultLiquid, units * recipe.ResultMl);
    }

    /// <summary>How much of the surface already looks like <paramref name="liquid"/>, 0..1: its share of what is in the
    /// barrel, with what the running recipe has turned into it so far.</summary>
    public static float Look01(in BarrelContents contents, BarrelLiquid liquid)
    {
        var total = contents.LiquidMl;
        if (total == 0) return 0f;
        var ml = (float)contents.MlOf(liquid);
        if (contents.Progress > 0f && Running(contents) is { ResultId: 0 } recipe)
        {
            var turned = contents.Progress * NeededMl(contents, recipe);
            if (recipe.ResultLiquid == liquid) ml += turned;
            else if (recipe.Liquid == liquid) ml -= turned;
        }
        return Math.Clamp(ml / total, 0f, 1f);
    }
}
