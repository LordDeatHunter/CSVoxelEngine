using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Interaction.Planning;
using VoxelEngine.Networking;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Building;

/// <summary>
/// What players do with building sites: setting one down for free where the finished machine would stand
/// (<see cref="PlacementPlanner"/> judges it as the machine itself), and the right-click that brings parts to one
/// (<see cref="SiteFill"/>) and turns it into the machine with the last. The authoritative world does both; a client claims
/// the click, or sends where it wants the site, and waits for its server. Owned by <see cref="RightClickAction"/>; main
/// thread only.
/// </summary>
internal sealed class SiteInteraction(World world, bool clientMode)
{
    /// <summary>The site <paramref name="player"/> aims at within <paramref name="reach"/>, or false for anything else.</summary>
    internal bool TryTarget(PlayerContext player, float reach, out (int X, int Y, int Z) cell)
    {
        cell = default;
        var chunks = world.GetChunkManager();
        if (!player.Raycast(reach, chunks, out var hit, out _)) return false;
        cell = hit.BlockCell();
        return chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BuildingSiteManager.IsSite(id);
    }

    /// <summary>The right-click: puts in what <see cref="SiteFill.Plan"/> says, and finishes the machine with the last
    /// part. Claims every click on a site but a crouched one, which places against it as against any block.</summary>
    internal bool TryUse(PlayerContext player, float reach)
    {
        if (player.IsSneaking || !TryTarget(player, reach, out var cell)) return false;
        if (world.Stations.Sites.At(cell) is not { } site) return true;

        var moves = SiteFill.Plan(site, player.Inventory, player.IsCreative);
        var completes = SiteFill.Completes(site, moves);
        var at = new Vector3(cell.X, cell.Y, cell.Z);
        // The machine is solid and the site is not: whoever stands in it would be walled in
        if (completes && !world.Placer.Planner.IsClear(at, site.Recipe.ResultId))
        {
            Tell(player, "Something is in the way");
            return true;
        }
        if (moves.Count == 0 && !completes)
        {
            Tell(player, "You carry nothing it still needs");
            return true;
        }
        if (clientMode) return true;

        SiteFill.Apply(site, moves, player.Inventory, player.IsCreative,
            stack => world.DropSpawner.SpawnInstance(stack, at + new Vector3(0.5f)),
            (id, count) => world.DropSpawner.Spawn(id, at, count));
        if (completes) Finish(cell, site, player);
        else if (BlockType.PlaceSfxOf(site.Recipe.ResultId) is { } sfx) world.Sounds.PlayAt(sfx, at + new Vector3(0.5f));
        return true;
    }

    // The site's block becomes the machine, facing as the site was set down, through the hooks every edit runs
    private void Finish((int X, int Y, int Z) cell, BuildingSite site, PlayerContext player)
    {
        var at = new Vector3(cell.X, cell.Y, cell.Z);
        var recipe = site.Recipe;
        var state = world.GetChunkManager().GetStateGlobal(cell.X, cell.Y, cell.Z);
        if (!world.Interactions.ReplaceCell(at, recipe.ResultId, state)) return;

        world.Stations.Sites.Take(cell);
        // What a site saved under an older, dearer recipe holds too much of is not lost
        foreach (var part in recipe.Ingredients)
        {
            var left = part.Count;
            foreach (var id in part.AcceptedIds)
            {
                var spent = System.Math.Min(left, site.CountOf(id));
                site.Spend(id, spent);
                left -= spent;
            }
        }
        BuildingSiteManager.Spill(site, cell, world.DropSpawner);
        world.Placer.Settle(at, recipe.ResultId);
        world.Sounds.PlayAt(SfxLibrary.MultiblockFormGroup, at + new Vector3(0.5f));
        player.Inventory.MarkKnown(recipe.ResultId);
        player.Quests?.OnCrafted(recipe.ResultId, recipe.ResultCount);
        player.Quests?.OnPlaced(recipe.ResultId);
    }

    /// <summary>Where a site for <paramref name="recipe"/> would stand, set against the face of <paramref name="hit"/> with
    /// outward normal <paramref name="normal"/>: the plan of placing the finished machine there.</summary>
    internal PlacementPlan? Plan(PlayerContext player, Vector3 hit, Vector3 normal, CraftingRecipe recipe) =>
        world.Placer.Planner.Plan(hit, normal, recipe.ResultId, state: 0, player.ViewDirection);

    /// <summary><see cref="TryPlace(PlayerContext, Vector3, Vector3, CraftingRecipe)"/> where the local player's ghost
    /// stands; false while it stands nowhere.</summary>
    internal bool TryPlace(PlayerContext player, SiteGhost ghost, CraftingRecipe recipe) =>
        ghost.Plan != null && TryPlace(player, ghost.Against.Cell, ghost.Against.Normal, recipe);

    /// <summary>Sets a site down, as <see cref="Plan"/> says. False, with the local player told why, when it does not fit.</summary>
    internal bool TryPlace(PlayerContext player, Vector3 hit, Vector3 normal, CraftingRecipe recipe)
    {
        if (!recipe.BuiltAtSite || Plan(player, hit, normal, recipe) is not { } plan) return false;
        if (!plan.Fits || world.Stations.Sites.IsFull)
        {
            Tell(player, plan.Fits ? "There are too many building sites" : plan.Refusal ?? "It does not fit there");
            return false;
        }
        if (clientMode)
        {
            world.Intents.RaiseIntent(WorldIntent.PlaceSite(player.Eye, player.Forward, hit, normal, recipe.ResultId));
            return true;
        }
        if (!world.Placer.Write(plan.Main with { Id = BuildingSiteManager.BlockId })) return false;
        world.Stations.Sites.Begin(plan.Main.Cell.BlockCell(), recipe);
        if (BlockType.PlaceSfxOf(BuildingSiteManager.BlockId) is { } sfx)
            world.Sounds.PlayAt(sfx, plan.Main.Cell + new Vector3(0.5f), player.PlayerId);
        return true;
    }

    // Only the player's own screen hears of it: a server replaying the click has no one to tell
    private void Tell(PlayerContext player, string text)
    {
        if (player.Camera != null) world.Hud.Toast.Show(text);
    }
}
