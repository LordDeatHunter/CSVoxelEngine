using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Guard;

/// <summary>
/// One player's guard, GL-free. A press raises it (<see cref="Raise"/>, paying <see cref="CombatConfig.GuardRaiseCost"/>);
/// it turns nothing until its item's <see cref="GuardProfile.RaiseSeconds"/> have passed (<see cref="Update"/>), then
/// blocks the next blow it can turn (<see cref="TryBlock"/>: the kind its item can turn, from the front, paid with the
/// item's <see cref="GuardProfile.StaminaPerBlock"/>). A held guard goes on blocking for as long as the pool pays; the
/// last of a pool that cannot cover a block still turns one blow, which empties it and breaks the guard (spent until the
/// button is released and pressed again), and so does swapping away from the guarding item while it is raised. Owned by
/// <see cref="PlayerHealth"/>, so singleplayer's pool and each server player's have one; the local camera reads it to
/// block the hits that reach it.
/// </summary>
public sealed class PlayerGuard
{
    private float _raised;

    /// <summary>Where the guard is.</summary>
    public GuardState State { get; private set; }

    /// <summary>The raised item's guard, null while lowered.</summary>
    public GuardProfile? Profile { get; private set; }

    /// <summary>Whether the raised item is in the offhand (a shield) rather than the main hand (a sword).</summary>
    public bool Offhand { get; private set; }

    /// <summary>Whether the guard is coming up or up: the guard pose shows, the walk slows and no attack starts.</summary>
    public bool IsRaised => State is GuardState.Raising or GuardState.Up;

    /// <summary>How far the raise has come, 0..1 (1 once up, 0 while lowered or spent): the pose's blend.</summary>
    public float RaiseProgress => State switch
    {
        GuardState.Up => 1f,
        GuardState.Raising when Profile is { RaiseSeconds: > 0f } p => Math.Clamp(_raised / p.RaiseSeconds, 0f, 1f),
        _ => 0f,
    };

    /// <summary>How many blows this guard has blocked, ever: a reader (the local feedback) compares it with the count it
    /// saw last to play each block once.</summary>
    public int Blocks { get; private set; }

    /// <summary>
    /// A press: raises <paramref name="profile"/> held in the <paramref name="offhand"/> or main hand, paying the raise
    /// from <paramref name="stamina"/> (free when <paramref name="free"/> or with no pool). Only from
    /// <see cref="GuardState.Lowered"/>; a raise the pool cannot pay leaves the guard spent until the button is released.
    /// Returns whether it started.
    /// </summary>
    public bool Raise(GuardProfile profile, bool offhand, PlayerStamina? stamina, bool free)
    {
        if (State != GuardState.Lowered) return false;
        Profile = profile;
        Offhand = offhand;
        _raised = 0f;
        if (stamina?.TrySpend(CombatConfig.GuardRaiseCost, free) == false)
        {
            State = GuardState.Spent;
            return false;
        }
        State = GuardState.Raising;
        return true;
    }

    /// <summary>
    /// Advances a held guard by <paramref name="deltaTime"/>: a raise comes up once its item's raise time has passed. A
    /// raised guard whose item is no longer what guards (<paramref name="source"/>, from
    /// <see cref="GuardRules.SourceOf"/>: the item swapped away or dropped) is spent.
    /// </summary>
    public void Update(float deltaTime, GuardProfile? source)
    {
        if (!IsRaised) return;
        if (!ReferenceEquals(source, Profile))
        {
            State = GuardState.Spent;
            return;
        }
        _raised += Math.Max(0f, deltaTime);
        if (State == GuardState.Raising && _raised >= Profile!.RaiseSeconds)
            State = GuardState.Up;
    }

    /// <summary>The button came up (or something took the input away): the guard drops, ready to be raised again.</summary>
    public void Lower()
    {
        State = GuardState.Lowered;
        Profile = null;
        _raised = 0f;
    }

    /// <summary>
    /// A blow reached the player: blocks it when the guard is up, its item can turn a <paramref name="kind"/> blow, the
    /// blow (pushing along <paramref name="awayHorizontal"/>) comes from the front of a player facing
    /// <paramref name="yawDegrees"/>, and <paramref name="stamina"/> pays the item's block cost (free when
    /// <paramref name="free"/> or with no pool: a server, which leaves the cost to its client). The guard stays up after
    /// a block the pool covered; a pool too short for the cost pays what it has, blocks this one blow and breaks the
    /// guard, and an empty pool blocks nothing. Returns whether the blow was blocked.
    /// </summary>
    public bool TryBlock(HitKind kind, Vector3 awayHorizontal, float yawDegrees, PlayerStamina? stamina, bool free)
    {
        if (State != GuardState.Up || Profile is not { } profile) return false;
        if (!GuardRules.Turns(profile, kind) || !GuardRules.FromFront(yawDegrees, awayHorizontal)) return false;
        if (stamina?.TrySpend(profile.StaminaPerBlock, free) == false)
        {
            State = GuardState.Spent;
            if (stamina.Current <= 0f) return false;
            stamina.Drain(profile.StaminaPerBlock);
        }
        Blocks++;
        return true;
    }

    /// <summary>
    /// A client mirrors a block its server judged: the block is counted and the client's own pool pays the item's block
    /// cost, as much of it as is left (the server cannot see the pool); a pool it empties breaks the guard.
    /// </summary>
    public void MirrorBlock(PlayerStamina? stamina)
    {
        if (Profile is { } profile) stamina?.Drain(profile.StaminaPerBlock);
        if (stamina is { Current: <= 0f }) State = GuardState.Spent;
        Blocks++;
    }

    /// <summary>Whether the guard is raised and <paramref name="stamina"/> has anything left to pay a block with: what
    /// a client reports as guarding, so its server (which cannot see the pool) never blocks a blow on an empty pool.</summary>
    public bool RaisedAndAffordable(PlayerStamina? stamina, bool free) =>
        IsRaised && Profile != null && (free || stamina == null || stamina.Current > 0f);
}
