using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Electricity;

/// <summary>The look-at label of the wires: the one being hung, with its length and cost or the one reason it cannot be
/// (red, as an unmineable block reads), and the one a wirecutter would take down.</summary>
internal static class WireLook
{
    /// <summary>The label, or null when neither owns it now.</summary>
    public static LookLabelState? Of(World world, Item? held)
    {
        var clicks = world.Electricity.Clicks;
        if (clicks.Ghost is { } ghost)
            return new LookLabelState(ghost.Possible ? $"Wire: {ghost.Text}" : ghost.Text, Known: true, Mineable: ghost.Possible, ghost.Curve.To, 0, 0, default);
        if (held is not { CutsWire: true } || clicks.WireAt(world.LocalPlayer.LocalContext(), World.InteractionReach) is not { } span)
            return null;
        return new LookLabelState($"Take down: {span.Items} {ItemRegistry.TryGet(span.ItemId)?.Name}", Known: true, Mineable: true,
            span.Curve.PointAt(0.5f), 0, 0, default);
    }
}
