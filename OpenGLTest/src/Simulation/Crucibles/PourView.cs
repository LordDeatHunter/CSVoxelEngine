using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Crucibles;

/// <summary>
/// A crucible's pour into a mold as it is shown, GL-free: where its stream lands, and whether the local player's
/// held right-click is pouring right now. The pour itself is <see cref="CastingManager"/>'s; this only decides what the
/// body (<c>Player/Posing/PourPose</c>) and the stream drawn from the crucible's lip show of it, so singleplayer, a
/// client's prediction and the remote players all read it the same way.
/// </summary>
public static class PourView
{
    /// <summary>
    /// The point a pour into the mold at <paramref name="cell"/> runs onto: the middle of its pocket's molten surface,
    /// risen as far as <paramref name="state"/> has filled it (its floor while nothing was poured yet).
    /// </summary>
    public static Vector3 EndOf(Vector3 cell, CastingManager.CastState? state)
    {
        var pocket = CastingRenderer.PocketFor(state != null && !ItemRegistry.IsItem(state.Recipe.ResultId));
        return cell + new Vector3(0.5f, pocket.LiquidHeightAt(state?.Fill01 ?? 0f), 0.5f);
    }

    /// <summary>
    /// Whether the local player's pour shows, and where it runs to: its held right-click bound a pour into
    /// <paramref name="holdCell"/> (<c>RightClickAction.PourHoldCell</c>), the aim is still on that mold
    /// (<paramref name="aimedCell"/>, null aiming at nothing), the mold still takes metal (not cooling or set) and the
    /// crucible in hand still holds its metal. A client judges it from its own inventory and mirror, so the crucible comes
    /// down on the press rather than a round trip later, and stops with the pour the server stops.
    /// </summary>
    public static bool LocalPouring(Vector3? holdCell, Vector3? aimedCell, CastingManager casting, Inventory inventory,
        out Vector3 end)
    {
        end = default;
        if (holdCell is not { } cell || aimedCell != cell) return false;
        var state = casting.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z);
        if (state == null || state.Cooling || state.Done) return false;
        if (!CrucibleInventory.TryHeld(inventory, out var contents, out _)
            || contents.MoltenOf(state.Recipe.MaterialId) <= 0) return false;
        end = EndOf(cell, state);
        return true;
    }
}
