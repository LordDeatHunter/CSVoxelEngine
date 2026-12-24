using System;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Railway;

/// <summary>
/// One player's mining of track: the section it hits and the damage dealt to it, which a pickaxe's blows add up to
/// <see cref="RailConfig.TrackHardness"/>. The client that swings and the server that judges its blows count by the same
/// rule: a blow no sooner than the tool's own pace after the last, on another place or after
/// <see cref="RailConfig.TrackMendSeconds"/> of rest the count starts over. GL-free; main thread only.
/// </summary>
public sealed class TrackMining
{
    // How far two aims along a span may differ and still name the same section
    private const float SameBlocks = 0.05f;

    private int _spanId;
    private float _along;
    private float _damage;
    private double _lastAt = double.NegativeInfinity;
    private double _readyAt = double.NegativeInfinity;

    /// <summary>Whether <paramref name="held"/> mines track: a pickaxe, nothing else.</summary>
    public static bool CanMine(Item? held) => Mining.IsPickaxe(held);

    /// <summary>Seconds between a player's blows on track: the held pickaxe's block pace (a hand's for anything else),
    /// quickened or slowed by the player's effects and gear like any mining.</summary>
    public static float GapSeconds(PlayerContext player)
    {
        var held = player.Inventory.HeldItem;
        var gap = CanMine(held)
            ? MathF.Min(Mining.BlockHitGapMs(held), Mining.DefaultBlockHitGapMs)
            : Mining.DefaultBlockHitGapMs;
        var factor = (player.Health?.Effects.AttackFactor ?? 1f) * player.Inventory.Equipment.Stats.MiningFactor;
        return gap / 1000f / MathF.Max(factor, 0.05f);
    }

    /// <summary>How far the section at <paramref name="along"/> of a span is broken at <paramref name="now"/>, 0..1.</summary>
    public float ProgressOn(int spanId, float along, double now) =>
        IsOn(spanId, along, now) ? Math.Clamp(_damage / RailConfig.TrackHardness, 0f, 1f) : 0f;

    /// <summary>
    /// A blow of <paramref name="damage"/> at <paramref name="along"/> of a span, by a tool that swings every
    /// <paramref name="gapSeconds"/>. One that comes too soon counts for nothing (<paramref name="slackSeconds"/> forgives
    /// a late message's jitter, never a faster pace).
    /// </summary>
    public TrackBlow Hit(int spanId, float along, float damage, float gapSeconds, double now, double slackSeconds)
    {
        if (now + slackSeconds < _readyAt) return TrackBlow.None;
        _readyAt = Math.Max(now, _readyAt) + gapSeconds;
        if (!IsOn(spanId, along, now)) (_spanId, _along, _damage) = (spanId, along, 0f);
        _lastAt = now;
        _damage += damage;
        if (_damage < RailConfig.TrackHardness) return TrackBlow.Hit;
        _spanId = 0;
        return TrackBlow.Broke;
    }

    private bool IsOn(int spanId, float along, double now) =>
        spanId != 0 && spanId == _spanId && MathF.Abs(along - _along) <= SameBlocks
        && now - _lastAt <= RailConfig.TrackMendSeconds;
}
