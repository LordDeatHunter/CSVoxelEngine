using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Tip;

/// <summary>
/// The one answer to "where is this caster's staff tip in the world right now", a <see cref="World"/> component; main
/// thread only. The local player's is read off its drawn body and camera (first person and over the shoulder alike),
/// a remote player's off its interpolated body, and a caster this side draws no body for (a server's player) gets the
/// rest pose (<see cref="StaffTip.Rest"/>).
/// </summary>
internal sealed class StaffTips(World world)
{
    /// <summary>The tip of the staff in the local player's hand, exactly where it is drawn this frame; null without a
    /// staff in hand.</summary>
    public Vector3? Local()
    {
        var inventory = world.Inventory;
        if (inventory.HeldItem is not StaffItem staff) return null;
        var camera = world.Camera;
        var model = world.Player;
        return StaffTip.Drawn(model, staff, camera.Position, camera.PlayerYaw, camera.Pitch,
            model.FirstPersonBack * (1f - camera.ShoulderBlend), inventory.OffhandActive);
    }

    /// <summary>The tip of the staff <paramref name="remote"/> holds (the main hand's before the left one's), where
    /// its body is drawn; null when it holds none.</summary>
    public static Vector3? Of(RemotePlayer remote)
    {
        var offhand = ItemRegistry.TryGet(remote.HeldId) is not StaffItem;
        if (ItemRegistry.TryGet(offhand ? remote.OffhandId : remote.HeldId) is not StaffItem staff) return null;
        return StaffTip.Drawn(remote.Model, staff, remote.Eye, remote.Yaw, remote.Pitch, 0f, offhand);
    }

    /// <summary>The tip of <paramref name="staff"/> in <paramref name="caster"/>'s hand: the drawn one for the local
    /// player, the rest pose's for anyone else.</summary>
    public Vector3 Of(PlayerContext caster, StaffItem staff) =>
        caster.Camera != null && Local() is { } drawn
            ? drawn
            : StaffTip.Rest(staff, caster.Eye, caster.Forward, caster.Inventory.OffhandActive, caster.Channel.IsHeld);

    /// <summary>The drawn tip of the staff of the remote player <paramref name="playerId"/>; null when no such player
    /// is in view or it holds no staff.</summary>
    public Vector3? OfRemote(int playerId)
    {
        foreach (var remote in world.Others.Players)
            if (remote.Id == playerId)
                return Of(remote);
        return null;
    }
}
