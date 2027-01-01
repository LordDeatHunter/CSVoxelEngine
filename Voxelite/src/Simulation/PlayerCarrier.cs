using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Simulation;

/// <summary>
/// Moves a player somewhere else in one step because the game says so (a fight gathers those it takes in), on the
/// authoritative side: first out of the cart, off the mount, off the hook and the glider, and with no fall to pay for.
/// Main thread only.
/// </summary>
public sealed class PlayerCarrier(World world)
{
    /// <summary>Raised with a connected player who was carried: its client has to be told.</summary>
    internal event Action<ServerPlayer>? Carried;

    /// <summary>Puts the eye of <paramref name="target"/> at <paramref name="eye"/>, looking level toward
    /// <paramref name="lookAt"/>.</summary>
    public void Carry(IMobTarget target, Vector3 eye, Vector3 lookAt)
    {
        var yaw = (lookAt - eye).YawDegrees();
        switch (target)
        {
            case ServerPlayer player:
                world.Railway.Riding.Leave(player.Id);
                world.Rides.Dismount(player.Id);
                player.WaystoneTrip = null;
                player.Yaw = yaw;
                player.Pitch = 0f;
                player.Teleport(eye);
                Carried?.Invoke(player);
                break;
            case Camera camera:
                world.Railway.Riding.Leave(Cart.LocalRider);
                world.Rides.LeaveLocal();
                camera.TestTeleport(eye, yaw, 0f);
                world.LocalPlayer.ResetFall(eye.Y - Camera.EyeHeight);
                break;
        }
    }
}
