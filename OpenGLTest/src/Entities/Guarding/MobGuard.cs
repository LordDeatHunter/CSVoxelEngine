using System;
using System.Numerics;

namespace VoxelEngine.Entities.Guarding;

/// <summary>
/// A mob's guard (a shield, crossed arms), GL-free and shared by every kind that blocks (plans/COMBAT.md CB-7, CB-11).
/// It is meant to be read and beaten, never pixel-perfect: a threatened mob (a target close and facing it) only raises
/// its guard on a roll (<see cref="GuardTuning.RaiseChance"/>) after a visible reaction delay, never mid-swing, holds it
/// for a while and then must lower it for a cooldown, which is the opening. While up it turns a melee blow from its front
/// (<see cref="Receive"/>), which also ends the guard and may set up a counter-swing; a blow from the flank or behind, a
/// projectile or a spell lands; and a heavy blow smashes the guard and staggers the mob, open to every hit.
/// </summary>
public sealed class MobGuard(GuardTuning tuning)
{
    private float _timer;

    /// <summary>The tuning this guard runs on.</summary>
    public GuardTuning Tuning { get; } = tuning;

    /// <summary>Where the guard is.</summary>
    public MobGuardState State { get; private set; }

    /// <summary>Whether the guard is up: it turns frontal melee blows and the mob stands behind it.</summary>
    public bool IsUp => State == MobGuardState.Up;

    /// <summary>Whether a heavy blow broke the guard and the mob is still staggering: it neither moves nor attacks.</summary>
    public bool IsStaggered => State == MobGuardState.Staggered;

    /// <summary>Whether the last block set up a counter-swing the mob has not taken yet (<see cref="TakeCounter"/>).</summary>
    public bool CounterReady { get; private set; }

    /// <summary>
    /// Advances the guard by <paramref name="deltaTime"/>. <paramref name="threatened"/>: a target is inside
    /// <see cref="GuardTuning.Reach"/> and facing the mob; <paramref name="busy"/>: the mob is swinging, which never
    /// raises a guard and cancels a reaction. A champion raises it more often
    /// (<see cref="GuardTuning.ChampionRaiseBonus"/>). <paramref name="roll"/> gives uniform numbers in 0..1.
    /// </summary>
    public void Update(float deltaTime, bool threatened, bool busy, bool champion, Func<float> roll)
    {
        _timer -= Math.Max(0f, deltaTime);
        switch (State)
        {
            case MobGuardState.Down when threatened && !busy && _timer <= 0f:
                if (roll() < Tuning.RaiseChance + (champion ? Tuning.ChampionRaiseBonus : 0f))
                {
                    State = MobGuardState.Reacting;
                    _timer = Tuning.ReactionMinSeconds + roll() * (Tuning.ReactionMaxSeconds - Tuning.ReactionMinSeconds);
                }
                else
                {
                    // It chose to keep fighting: it will reconsider in a moment
                    _timer = Tuning.RecheckSeconds;
                }
                break;
            case MobGuardState.Reacting when busy || !threatened:
                State = MobGuardState.Down;
                _timer = Tuning.RecheckSeconds;
                break;
            case MobGuardState.Reacting when _timer <= 0f:
                State = MobGuardState.Up;
                _timer = Tuning.HoldSeconds;
                break;
            case MobGuardState.Up when _timer <= 0f || !threatened:
                Lower();
                break;
            case MobGuardState.Cooldown or MobGuardState.Staggered when _timer <= 0f:
                State = State == MobGuardState.Staggered ? MobGuardState.Cooldown : MobGuardState.Down;
                _timer = State == MobGuardState.Cooldown ? Tuning.CooldownSeconds : 0f;
                break;
        }
    }

    /// <summary>
    /// A blow of <paramref name="blow"/> from <paramref name="from"/> reached a mob at <paramref name="position"/> facing
    /// <paramref name="forward"/>: an up guard blocks a melee blow from its front (and lowers, maybe setting up a
    /// counter-swing on <paramref name="roll"/>) and breaks on a heavy one from its front (staggering the mob); anything
    /// else, or a guard that is not up, lets the blow land.
    /// </summary>
    public GuardOutcome Receive(MobBlow blow, Vector3 position, Vector3 forward, Vector3 from, Func<float> roll)
    {
        if (State != MobGuardState.Up || blow == MobBlow.Ranged) return GuardOutcome.None;
        if (!FromFront(position, forward, from, Tuning.HalfAngleDegrees)) return GuardOutcome.None;
        if (blow == MobBlow.Heavy)
        {
            State = MobGuardState.Staggered;
            _timer = Tuning.StaggerSeconds;
            CounterReady = false;
            return GuardOutcome.Broken;
        }
        Lower();
        CounterReady = roll() < Tuning.CounterChance;
        return GuardOutcome.Blocked;
    }

    /// <summary>Takes the counter-swing a block set up: true once, then false until the next block sets one up.</summary>
    public bool TakeCounter()
    {
        if (!CounterReady) return false;
        CounterReady = false;
        return true;
    }

    /// <summary>The guard state a server sends a client's mirror (bit 0 up, bit 1 staggered).</summary>
    public byte NetFlags => (byte)((IsUp ? 1 : 0) | (IsStaggered ? 2 : 0));

    /// <summary>Whether <paramref name="from"/> lies inside the cone <paramref name="halfAngleDegrees"/> either side of
    /// <paramref name="forward"/> from <paramref name="position"/>, on the ground plane. A blow from inside the body (no
    /// direction) counts as from the front.</summary>
    public static bool FromFront(Vector3 position, Vector3 forward, Vector3 from, float halfAngleDegrees)
    {
        var to = new Vector3(from.X - position.X, 0f, from.Z - position.Z);
        var facing = new Vector3(forward.X, 0f, forward.Z);
        if (to.LengthSquared() < 1e-6f || facing.LengthSquared() < 1e-6f) return true;
        return Vector3.Dot(Vector3.Normalize(to), Vector3.Normalize(facing))
               >= MathF.Cos(MathUtils.ToRadians(halfAngleDegrees));
    }

    // The guard comes down and cannot rise again until the cooldown has run out: the opening
    private void Lower()
    {
        State = MobGuardState.Cooldown;
        _timer = Tuning.CooldownSeconds;
    }
}
