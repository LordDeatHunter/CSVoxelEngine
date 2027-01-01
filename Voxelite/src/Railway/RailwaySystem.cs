using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Railway.Carts;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Railway;

/// <summary>
/// One world's railway: its track graph, its carts and the rules a player acts on them by. The authoritative side
/// (singleplayer, the server) owns both: a player's lay, break, switch, cart placement, hit, ride and leave are decided
/// here (<see cref="Lay"/> ... <see cref="Ride"/>) for that player's <see cref="PlayerContext"/>, the same whether the
/// local player clicked or a server replays a client's <c>RailIntent</c>; the track breaks where it loses its ground
/// (<see cref="TrackWatch"/>), and carts move, bump, hit bodies and derail. A client holds the server's copy: the graph
/// it is sent and carts that move by the same steps between the server's snapshots. Built and updated by
/// <see cref="World"/>; main thread only.
/// </summary>
internal sealed class RailwaySystem
{
    private const string LaySfx = "land_metal";
    private const string BreakSfx = "break_metal";
    private const string HitSfx = "hit_metal";
    private const string SwitchSfx = "insert_wood";
    private const string RideSfx = "swoosh";

    private readonly World _world;
    private readonly bool _clientMode;
    private readonly bool _serverMode;
    private readonly RailWorld _rail;
    private readonly TrackWatch? _watch;
    private readonly CartBodies? _bodies;
    private readonly System.Collections.Generic.List<CartSnapshot> _snapshot = [];
    private readonly System.Collections.Generic.Dictionary<int, TrackMining> _mining = [];
    // Seconds this railway has run: the clock the blows on track are paced by
    private double _seconds;

    internal RailwaySystem(World world, ChunkManager chunks, PowerManager power, bool clientMode, bool serverMode)
    {
        _world = world;
        _clientMode = clientMode;
        _serverMode = serverMode;
        Chunks = chunks;
        _rail = new RailWorld(chunks, power);
        Carts = new CartManager(mirror: clientMode);
        Graph.Journaling = serverMode;
        if (!clientMode)
        {
            _watch = new TrackWatch(Graph, chunks);
            chunks.CellWrites.Track = _watch.OnCellWritten;
            _bodies = new CartBodies(world, serverMode);
        }
        Generated = new TrackGeneration(Graph, Carts);
        Clicks = new RailClicks(this, world, clientMode);
        Riding = new CartRiding(this, world, clientMode, serverMode);
    }

    /// <summary>What a player's clicks do to the track and the carts.</summary>
    public RailClicks Clicks { get; }

    /// <summary>Who sits in which cart.</summary>
    public CartRiding Riding { get; }

    /// <summary>The track.</summary>
    public TrackGraph Graph { get; } = new();

    /// <summary>The carts.</summary>
    public CartManager Carts { get; }

    /// <summary>The columns worldgen laid its track into (<see cref="TrackGenerator"/>), so a broken old span stays gone.</summary>
    public TrackGeneration Generated { get; }

    /// <summary>The span the local player would lay with its next click (the ghost), or null; set each frame.</summary>
    public TrackPlan? Ghost { get; private set; }

    /// <summary>Where the local player's next click would start a track, before it set one, or null; set each frame.</summary>
    public TrackEnd? NextStart { get; private set; }

    /// <summary>What the carts ask of the world (drives, buffers, loaded chunks).</summary>
    public ICartWorld CartWorld => _rail;

    private ChunkManager Chunks { get; }

    /// <summary>
    /// One frame: the spans that lost their ground break, worldgen's track goes into the columns that came in, every
    /// cart steps and (authoritative side) bumps the bodies in its way. A client's carts only step.
    /// </summary>
    public void Update(float deltaTime)
    {
        _seconds += Math.Max(0f, deltaTime);
        if (!_clientMode)
        {
            foreach (var (id, section) in _watch!.TakeBroken()) BreakSection(id, section, giveTo: null);
            Generated.Update(Chunks, _world.Searches, deltaTime);
        }
        Carts.Update(deltaTime, Graph, _rail, _clientMode ? null : Derail, _clientMode ? null : Tip);
        var local = _serverMode || _world.Camera.Seat != null ? null : _world.LocalPlayer.LocalContext();
        Ghost = local == null ? null : Clicks.GhostOf(local, World.InteractionReach);
        NextStart = local == null ? null : Clicks.NextStartOf(local, World.InteractionReach);
        _bodies?.Update(deltaTime, Carts.Carts);
        Riding.UpdateServer();
    }

    /// <summary>Whether a solid block may not go into a cell: track runs through it, or through the cell under it
    /// (where a cart's rider sits).</summary>
    public bool KeepsFree(int x, int y, int z) => Graph.SpansIn(x, y, z).Count > 0 || Graph.SpansIn(x, y - 1, z).Count > 0;

    /// <summary>Why a plan's track may not be laid when it would run through a cell where nothing may be built (a Lost Garden's rooms,
    /// <see cref="GardenManager.RefusesPlacing"/>, or the space over a museum pedestal). A client asks it for its ghost, the authoritative side as it lays.</summary>
    internal TrackVerdict? RefusalOf(TrackPlan plan)
    {
        const float step = 0.5f;
        for (var along = 0f; along < plan.Curve.Length + step; along += step)
        {
            var (x, y, z) = (plan.Curve.PointAt(MathF.Min(along, plan.Curve.Length)) + new Vector3(0f, 0.1f, 0f)).BlockCell();
            if (_world.Landmarks.Gardens.RefusesPlacing(x, y, z, BlockType.Air)) return TrackVerdict.Refused;
            if (BlockType.ById[Chunks.GetBlockGlobal(x, y, z)]?.PlacementRefusal != null) return TrackVerdict.Blocked;
        }
        return null;
    }

    // --- A player's actions (authoritative side) ---

    /// <summary>
    /// Lays the span <paramref name="player"/> planned from <paramref name="start"/> to a click at
    /// <paramref name="end"/>, its end turned on by <paramref name="turn"/> steps, paying its rails (a creative player pays
    /// nothing). The verdict says why not.
    /// </summary>
    public TrackVerdict Lay(PlayerContext player, TrackEnd start, Vector3 end, int turn = 0)
    {
        if (!InReach(player, end) || !float.IsFinite(start.Position.X) || !float.IsFinite(start.Yaw))
            return TrackVerdict.OutOfReach;
        if (start.NodeId != 0 && Graph.Node(start.NodeId) == null)
            return TrackVerdict.Blocked;
        if (start.NodeId == 0) start = start with { Yaw = TrackHeading.Snap(start.Yaw), Grade = 0f, Sign = 1 };
        else start = start with { Position = Graph.Node(start.NodeId)!.Position };
        var plan = TrackPlanner.Plan(Graph, start, end, TrackTerrain.Of(Chunks), TrackLimits.Current, turn);
        if (!plan.Ok) return plan.Verdict;
        if (RefusalOf(plan) is { } refusal) return refusal;
        var railId = RailItems.Of(RailRole.Track);
        if (!player.IsCreative && (railId == 0 || player.Inventory.CountFor(railId) < plan.Rails))
            return TrackVerdict.NoRails;
        if (TrackPlanner.Lay(Graph, plan) is not { } span) return TrackVerdict.Blocked;
        if (!player.IsCreative) player.Inventory.Remove(railId, plan.Rails);
        _world.Sounds.PlayAt(LaySfx, span.Curve.PointAt(span.Length * 0.5f));
        return TrackVerdict.Ok;
    }

    /// <summary>
    /// A blow of <paramref name="player"/>'s held tool on the track <paramref name="along"/> blocks along a span. Only a
    /// pickaxe counts (<see cref="TrackMining"/>), or any hand in creative, which breaks it at once; the blow that breaks
    /// it takes up the rail there and its neighbors (<see cref="TrackSection.At"/>), into the player's pack (dropped where
    /// they lay when it is full; nothing for a creative player). A client only counts, for its progress: the track is the
    /// server's to cut.
    /// </summary>
    public TrackBlow HitTrack(PlayerContext player, int spanId, float along)
    {
        if (Graph.Span(spanId) is not { } span || !(along >= 0f && along <= span.Length)) return TrackBlow.None;
        var at = span.Curve.PointAt(along);
        if (!InReach(player, at)) return TrackBlow.None;
        var held = player.Inventory.HeldItem;
        if (!player.IsCreative && !TrackMining.CanMine(held)) return TrackBlow.Refused;
        var blow = player.IsCreative
            ? TrackBlow.Broke
            : MiningOf(player).Hit(spanId, along, Mining.BlockDamage(held), TrackMining.GapSeconds(player), _seconds,
                NetworkConfig.NetBreakSlackSeconds);
        if (blow == TrackBlow.None) return blow;
        _world.Sounds.PlayAt(HitSfx, at, player.PlayerId);
        if (blow == TrackBlow.Broke && !_clientMode)
            BreakSection(spanId, TrackSection.At(span.Length, along), player);
        return blow;
    }

    /// <summary>The local player's wheel turns the end of track it places next by <paramref name="steps"/> headings
    /// (<see cref="RailClicks.Turn"/>); a client tells the server, which lays by the same turn.</summary>
    public void TurnLocal(int steps)
    {
        var player = _world.LocalPlayer.LocalContext();
        Clicks.Turn(player, Clicks.TurnOf(player) + steps);
        if (_clientMode) _world.Intents.RaiseIntent(WorldIntent.RailTurn(player.Eye, player.ViewDirection, Clicks.TurnOf(player)));
    }

    /// <summary>Forgets what a player who left was laying and mining.</summary>
    public void Forget(int playerId)
    {
        Clicks.Forget(playerId);
        _mining.Remove(playerId);
    }

    /// <summary>How far <paramref name="player"/> has broken the track <paramref name="along"/> a span, 0..1.</summary>
    public float ProgressOn(PlayerContext player, int spanId, float along) =>
        MiningOf(player).ProgressOn(spanId, along, _seconds);

    private TrackMining MiningOf(PlayerContext player)
    {
        if (!_mining.TryGetValue(player.PlayerId, out var mining)) _mining[player.PlayerId] = mining = new TrackMining();
        return mining;
    }

    /// <summary>
    /// Turns the switch at a node to its next way (each side that has two or more spans moves on by one). False when the
    /// node is out of reach or no switch.
    /// </summary>
    public bool Switch(PlayerContext player, int nodeId)
    {
        if (Graph.Node(nodeId) is not { IsSwitch: true } node || !InReach(player, node.Position)) return false;
        foreach (var sign in (ReadOnlySpan<int>)[1, -1])
        {
            var side = node.Side(sign);
            if (side.Count < 2) continue;
            var next = side[(side.IndexOf(node.Selected(sign)) + 1) % side.Count];
            Graph.SetSwitch(node.Id, sign, next);
        }
        _world.Sounds.PlayAt(SwitchSfx, node.Position);
        return true;
    }

    /// <summary>Sets a cart the held item makes down on a span, paying the item (a creative player keeps it). Null when
    /// the span is gone or out of reach, or the player holds no such cart.</summary>
    public Cart? PlaceCart(PlayerContext player, CartKind kind, int spanId, float distance)
    {
        var itemId = RailItems.Of(kind == CartKind.Chest ? RailRole.ChestCart : RailRole.Cart);
        if (Graph.Span(spanId) is not { } span || !float.IsFinite(distance)) return null;
        if (!InReach(player, span.Curve.PointAt(distance))) return null;
        if (!player.IsCreative && (itemId == 0 || player.Inventory.CountFor(itemId) < 1)) return null;
        if (Carts.Add(kind, Graph, span, distance) is not { } cart) return null;
        if (!player.IsCreative) player.Inventory.Remove(itemId, 1);
        _world.Sounds.PlayAt(LaySfx, cart.Position);
        return cart;
    }

    /// <summary>
    /// A blow on a cart: it rolls along the swing's way, and the <see cref="RailConfig.HitsToBreak"/>th blow in a row
    /// breaks it into its item (and a chest cart's load) at its place; its rider gets off first. False when out of reach.
    /// </summary>
    public bool Hit(PlayerContext player, int cartId, Vector3 aim)
    {
        if (Carts.Find(cartId) is not { } cart || !InReach(player, cart.Position)) return false;
        var push = Vector3.Dot(aim.FlattenY().NormalizeSafeOr(Vector3.Zero), cart.Forward);
        cart.Speed += RailConfig.HitPush * MathF.Sign(push) * MathF.Min(1f, MathF.Abs(push) * 2f);
        cart.Hits++;
        cart.SinceHit = 0f;
        _world.Sounds.PlayAt(HitSfx, cart.Position);
        if (cart.Hits >= RailConfig.HitsToBreak && cart.Rider == 0) BreakCart(cart, player.IsCreative);
        return true;
    }

    /// <summary>Seats <paramref name="riderId"/> in a free cart in reach of <paramref name="player"/> (a plain cart only).
    /// False when it cannot get in.</summary>
    public bool Ride(PlayerContext player, int riderId, int cartId)
    {
        if (Carts.Find(cartId) is not { Rider: 0, Kind: CartKind.Plain } cart || !InReach(player, cart.Position)) return false;
        if (Carts.RiddenBy(riderId) != null || !Riding.Seat(cart, riderId)) return false;
        cart.Input = default;
        _world.Sounds.PlayAt(RideSfx, cart.Position);
        return true;
    }

    /// <summary>The input of <paramref name="riderId"/>'s cart this step, and the way it looks.</summary>
    public void Steer(int riderId, CartInput input, Vector3 look)
    {
        if (Carts.RiddenBy(riderId) is not { } cart) return;
        cart.Input = input;
        if (look.FlattenY().LengthSquared() > 1e-6f) cart.RiderLook = Vector3.Normalize(look.FlattenY());
    }

    // --- A client's copy ---

    /// <summary>A client takes track changes from the server (<see cref="Net.RailNetCodec"/>).</summary>
    public void ApplyTrack(Networking.PacketReader reader) => Net.RailNetCodec.Apply(reader, Graph);

    /// <summary>A client takes the server's carts (<see cref="Net.RailNetCodec.ReadCarts"/>).</summary>
    public void ApplyCarts(Networking.PacketReader reader)
    {
        Net.RailNetCodec.ReadCarts(reader, _snapshot);
        Carts.ApplySnapshot(_snapshot, Graph);
    }

    /// <summary>Where the rider of <paramref name="cart"/> has its eye, at the drawn blend between steps.</summary>
    public static Vector3 SeatEye(Cart cart, float blend) =>
        cart.PoseAt(blend).Position + new Vector3(0f, RailConfig.SeatEyeHeight, 0f);

    // --- Breaking ---

    // Cuts a section out of a span and gives its rails to the player who mined it (none to a creative one), or drops them
    // as one pile at its middle (a broken bed, track that lost its ground); a cart on it derails, one on what stays rolls on
    private void BreakSection(int spanId, TrackSection section, PlayerContext? giveTo)
    {
        if (Graph.Span(spanId) is not { } span) return;
        var cut = TrackCut.Cut(Graph, span, section);
        Carts.Rehome(span, section, cut, Graph);
        if (cut.Before != null) _watch?.Mark(cut.Before.Id);
        if (cut.After != null) _watch?.Mark(cut.After.Id);
        _world.Sounds.PlayAt(BreakSfx, span.Curve.PointAt(section.Middle));
        var railId = RailItems.Of(RailRole.Track);
        if (railId == 0 || giveTo is { IsCreative: true }) return;
        var left = cut.Rails - (giveTo?.Inventory.AddUpTo(railId, cut.Rails) ?? 0);
        _world.DropSpawner.SpawnAt(railId, span.Curve.PointAt(section.Middle) + Vector3.UnitY * 0.3f, count: left);
    }

    // A cart whose span went: it falls off as its item, and its load spills
    private void Derail(Cart cart) => Spill(cart, dropItem: true);

    // The end of track came too fast: the rider is thrown off ahead of the cart, which stays
    private void Tip(Cart cart) => Riding.Release(cart, ahead: true);

    private void BreakCart(Cart cart, bool creative)
    {
        Carts.Remove(cart);
        Spill(cart, dropItem: !creative);
        _world.Sounds.PlayAt(BreakSfx, cart.Position);
    }

    private void Spill(Cart cart, bool dropItem)
    {
        var at = cart.Position + new Vector3(0f, 0.5f, 0f);
        var itemId = RailItems.Of(cart.Kind == CartKind.Chest ? RailRole.ChestCart : RailRole.Cart);
        if (dropItem && itemId != 0) _world.DropSpawner.SpawnAt(itemId, at);
        // The load spills once: the cart forgets it, so no open screen can take from it after
        if (cart.Chest is { } chest) ChestManager.SpillAt(chest, at, _world.DropSpawner);
        cart.Chest = null;
        Riding.Release(cart, ahead: false);
    }

    /// <summary>
    /// The chest of cart <paramref name="cartId"/> as a player at <paramref name="eye"/> reaches it: null unless it is a
    /// chest cart in reach (with a chest's slack) whose point is loaded and, to be <paramref name="opening"/> it, rolls no
    /// faster than <see cref="RailConfig.ChestOpenMaxSpeed"/>. A client holds no cart contents and always gets null.
    /// </summary>
    public ChestState? CartChest(int cartId, Vector3 eye, float reach, bool opening)
    {
        if (Carts.Find(cartId) is not { Kind: CartKind.Chest, Chest: { } chest } cart) return null;
        if (!_rail.IsLoaded(cart.Position)) return null;
        if (!CartChestInReach(eye, cart.Position, reach)) return null;
        if (opening && MathF.Abs(cart.Speed) > RailConfig.ChestOpenMaxSpeed) return null;
        return chest;
    }

    /// <summary>Whether a cart's chest at <paramref name="cartPosition"/> is within <paramref name="reach"/> (plus a
    /// chest's slack) of an eye: the one rule the server, singleplayer and a client's own early close share.</summary>
    public static bool CartChestInReach(Vector3 eye, Vector3 cartPosition, float reach) =>
        Vector3.Distance(eye, cartPosition + new Vector3(0f, 0.5f, 0f)) <= reach + ChestAccess.ReachSlackBlocks;

    // --- Reach ---

    // A click reaches a point within the interaction reach (and a little slack, as a chest allows) of the player's eye
    private static bool InReach(PlayerContext player, Vector3 point) =>
        Vector3.Distance(player.Eye, point) <= World.InteractionReach + ChestAccess.ReachSlackBlocks;
}
