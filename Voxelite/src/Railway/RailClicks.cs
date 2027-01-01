using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway;

/// <summary>
/// What a player's clicks do to the railway. Singleplayer, a client's prediction and a server's replay of the client's
/// intent all run the same rules on the same aim, so they agree: the right-click (<see cref="TryUse"/>) lays track span by
/// span with the track item (the first click sets a start, the second the end; a sneak clears the start), sets a cart
/// down with a cart item, gets into a cart and turns a switch; the wheel turns the end being placed
/// (<see cref="Turn"/>); the left-click hits a cart (<see cref="TryStrike"/>) or mines the track
/// (<see cref="Interaction.RailMining"/>) that is nearer than the block aimed at. Only the authoritative side changes the
/// track; a client only keeps its own start (for the ghost) and shows the verdict. Each player has its own start.
/// </summary>
internal sealed class RailClicks(RailwaySystem rail, World world, bool clientMode)
{
    /// <summary>How close the aim passes to a span or a node for a click to take it, in blocks.</summary>
    public const float PickRadius = 0.55f;

    /// <summary>How close the aim passes to a cart's middle for a click to take it, in blocks.</summary>
    public const float CartPickRadius = 0.75f;

    private readonly Dictionary<int, TrackEnd> _starts = [];

    // The steps each player turned the end it places next by; an entry stands from the first turn, even back at 0
    private readonly Dictionary<int, int> _turns = [];

    /// <summary>The start a player's next track click lays from, if it set one.</summary>
    public TrackEnd? StartOf(PlayerContext player) => _starts.TryGetValue(KeyOf(player), out var start) ? start : null;

    /// <summary>Forgets a player's start and turn (it left).</summary>
    public void Forget(int playerId)
    {
        _starts.Remove(playerId);
        _turns.Remove(playerId);
    }

    /// <summary>
    /// Turns the end of track a player places next, the start before it is set and the span's end after, to
    /// <paramref name="turn"/> steps of the sixteen headings past the one its aim gives. Placing that end forgets it.
    /// </summary>
    public void Turn(PlayerContext player, int turn) =>
        _turns[KeyOf(player)] = ((turn % TrackHeading.Count) + TrackHeading.Count) % TrackHeading.Count;

    /// <summary>The steps a player turned the end it places next by (0 until it does).</summary>
    public int TurnOf(PlayerContext player) => _turns.GetValueOrDefault(KeyOf(player));

    /// <summary>
    /// The right-click on the railway, before the block interactions: true when the railway claimed it. The held track
    /// item lays (it claims every click on the ground); a cart item sets a cart on the span aimed at; otherwise a cart
    /// nearer than the block aimed at is got into (a plain cart) and a switch aimed at is turned.
    /// </summary>
    public bool TryUse(PlayerContext player, float reach)
    {
        ChestCartClicked = null;
        var held = player.Inventory.HeldItem;
        var blockDistance = BlockDistance(player, reach, out var ground);
        switch (held?.Rail)
        {
            case RailRole.Track:
                return UseTrack(player, reach, blockDistance, ground);
            case RailRole.Cart:
            case RailRole.ChestCart:
                return PlaceCart(player, reach, blockDistance, held.Rail == RailRole.ChestCart ? CartKind.Chest : CartKind.Plain);
        }
        if (player.IsSneaking) return false;
        if (CartAt(player, MathF.Min(reach, blockDistance)) is { } cart)
        {
            // A chest cart opens like a chest block: the local player's screen asks for it (a server's replay claims
            // the click and does nothing); a sneaking click was passed on above, as at a chest
            if (cart.Kind == CartKind.Chest)
            {
                ChestCartClicked = cart.Id;
                return true;
            }
            if (clientMode) return true;
            return rail.Ride(player, RiderIdOf(player), cart.Id);
        }
        if (SwitchAt(player, MathF.Min(reach, blockDistance + 0.5f)) is not { } node) return false;
        if (!clientMode) rail.Switch(player, node.Id);
        return true;
    }

    /// <summary>The chest cart the newest <see cref="TryUse"/> claimed to open, or null.</summary>
    public int? ChestCartClicked { get; private set; }

    /// <summary>
    /// The left-click on a cart nearer than the track and the block aimed at: it is hit (and breaks after a few). A client
    /// only names it (<paramref name="cartId"/>) for its intent. False when no cart was aimed at.
    /// </summary>
    public bool TryStrike(PlayerContext player, float reach, out int cartId)
    {
        cartId = 0;
        var blockDistance = BlockDistance(player, reach, out _);
        if (CartAt(player, MathF.Min(reach, blockDistance), out var cartDistance) is not { } cart) return false;
        if (PickTrack(player, reach, blockDistance, out _, out var spanRay, out _) && spanRay < cartDistance) return false;
        cartId = cart.Id;
        if (!clientMode) rail.Hit(player, cart.Id, player.Forward);
        return true;
    }

    /// <summary>The laid track a player aims at, nearer than the block behind it: its span and how far along it.</summary>
    public (TrackSpan Span, float Along)? TrackAt(PlayerContext player, float reach) =>
        PickTrack(player, reach, BlockDistance(player, reach, out _), out var span, out _, out var along) ? (span, along) : null;

    /// <summary>The plan the local player's next track click would lay (the ghost), or null without a start or a
    /// ground cell aimed at.</summary>
    public TrackPlan? GhostOf(PlayerContext player, float reach)
    {
        if (player.Inventory.HeldItem?.Rail != RailRole.Track || StartOf(player) is not { } start) return null;
        BlockDistance(player, reach, out var ground);
        if (ground is not { } point) return null;
        return PlanFor(player, start, point);
    }

    /// <summary>The start the local player's next track click would set (its preview), or null with one set already, no
    /// track item in hand or nothing to set it on.</summary>
    public TrackEnd? NextStartOf(PlayerContext player, float reach)
    {
        if (player.Inventory.HeldItem?.Rail != RailRole.Track || StartOf(player) != null) return null;
        var blockDistance = BlockDistance(player, reach, out var ground);
        return StartFor(player, reach, blockDistance, ground);
    }

    // --- Track ---

    private bool UseTrack(PlayerContext player, float reach, float blockDistance, Vector3? ground)
    {
        var key = KeyOf(player);
        if (!_starts.TryGetValue(key, out var start))
        {
            if (StartFor(player, reach, blockDistance, ground) is not { } set) return false;
            _starts[key] = set;
            _turns.Remove(key);
            Toast(player, "Track start set: click its end   Crouch + wheel: turn   Crouch-click: cancel");
            return true;
        }
        // The crouch that turned the end is still held as it is laid: then only a click back at the start cancels
        if (player.IsSneaking && (!_turns.ContainsKey(key) || ground is not { } at
                || Vector3.Distance(at, start.Position) < TrackLimits.Current.MinSpanBlocks))
        {
            _starts.Remove(key);
            _turns.Remove(key);
            Toast(player, "Track canceled");
            return true;
        }
        if (ground is not { } point) return false;
        var plan = PlanFor(player, start, point);
        if (!plan.Ok)
        {
            Toast(player, plan.Reason);
            return true;
        }
        // A client's span is the server's to lay; it clears its start as the server will
        var verdict = clientMode ? TrackVerdict.Ok : rail.Lay(player, start, point, TurnOf(player));
        if (verdict != TrackVerdict.Ok)
        {
            Toast(player, plan.With(verdict).Reason);
            return true;
        }
        _starts.Remove(key);
        _turns.Remove(key);
        return true;
    }

    // Where a click sets the start: the end of track by the rails aimed at, else the ground clicked (or an end by it)
    private TrackEnd? StartFor(PlayerContext player, float reach, float blockDistance, Vector3? ground)
    {
        var yaw = TrackHeading.YawOf(player.Forward.FlattenY().NormalizeSafeOr(Vector3.UnitX));
        if (PickTrack(player, reach, blockDistance, out var span, out _, out var along)
            && rail.Graph.NodeNear(span.Curve.PointAt(along), TrackPlanner.NodeSnapBlocks) is { } node)
            return TrackPlanner.StartAt(rail.Graph, node.Position, yaw, TurnOf(player));
        return ground is { } point ? TrackPlanner.StartAt(rail.Graph, point, yaw, TurnOf(player)) : null;
    }

    // The plan from a start to a ground point, with the rails the player holds judged too
    private TrackPlan PlanFor(PlayerContext player, TrackEnd start, Vector3 point)
    {
        if (start.NodeId != 0 && rail.Graph.Node(start.NodeId) == null) start = start with { NodeId = 0 };
        var plan = TrackPlanner.Plan(rail.Graph, start, point, TrackTerrain.Of(world.GetChunkManager()), TrackLimits.Current,
            TurnOf(player));
        if (plan.Ok && rail.RefusalOf(plan) is { } refusal) return plan.With(refusal);
        if (!plan.Ok || player.IsCreative) return plan;
        var railId = RailItems.Of(RailRole.Track);
        return railId != 0 && player.Inventory.CountFor(railId) >= plan.Rails ? plan : plan.With(TrackVerdict.NoRails);
    }

    // --- Carts ---

    private bool PlaceCart(PlayerContext player, float reach, float blockDistance, CartKind kind)
    {
        if (!rail.Graph.Pick(player.Eye, player.Forward, MathF.Min(reach, blockDistance + 0.5f), PickRadius,
                out var span, out _, out var along))
        {
            Toast(player, "Set it on track");
            return true;
        }
        if (!clientMode && rail.PlaceCart(player, kind, span.Id, along) == null) Toast(player, "No room for a cart");
        return true;
    }

    private Cart? CartAt(PlayerContext player, float reach) => CartAt(player, reach, out _);

    // The nearest cart whose middle the aim passes close to, within reach
    private Cart? CartAt(PlayerContext player, float reach, out float distance)
    {
        Cart? best = null;
        distance = reach;
        foreach (var cart in rail.Carts.Carts)
        {
            var middle = cart.Position + new Vector3(0f, RailConfig.CartHeight * 0.5f, 0f);
            var along = Vector3.Dot(middle - player.Eye, player.Forward);
            if (along < 0f || along > distance) continue;
            if (Vector3.Distance(player.Eye + player.Forward * along, middle) > CartPickRadius) continue;
            best = cart;
            distance = along;
        }
        return best;
    }

    // The switch node the aim passes close to, within reach
    private TrackNode? SwitchAt(PlayerContext player, float reach)
    {
        TrackNode? best = null;
        var bestAlong = reach;
        foreach (var node in rail.Graph.Nodes.Values)
        {
            if (!node.IsSwitch) continue;
            var along = Vector3.Dot(node.Position - player.Eye, player.Forward);
            if (along < 0f || along > bestAlong) continue;
            if (Vector3.Distance(player.Eye + player.Forward * along, node.Position) > PickRadius * 2f) continue;
            best = node;
            bestAlong = along;
        }
        return best;
    }

    // --- Aim ---

    // The span the aim passes over before the block it hits (the ground right under the rails counts as behind them)
    private bool PickTrack(PlayerContext player, float reach, float blockDistance, out TrackSpan span, out float ray,
        out float along) =>
        rail.Graph.Pick(player.Eye, player.Forward, MathF.Min(reach, blockDistance + 0.3f), PickRadius, out span, out ray,
            out along);

    // How far along the aim the first block is (reach when none), and the ground point a click there names: the bottom
    // middle of the open cell in front of the face hit, where a span's bed lies
    private float BlockDistance(PlayerContext player, float reach, out Vector3? ground)
    {
        ground = null;
        if (!player.Raycast(reach, world.GetChunkManager(), out var hit, out var normal)) return reach;
        var open = hit + normal;
        ground = new Vector3(MathF.Floor(open.X) + 0.5f, MathF.Floor(open.Y), MathF.Floor(open.Z) + 0.5f);
        // Where the aim meets the plane of the face it entered the cell through
        var (toFace, pace) = normal.X != 0f ? (hit.X + MathF.Max(0f, normal.X) - player.Eye.X, player.Forward.X)
            : normal.Y != 0f ? (hit.Y + MathF.Max(0f, normal.Y) - player.Eye.Y, player.Forward.Y)
            : (hit.Z + MathF.Max(0f, normal.Z) - player.Eye.Z, player.Forward.Z);
        return MathF.Abs(pace) < 1e-4f ? 0f : Math.Clamp(toFace / pace, 0f, reach);
    }

    // The local player (whose context has a camera) is 0; a server's players are their ids
    private static int KeyOf(PlayerContext player) => player.Camera != null ? 0 : player.PlayerId;

    // Who rides: the local player in singleplayer, a server's player by its id
    private static int RiderIdOf(PlayerContext player) => player.Camera != null ? Cart.LocalRider : player.PlayerId;

    // A verdict is shown to the player who clicked: the local one (a client's prediction included); a server's replay
    // stays quiet, since its client shows the same verdict from its own copy
    private void Toast(PlayerContext player, string text)
    {
        if (player.Camera != null) world.Hud.Toast.Show(text);
    }
}
