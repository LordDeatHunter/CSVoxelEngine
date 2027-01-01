using System;
using System.Numerics;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Entities;

/// <summary>
/// One body's contact clock: turns what it touches (<see cref="ContactTouch"/>) into pricks, the same way for the local
/// player, a server's player and a mob. A resting touch (a cactus) pricks once per interval while it lasts, and leaving it
/// clears the partial interval. A moving touch (thorns) pricks a body once it has moved <see cref="MoveStep"/> inside, then
/// no more until the interval has passed; standing still in thorns costs nothing. It compares positions rather than a
/// speed, so a player whose position only arrives with each network state is billed like the local one.
/// </summary>
public sealed class ContactTicker
{
    /// <summary>How far a body must move inside thorns, in blocks, before they prick it: past an idle body's jitter.</summary>
    public const float MoveStep = 0.1f;

    private float _resting;
    private float _cooldown;
    private Vector3? _movedFrom;

    /// <summary>
    /// Advances by <paramref name="deltaTime"/> with the body's feet at <paramref name="feet"/> and returns the damage due
    /// now (0 on most frames). <paramref name="carrier"/> is the block whose prick also applies an effect, null for none.
    /// </summary>
    public int Tick(float deltaTime, ContactTouch touch, Vector3 feet, out ContactProfile? carrier)
    {
        carrier = null;
        deltaTime = MathF.Max(0f, deltaTime);
        var damage = TickResting(deltaTime, touch.Resting, ref carrier);
        if (Pricks(deltaTime, touch.Moving, feet))
            damage += Prick(touch.Moving!, ref carrier);
        return damage;
    }

    private int TickResting(float deltaTime, ContactProfile? contact, ref ContactProfile? carrier)
    {
        if (contact == null)
        {
            _resting = 0f;
            return 0;
        }

        _resting += deltaTime;
        var damage = 0;
        while (_resting >= contact.Seconds)
        {
            _resting -= contact.Seconds;
            damage += Prick(contact, ref carrier);
        }
        return damage;
    }

    // Whether thorns prick now. The cooldown outlives leaving them, so stepping in and out never pricks faster
    private bool Pricks(float deltaTime, ContactProfile? thorns, Vector3 feet)
    {
        _cooldown = MathF.Max(0f, _cooldown - deltaTime);
        if (thorns == null)
        {
            _movedFrom = null;
            return false;
        }

        // Only what the body moves after the cooldown counts toward the next prick
        if (_movedFrom is not { } start || _cooldown > 0f)
        {
            _movedFrom = feet;
            return false;
        }

        if (Vector3.Distance(start, feet) < MoveStep) return false;
        _movedFrom = feet;
        _cooldown = thorns.Seconds;
        return true;
    }

    private static int Prick(ContactProfile contact, ref ContactProfile? carrier)
    {
        if (contact.Effect != null) carrier = contact;
        return contact.Damage;
    }
}
