using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Tip;

/// <summary>
/// The small glow at the tip of a staff with a spell ready, in that spell's color, a <see cref="World"/> component
/// built only where frames are drawn; cosmetic. It sits at <see cref="SpellConfig.TipReadyRadiusBlocks"/> while the
/// spell waits and swells to <see cref="SpellConfig.TipCastRadiusBlocks"/> through the cast gesture
/// (<see cref="CastMotion.Weight"/>). The local player's color is read off its own staff, a remote player's off the
/// <see cref="StaffLook"/> the server lists; a caster holding a channel shows the channel's flare instead
/// (<see cref="ChannelBeams.AppendFlares"/>).
/// </summary>
internal sealed class TipGlows(World world)
{
    private StaffComponent _component;
    private StaffCirclesComponent _circles;
    private int _instance = -1;
    private Vector3? _color;

    /// <summary>Adds this frame's tip glows, each at its staff's drawn tip.</summary>
    internal void AppendFlares(List<SpellFlare> flares)
    {
        var body = world.Player;
        if (!world.LocalPlayer.LocalContext().Channel.IsHeld && !body.Ledge.HidesHeld
            && LocalColor() is { } color && world.StaffTips.Local() is { } tip)
            flares.Add(Glow(tip, color, body));
        foreach (var remote in world.RemotePlayers)
            if (!remote.Staff.Channel.IsHeld && !remote.IsDead && remote.Staff.ReadyColorSrgb is { } remoteColor
                && StaffTips.Of(remote) is { } remoteTip)
                flares.Add(Glow(remoteTip, remoteColor, remote.Model));
    }

    private static SpellFlare Glow(Vector3 tip, Vector3 colorSrgb, PlayerModel model)
    {
        var cast = CastMotion.Weight(model.CastProgress);
        return new SpellFlare(tip, colorSrgb,
            MathUtils.Lerp(SpellConfig.TipReadyRadiusBlocks, SpellConfig.TipCastRadiusBlocks, cast),
            MathUtils.Lerp(SpellConfig.TipReadyAlpha, 1f, cast), 0.5f, SpellFlareKind.Tip);
    }

    // The ready color of the staff in the local hand, parsed again only when the staff or its bindings change
    private Vector3? LocalColor()
    {
        var inventory = world.Inventory;
        if (!HeldStaff.TryGet(inventory, out _, out var stack))
        {
            _instance = -1;
            return null;
        }
        var component = stack.Get<StaffComponent>();
        var circles = stack.Get<StaffCirclesComponent>();
        if (_instance == inventory.SelectedToolInstance && component.Equals(_component) && circles.Equals(_circles))
            return _color;
        _instance = inventory.SelectedToolInstance;
        _component = component;
        _circles = circles;
        return _color = StaffLook.ReadyColor(inventory);
    }
}
