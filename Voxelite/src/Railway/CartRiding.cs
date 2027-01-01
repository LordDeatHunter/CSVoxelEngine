using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Riding;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway;

/// <summary>
/// Who sits in which cart. The authoritative side seats a rider (<see cref="Seat"/>) and lets it off
/// (<see cref="Leave"/>): the local player through its <see cref="CartSeat"/>, a server's player by holding its position
/// on the seat every frame (its client's reported moves are not judged while it rides). A client takes its own seat from
/// the server's snapshots (a cart whose rider is this client) and pins the other riders to their carts as it shows them,
/// so a watcher sees a rider move with its cart. A rider's keys reach its cart: directly on the authoritative side, as a
/// <see cref="NetIntentKind.RailSteer"/> intent from a client (which also predicts with them). Main thread only.
/// </summary>
internal sealed class CartRiding(RailwaySystem rail, World world, bool clientMode, bool serverMode)
{
    private const float TeleportBlocks = 4f;
    private static readonly Vector3 StandingHalf = new(PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight * 0.5f,
        PlayerPhysics.PlayerRadius);

    private byte _sentInput;
    private int _sentCart;

    private Camera Camera => world.Camera;

    /// <summary>Whether the local player sits in a cart.</summary>
    public bool LocalRiding => Camera.Seat != null;

    /// <summary>Seats <paramref name="riderId"/> (the local player's <see cref="Cart.LocalRider"/> or a server's player id) in
    /// <paramref name="cart"/>; false when that player cannot sit now (flying, dead, gone, on a mount).</summary>
    public bool Seat(Cart cart, int riderId)
    {
        if (riderId == Cart.LocalRider)
        {
            if (Camera.Seat != null || Camera.Ride != null || Camera.IsFlying || Camera.IsDead) return false;
            cart.Rider = riderId;
            Begin(cart);
            return true;
        }
        if (ServerPlayerOf(riderId) is not { IsDead: false, Riding: false } player) return false;
        cart.Rider = riderId;
        player.Riding = true;
        player.Position = RailwaySystem.SeatEye(cart, 1f);
        player.ResetFall();
        return true;
    }

    /// <summary>Lets <paramref name="riderId"/> out of its cart, stood beside it; false when it sits in none.</summary>
    public bool Leave(int riderId)
    {
        if (rail.Carts.RiddenBy(riderId) is not { } cart) return false;
        Release(cart, ahead: false);
        return true;
    }

    /// <summary>
    /// Lets a cart's rider out (the authoritative side): stood beside the cart, or a little ahead of it
    /// (<paramref name="ahead"/>: thrown off at the end of the track).
    /// </summary>
    public void Release(Cart cart, bool ahead)
    {
        var riderId = cart.Rider;
        cart.Rider = 0;
        cart.Input = default;
        if (riderId == 0) return;
        var spot = StandingEye(cart, ahead);
        if (riderId == Cart.LocalRider)
        {
            if (Camera.Seat is not { } seat || seat.Cart != cart) return;
            End(spot);
            return;
        }
        if (ServerPlayerOf(riderId) is not { } player) return;
        player.Riding = false;
        if (!player.IsDead) player.Position = spot;
        player.ResetFall();
    }

    /// <summary>
    /// The local rider's frame, before the camera's update: a client follows the server's seating; the seat ends when
    /// its cart is gone or no longer this player's, when the player died or was moved off the seat, and on a sneak (a
    /// client tells the server). The keys go to the cart (a client sends them when they change).
    /// </summary>
    public void UpdateLocal(bool playerDead)
    {
        if (clientMode) FollowServer();
        if (Camera.Seat is not { } seat) return;
        seat.Blend = rail.Carts.Blend;
        var cart = seat.Cart;
        var mine = clientMode ? cart.Rider == world.ClientMirror.SelfId : cart.Rider == Cart.LocalRider;
        if (playerDead || !mine || rail.Carts.Find(cart.Id) != cart
            || Vector3.Distance(Camera.Position, seat.LastEye) > TeleportBlocks)
        {
            if (!clientMode && cart.Rider == Cart.LocalRider) cart.Rider = 0;
            End(playerDead ? Camera.Position : StandingEye(cart, ahead: false));
            return;
        }
        cart.Input = seat.Input;
        cart.RiderLook = Camera.GetForwardVector().FlattenY().NormalizeSafeOr(cart.RiderLook);
        if (seat.WantsOff)
        {
            seat.WantsOff = false;
            if (clientMode)
            {
                world.Intents.RaiseIntent(WorldIntent.Dismount(Camera.Position, Camera.GetForwardVector()));
                cart.Rider = 0;
                End(StandingEye(cart, ahead: false));
            }
            else Release(cart, ahead: false);
            return;
        }
        if (!clientMode) return;
        var packed = seat.Input.Pack();
        if (packed == _sentInput && _sentCart == cart.Id) return;
        _sentInput = packed;
        _sentCart = cart.Id;
        world.Intents.RaiseIntent(WorldIntent.RailSteer(Camera.Position, Camera.GetForwardVector(), packed));
    }

    /// <summary>A server's frame: each rider is held on its seat; a rider who died or left lets its cart go.</summary>
    public void UpdateServer()
    {
        if (!serverMode) return;
        foreach (var cart in rail.Carts.Carts)
        {
            if (cart.Rider <= 0) continue;
            var player = ServerPlayerOf(cart.Rider);
            if (player == null || player.IsDead)
            {
                if (player != null) player.Riding = false;
                cart.Rider = 0;
                cart.Input = default;
                continue;
            }
            player.Position = RailwaySystem.SeatEye(cart, 1f);
        }
    }

    /// <summary>Whether connected player <paramref name="playerId"/> sits in a cart, and the eye the server holds it at
    /// (its client's reported move is ignored while it does).</summary>
    public bool HoldsRider(int playerId, out Vector3 eye)
    {
        eye = default;
        if (rail.Carts.RiddenBy(playerId) is not { } cart) return false;
        eye = RailwaySystem.SeatEye(cart, 1f);
        return true;
    }

    /// <summary>A client pins each other player sitting in a cart to its seat as this client shows the cart (after the
    /// mounts', which let go of a player riding none).</summary>
    public void PinRemoteRiders(IReadOnlyList<RemotePlayer> remotes)
    {
        foreach (var remote in remotes)
        {
            if (rail.Carts.RiddenBy(remote.Id) is not { } cart) continue;
            var pose = cart.PoseAt(rail.Carts.Blend);
            remote.Ride((pose.Position + new Vector3(0f, RailConfig.SeatEyeHeight, 0f), RiderPose.Astride,
                CartSeat.BodyYawOf(pose.Forward), Vector3.Zero, Quaternion.Identity));
        }
    }

    // A client takes its seat from the server: a cart whose rider is this client seats it
    private void FollowServer()
    {
        if (Camera.Seat != null) return;
        var self = world.ClientMirror.SelfId;
        if (self == 0 || rail.Carts.RiddenBy(self) is not { } cart) return;
        Begin(cart);
    }

    private void Begin(Cart cart)
    {
        Camera.ResetMotion();
        Camera.SetSneaking(false);
        Camera.Seat = new CartSeat(cart) { Blend = rail.Carts.Blend };
        Camera.Seat.Place(Camera);
        _sentInput = 0;
        _sentCart = 0;
        world.Hud.Toast.Show("W: push   S: brake   A/D: pick the way   Ctrl: get off");
    }

    private void End(Vector3 eye)
    {
        Camera.Seat = null;
        Camera.SetPosition(eye);
        Camera.ResetMotion();
    }

    // A free standing spot beside the cart (or ahead of it), as an eye; on the cart when none is free
    private Vector3 StandingEye(Cart cart, bool ahead)
    {
        var forward = cart.Forward.FlattenY().NormalizeSafeOr(Vector3.UnitX);
        var preferred = ahead ? forward * MathF.Sign(cart.Speed == 0f ? 1f : cart.Speed) : new Vector3(-forward.Z, 0f, forward.X);
        if (StandingSpot.TryFind(cart.Position, RailConfig.CartHalfWidth + PlayerPhysics.PlayerRadius + 0.3f, preferred,
                StandingHalf, world.GetChunkManager(), out var center))
            return center + new Vector3(0f, Camera.EyeHeight - StandingHalf.Y, 0f);
        return cart.Position + new Vector3(0f, RailConfig.CartHeight + Camera.EyeHeight, 0f);
    }

    private ServerPlayer? ServerPlayerOf(int id)
    {
        foreach (var player in world.ServerPlayers)
            if (player.Id == id)
                return player;
        return null;
    }
}
