using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Railway.Carts;

/// <summary>
/// The carts of one world and their fixed-step clock (<see cref="CartClock"/>). On the authoritative side
/// (singleplayer, the server) each step moves every cart (<see cref="CartMotion"/>), then lets two carts that touch
/// bump (they trade the speeds they meet at, <see cref="RailConfig.BumpRestitution"/>); a cart whose span is gone and
/// one whose rider tipped off are handed to the caller. A client's copy (<see cref="Mirror"/>) moves its carts the same
/// way, so they glide between the server's snapshots, and eases each toward a shadow that restarts from every snapshot
/// (<see cref="ApplySnapshot"/>) and runs on with the same steps: close it closes the gap a little each step, far or on
/// another span it snaps. Main thread only. GL-free.
/// </summary>
public sealed class CartManager(bool mirror)
{
    private readonly List<Cart> _carts = [];
    private readonly Dictionary<int, Cart> _shadows = [];
    private readonly HashSet<int> _seen = [];
    private readonly List<Cart> _gone = [];
    private readonly CartClock _clock = new();
    private int _nextId = 1;

    /// <summary>Whether this is a client's copy of the server's carts.</summary>
    public bool Mirror { get; } = mirror;

    /// <summary>Every cart.</summary>
    public IReadOnlyList<Cart> Carts => _carts;

    /// <summary>How far past the last step the frame is (the draw's blend).</summary>
    public float Blend => _clock.Blend;

    /// <summary>The cart with <paramref name="id"/>, or null.</summary>
    public Cart? Find(int id)
    {
        foreach (var cart in _carts)
            if (cart.Id == id)
                return cart;
        return null;
    }

    /// <summary>The cart <paramref name="rider"/> rides, or null.</summary>
    public Cart? RiddenBy(int rider)
    {
        if (rider == 0) return null;
        foreach (var cart in _carts)
            if (cart.Rider == rider)
                return cart;
        return null;
    }

    /// <summary>Sets a new cart down on a span (authoritative side); null at <see cref="RailConfig.MaxCarts"/>.</summary>
    public Cart? Add(CartKind kind, TrackGraph graph, TrackSpan span, float distance)
    {
        if (_carts.Count >= RailConfig.MaxCarts) return null;
        var cart = new Cart(_nextId++, kind);
        if (kind == CartKind.Chest) cart.Chest = new ChestState(RailConfig.ChestCartSlots);
        CartMotion.Place(cart, graph, span, distance);
        _carts.Add(cart);
        return cart;
    }

    /// <summary>Adds a cart with the id it had (a save restoring it).</summary>
    public Cart Put(Cart cart)
    {
        _carts.Add(cart);
        _nextId = Math.Max(_nextId, cart.Id + 1);
        return cart;
    }

    /// <summary>
    /// Moves the carts of a span that was cut (<see cref="TrackCut"/>) onto the stubs they stand on; one on the section
    /// taken out keeps the span that is gone, so its next step derails it.
    /// </summary>
    public void Rehome(TrackSpan span, TrackSection section, TrackCut cut, TrackGraph graph)
    {
        foreach (var cart in _carts)
        {
            if (cart.SpanId != span.Id) continue;
            if (cut.Before is { } before && cart.Distance < section.From)
                (cart.SpanId, cart.Distance) = (before.Id, cart.Distance / section.From * before.Length);
            else if (cut.After is { } after && cart.Distance > section.To)
                (cart.SpanId, cart.Distance) =
                    (after.Id, (cart.Distance - section.To) / (span.Length - section.To) * after.Length);
            else
                continue;
            CartMotion.Pose(cart, graph);
        }
    }

    /// <summary>Takes a cart out.</summary>
    public void Remove(Cart cart)
    {
        _carts.Remove(cart);
        _shadows.Remove(cart.Id);
    }

    /// <summary>Forgets every cart (a client leaving).</summary>
    public void Clear()
    {
        _carts.Clear();
        _shadows.Clear();
    }

    /// <summary>
    /// One frame: as many fixed steps as the frame holds. <paramref name="derailed"/> hears of each cart whose span is
    /// gone (authoritative side only; a client waits for the server's word), <paramref name="tipped"/> of each that hit
    /// the end of track too fast. Returns how many steps ran.
    /// </summary>
    public int Update(float deltaTime, TrackGraph graph, ICartWorld world, Action<Cart>? derailed, Action<Cart>? tipped)
    {
        var steps = _clock.Advance(deltaTime);
        for (var step = 0; step < steps; step++)
        {
            _gone.Clear();
            foreach (var cart in _carts)
            {
                cart.Tipped = false;
                if (!CartMotion.Step(cart, graph, world, CartClock.StepSeconds))
                {
                    if (!Mirror) _gone.Add(cart);
                    continue;
                }
                if (cart.Tipped) tipped?.Invoke(cart);
                if (Mirror && _shadows.TryGetValue(cart.Id, out var shadow))
                {
                    shadow.Input = cart.Input;
                    shadow.RiderLook = cart.RiderLook;
                    shadow.Rider = cart.Rider;
                    CartMotion.Step(shadow, graph, world, CartClock.StepSeconds);
                    Ease(cart, shadow, graph);
                }
            }
            foreach (var cart in _gone)
            {
                derailed?.Invoke(cart);
                Remove(cart);
            }
            if (!Mirror) Bump();
        }
        foreach (var cart in _carts)
        {
            cart.SinceHit += deltaTime;
            if (cart.SinceHit > RailConfig.HitDecaySeconds) cart.Hits = 0;
        }
        return steps;
    }

    /// <summary>
    /// A client takes the server's carts: each one named restarts its shadow from the server's span, distance and speed
    /// (a new one is set down there at once), and a cart the snapshot leaves out is gone. Only a client calls it.
    /// </summary>
    public void ApplySnapshot(IReadOnlyList<CartSnapshot> snapshot, TrackGraph graph)
    {
        _seen.Clear();
        foreach (var entry in snapshot)
        {
            if (graph.Span(entry.SpanId) is not { } span) continue;
            _seen.Add(entry.Id);
            var cart = Find(entry.Id);
            if (cart == null)
            {
                cart = new Cart(entry.Id, entry.Kind);
                CartMotion.Place(cart, graph, span, entry.Distance);
                cart.Speed = entry.Speed;
                _carts.Add(cart);
            }
            cart.Rider = entry.Rider;
            if (!_shadows.TryGetValue(entry.Id, out var shadow)) _shadows[entry.Id] = shadow = new Cart(entry.Id, entry.Kind);
            CartMotion.Place(shadow, graph, span, entry.Distance);
            shadow.Speed = entry.Speed;
            shadow.Rider = entry.Rider;
        }
        _gone.Clear();
        foreach (var cart in _carts)
            if (!_seen.Contains(cart.Id))
                _gone.Add(cart);
        foreach (var cart in _gone) Remove(cart);
    }

    // The client's cart closes on its shadow: on the same span a share of the gap a step, anywhere else at once
    private static void Ease(Cart cart, Cart shadow, TrackGraph graph)
    {
        if (cart.SpanId == shadow.SpanId && MathF.Abs(cart.Distance - shadow.Distance) < RailConfig.MirrorSnapBlocks)
        {
            cart.Distance += (shadow.Distance - cart.Distance) * RailConfig.MirrorEaseShare;
            cart.Speed += (shadow.Speed - cart.Speed) * RailConfig.MirrorEaseShare;
            CartMotion.Pose(cart, graph);
            return;
        }
        cart.SpanId = shadow.SpanId;
        cart.Distance = shadow.Distance;
        cart.Speed = shadow.Speed;
        CartMotion.Pose(cart, graph);
    }

    // Two carts closer than a cart's length trade the speeds they meet at along the line between them
    private void Bump()
    {
        for (var i = 0; i < _carts.Count; i++)
        for (var j = i + 1; j < _carts.Count; j++)
        {
            var a = _carts[i];
            var b = _carts[j];
            var gap = b.Position - a.Position;
            var distance = gap.Length();
            if (distance >= RailConfig.CartLength || distance < 1e-4f) continue;
            var line = gap / distance;
            var aAlong = Vector3.Dot(a.Forward, line);
            var bAlong = Vector3.Dot(b.Forward, line);
            if (MathF.Abs(aAlong) < 0.3f || MathF.Abs(bAlong) < 0.3f) continue;
            // Each one's speed toward the other, along the line from a to b
            var aToward = a.Speed * aAlong;
            var bToward = b.Speed * bAlong;
            if (aToward - bToward <= 0f) continue;
            var e = RailConfig.BumpRestitution;
            var aAfter = (aToward + bToward) * 0.5f - (aToward - bToward) * 0.5f * e;
            var bAfter = (aToward + bToward) * 0.5f + (aToward - bToward) * 0.5f * e;
            a.Speed = aAfter / aAlong;
            b.Speed = bAfter / bAlong;
        }
    }
}
