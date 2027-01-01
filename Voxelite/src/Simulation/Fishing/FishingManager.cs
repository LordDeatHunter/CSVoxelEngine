using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// Fishing on the authoritative side (singleplayer and the server; a client only mirrors its lures and is sent its own
/// bar): one <see cref="FishingSession"/> per player with a line out. A cast (<see cref="Cast"/>) throws the held rod's
/// lure; a settled floating lure draws the nearest calm fish in range (the bait's <see cref="Items.BaitProfile.Range"/>
/// widening it), which bites at the bait's <see cref="Items.BaitProfile.Bite"/> rate once it is close. The bitten lure is
/// that fish's alone (<see cref="FishingLure.TryBite"/>) and the reel minigame (<see cref="FishingMinigame"/>) runs on
/// the angler's buttons (<see cref="SetInput"/>): a catch lands the fish's loot flying to the angler, eats one bait and
/// wears the rod; a loss spooks the fish and leaves the lure out. A reel (<see cref="Reel"/>) outside a fight, putting
/// the rod away, leaving, a line past <see cref="FishingConfig.MaxLineBlocks"/>, lava or
/// <see cref="FishingConfig.LureMaxSeconds"/> bring the lure back. Main thread only.
/// </summary>
public sealed class FishingManager(Action<PlayerContext>? inventoryChanged = null, Random? random = null)
{
    private readonly Dictionary<int, FishingSession> _sessions = [];
    private readonly List<int> _ended = [];
    private readonly List<FishingLure> _lures = [];
    private readonly List<ushort> _loot = [];
    private readonly Random _random = random ?? new Random();

    /// <summary>Every lure out, for the draw and the entity broadcast.</summary>
    public IReadOnlyList<FishingLure> Lures => _lures;

    /// <summary>Player <paramref name="playerId"/>'s lure, or null when none is out.</summary>
    public FishingLure? LureOf(int playerId) => _sessions.GetValueOrDefault(playerId)?.Lure;

    /// <summary>Whether player <paramref name="playerId"/> is in a reel minigame (its buttons drive it).</summary>
    public bool IsPlaying(int playerId) => _sessions.GetValueOrDefault(playerId)?.Game != null;

    /// <summary>The bar player <paramref name="playerId"/> sees: the running game's, a finished one's for a moment after,
    /// or null.</summary>
    public FishingBarState? BarOf(int playerId)
    {
        if (!_sessions.TryGetValue(playerId, out var session)) return null;
        if (session.Game is { } game) return game.State;
        return session.ResultSeconds > 0f ? session.Result : null;
    }

    /// <summary>
    /// <paramref name="angler"/> casts the rod in its main hand with a release at <paramref name="charge"/>
    /// (<see cref="FishingCast"/>). False when it holds no rod, already has a line out or the release was too quick.
    /// </summary>
    public bool Cast(PlayerContext angler, float charge, ChunkManager chunks)
    {
        if (!FishingCast.Casts(charge) || RodBait.HeldRod(angler.Inventory) is not { Item.Rod: { } rod } stack) return false;
        if (_sessions.TryGetValue(angler.PlayerId, out var session) && (session.Lure != null || session.Game != null))
            return false;
        var (start, velocity) = FishingCast.Launch(angler.Eye, angler.ViewDirection, rod.CastSpeed, charge);
        // Cast with a wall at the nose, it leaves from the eye instead of inside the wall
        if (BoxSweep.IsColliding(start, new Vector3(FishingConfig.LureHalfExtent), chunks)) start = angler.Eye;
        session ??= _sessions[angler.PlayerId] = new FishingSession(angler);
        session.Lure = new FishingLure(angler.PlayerId, start, velocity, RodBait.Of(stack).BaitId);
        session.AttractIn = FishingConfig.AttractIntervalSeconds;
        _lures.Add(session.Lure);
        return true;
    }

    /// <summary><paramref name="angler"/> reels its lure in; false when none is out or a fish is on (the buttons then
    /// drive the minigame instead).</summary>
    public bool Reel(PlayerContext angler)
    {
        if (!_sessions.TryGetValue(angler.PlayerId, out var session) || session.Lure == null || session.Game != null)
            return false;
        ReelIn(session, spook: false);
        return true;
    }

    /// <summary>The buttons player <paramref name="playerId"/> holds for its minigame.</summary>
    public void SetInput(int playerId, bool left, bool right)
    {
        if (!_sessions.TryGetValue(playerId, out var session)) return;
        session.Left = left;
        session.Right = right;
    }

    /// <summary>
    /// The nearest calm fish within twice the lure's reach bites player <paramref name="playerId"/>'s floating lure at
    /// once, starting the fight: the seam a visual scenario and the tests use instead of waiting out the random bite.
    /// False when no floating lure is free or no such fish is near.
    /// </summary>
    public bool ForceBite(int playerId, IReadOnlyList<Animal> wildlife)
    {
        if (!_sessions.TryGetValue(playerId, out var session) || session.Lure is not { HoldsFish: true, IsBitten: false } lure
            || session.Game != null)
            return false;
        var range = 2f * FishingConfig.LureRangeBlocks * (RodBait.ProfileOf(lure.BaitId)?.Range ?? 1f);
        var fish = session.Drawn ?? NearestCalmFish(wildlife, lure.Position, range);
        if (fish == null) return false;
        fish.DrawTo(lure.Position);
        session.Drawn = fish;
        Bite(session, lure, fish);
        return session.Game != null;
    }

    /// <summary>Drops every line (the world is going away).</summary>
    public void Clear()
    {
        _sessions.Clear();
        _lures.Clear();
    }

    /// <summary>One authoritative step: the lures fly and float, draw fish and take bites, and the minigames run.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<Animal> wildlife, DropManager drops)
    {
        foreach (var (id, session) in _sessions)
        {
            Step(session, deltaTime, chunks, wildlife, drops);
            if (session.IsOver) _ended.Add(id);
        }
        foreach (var id in _ended) _sessions.Remove(id);
        _ended.Clear();
    }

    private void Step(FishingSession session, float deltaTime, ChunkManager chunks, IReadOnlyList<Animal> wildlife,
        DropManager drops)
    {
        session.ResultSeconds = MathF.Max(0f, session.ResultSeconds - deltaTime);
        if (session.Lure is not { } lure) return;
        var angler = session.Angler;
        if (!angler.Present || RodBait.HeldRod(angler.Inventory) == null)
        {
            ReelIn(session, spook: true);
            return;
        }

        if (session.Drawn is { IsHooked: true } hooked) lure.Tug(hooked.Position, deltaTime);
        lure.Update(deltaTime, chunks);
        if (lure.Burned || lure.AgeSeconds > FishingConfig.LureMaxSeconds
            || Vector3.DistanceSquared(lure.Position, angler.Eye) > FishingConfig.MaxLineBlocks * FishingConfig.MaxLineBlocks)
        {
            ReelIn(session, spook: true);
            return;
        }

        if (session.Game != null)
        {
            Fight(session, lure, deltaTime, drops);
            return;
        }
        Attract(session, lure, deltaTime, wildlife);
    }

    // A settled floating lure draws one fish at a time; the drawn fish follows it and bites once close
    private void Attract(FishingSession session, FishingLure lure, float deltaTime, IReadOnlyList<Animal> wildlife)
    {
        if (!lure.HoldsFish || lure.FloatSeconds < FishingConfig.LureSettleSeconds)
        {
            LetGo(session);
            return;
        }
        var bait = RodBait.ProfileOf(lure.BaitId);
        if (session.Drawn is { } fish)
        {
            if (fish.IsDying || fish.IsBeached || !fish.IsLured)
            {
                session.Drawn = null;
                return;
            }
            fish.DrawTo(lure.Position);
            session.DrawnSeconds += deltaTime;
            var close = InBiteReach(fish.Position, lure.Position);
            // Its patience starts at the lure, however long the way up was
            if (close && !session.DrawnClose)
            {
                session.DrawnClose = true;
                session.DrawnSeconds = 0f;
            }
            if (session.DrawnSeconds > FishingConfig.LureLoseInterestSeconds)
            {
                LetGo(session);
                return;
            }
            if (close
                && _random.NextDouble() < FishingConfig.BiteChancePerSecond * (bait?.Bite ?? 1f) * deltaTime)
                Bite(session, lure, fish);
            return;
        }

        session.AttractIn -= deltaTime;
        if (session.AttractIn > 0f) return;
        session.AttractIn = FishingConfig.AttractIntervalSeconds;
        var range = FishingConfig.LureRangeBlocks * (bait?.Range ?? 1f);
        if (NearestCalmFish(wildlife, lure.Position, range) is not { } nearest) return;
        nearest.DrawTo(lure.Position);
        session.Drawn = nearest;
        session.DrawnSeconds = 0f;
        session.DrawnClose = false;
    }

    /// <summary>Whether a fish at <paramref name="fish"/> is close enough to bite the lure at <paramref name="lure"/>.</summary>
    public static bool InBiteReach(Vector3 fish, Vector3 lure)
    {
        var across = new Vector2(fish.X - lure.X, fish.Z - lure.Z);
        return across.LengthSquared() <= FishingConfig.BiteReachBlocks * FishingConfig.BiteReachBlocks
               && MathF.Abs(fish.Y - lure.Y) <= FishingConfig.BiteReachUpDownBlocks;
    }

    // The nearest within range across the water, however deep it swims under the lure (to LureDepthBlocks)
    private static Fish? NearestCalmFish(IReadOnlyList<Animal> wildlife, Vector3 at, float range)
    {
        Fish? best = null;
        var bestSquared = range * range;
        foreach (var animal in wildlife)
        {
            if (animal is not Fish { TakesLure: true } fish) continue;
            if (MathF.Abs(fish.Position.Y - at.Y) > FishingConfig.LureDepthBlocks) continue;
            var squared = new Vector2(fish.Position.X - at.X, fish.Position.Z - at.Z).LengthSquared();
            if (squared > bestSquared) continue;
            best = fish;
            bestSquared = squared;
        }
        return best;
    }

    // The drawn fish takes the lure: it is that fish's alone and the fight starts, the pull by the fish's size
    private void Bite(FishingSession session, FishingLure lure, Fish fish)
    {
        if (!lure.TryBite(fish)) return;
        fish.Hook();
        session.Game = new FishingMinigame(FishingMinigame.PullOf(Fish.HeightOf(fish.Kind)), _random);
        session.Left = false;
        session.Right = false;
    }

    private void Fight(FishingSession session, FishingLure lure, float deltaTime, DropManager drops)
    {
        var game = session.Game!;
        if (session.Drawn is not { IsDying: false, IsHooked: true } fish)
        {
            // The fish was lost some other way (killed, gone): the fight ends as an escape, nobody spooked
            End(session, lure, FishingOutcome.Escaped, spookFrom: null);
            return;
        }
        fish.DrawTo(lure.Position);
        game.Step(deltaTime, session.Left, session.Right);
        switch (game.Outcome)
        {
            case FishingOutcome.Playing:
                return;
            case FishingOutcome.Caught:
                Land(session, lure, fish, drops);
                return;
            default:
                End(session, lure, game.Outcome, session.Angler.Eye);
                return;
        }
    }

    // The fight is over without a catch: the fish flees (when spooked), the lure is free for the next fish
    private static void End(FishingSession session, FishingLure lure, FishingOutcome outcome, Vector3? spookFrom)
    {
        var state = session.Game!.State;
        session.Result = state with { Outcome = outcome };
        session.ResultSeconds = FishingConfig.ResultShowSeconds;
        session.Game = null;
        if (spookFrom is { } from) session.Drawn?.Spook(from);
        session.Drawn = null;
        lure.ClearBite();
    }

    // A catch: the fish's loot flies from the lure to the angler, the fish is gone, one bait eaten, the rod worn and
    // the line reeled in
    private void Land(FishingSession session, FishingLure lure, Fish fish, DropManager drops)
    {
        var angler = session.Angler;
        _loot.Clear();
        var (x, y, z) = fish.Position.BlockCell();
        fish.Type.LootTable?.Roll(new LootContext(x, y, z), _loot);
        var from = lure.Position + new Vector3(0f, FishingConfig.CatchLaunchLiftBlocks, 0f);
        var toss = CatchToss(from, angler.Eye - new Vector3(0f, FishingConfig.CatchAimBelowEyeBlocks, 0f));
        drops.SpawnAllAt(_loot, from, () => toss);
        fish.Land();

        session.Result = session.Game!.State;
        session.ResultSeconds = FishingConfig.ResultShowSeconds;
        session.Game = null;
        session.Drawn = null;
        WearRod(angler);
        RemoveLure(session);
    }

    /// <summary>The launch velocity that carries a drop from <paramref name="from"/> to <paramref name="to"/> in
    /// <see cref="FishingConfig.CatchFlightSeconds"/> under a loose body's gravity.</summary>
    public static Vector3 CatchToss(Vector3 from, Vector3 to)
    {
        const float t = FishingConfig.CatchFlightSeconds;
        return (to - from) / t + new Vector3(0f, 0.5f * BodyMotion.Gravity * t, 0f);
    }

    // A landed fish eats one bait and wears the rod; a rod that breaks gives back what bait it still held
    private void WearRod(PlayerContext angler)
    {
        var inventory = angler.Inventory;
        if (RodBait.HeldRod(inventory) is not { } rod) return;
        RodBaiting.Consume(rod);
        var left = RodBait.Of(rod);
        if (inventory.DamageTool(inventory.SelectedToolInstance) && left.IsBaited)
            inventory.Add(left.BaitId, left.Count, autoEquip: false);
        inventoryChanged?.Invoke(angler);
    }

    // The lure comes back: a hooked fish (the line went with the rod or snapped) flees, a drawn one swims off
    private void ReelIn(FishingSession session, bool spook)
    {
        if (session.Game != null && session.Lure is { } lure)
            End(session, lure, FishingOutcome.Escaped, spook ? session.Angler.Eye : null);
        LetGo(session);
        RemoveLure(session);
    }

    private static void LetGo(FishingSession session)
    {
        session.Drawn?.ReleaseLure(FishingConfig.LureShunSeconds);
        session.Drawn = null;
    }

    private void RemoveLure(FishingSession session)
    {
        if (session.Lure is { } lure) _lures.Remove(lure);
        session.Lure = null;
    }
}
