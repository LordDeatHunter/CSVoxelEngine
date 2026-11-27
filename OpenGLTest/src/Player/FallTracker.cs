using System;

namespace VoxelEngine.Player;

/// <summary>
/// The fall-damage rule, GL-free: tracks the highest feet position since the body last
/// stood on ground and bills the drop through <see cref="PlayerHealth.FallDamage"/> when it
/// lands. Fed one observation per tick by its owner (<see cref="World"/> once a frame for
/// the local player), from explicit feet heights and body flags, so it never reads a camera.
/// A step of more than <c>maxStepBlocks</c> between two observations is a teleport (spawn
/// settle, scripts, a respawn), never a fall; flight and a body held by a cobweb forget the fall; landing in water or
/// in creative is free, and so is a fall during which the body was fall immune at any point (the
/// featherfall a battle tower's collapse grants, see <see cref="Status.StatusEffectSet.FallImmune"/>).
/// </summary>
public sealed class FallTracker
{
    /// <summary>
    /// Singleplayer's teleport guard: the largest feet step between two 60 Hz frames that
    /// still counts as motion rather than a teleport.
    /// </summary>
    public const float DefaultMaxStepBlocks = 4f;

    private float _fallPeakFeet;
    private float _prevFeet;
    private bool _wasGrounded = true;
    private bool _hasFallState;
    // Whether the body was fall immune at any observation of the current fall (see Observe's fallImmune)
    private bool _fallImmune;

    /// <summary>
    /// The drop in blocks the latest <see cref="Observe"/> landed (grounded after airborne), whether
    /// or not it billed damage (water, creative), or 0 when that observation landed nothing. The
    /// landing dust reads it; a teleport, flight or a reset never lands.
    /// </summary>
    public float LandedDrop { get; private set; }

    /// <summary>
    /// Feeds one observation and returns the fall damage it lands, 0 when nothing lands.
    /// The first observation only seeds the state. A landing (grounded after airborne) bills
    /// the drop from the peak feet height unless <paramref name="creative"/>,
    /// <paramref name="inWater"/> or <paramref name="cushioned"/> (a bounce block caught it,
    /// which springs the body back up, or a soft-landing block;
    /// <see cref="PlayerBodyProbe.LandingCushioned"/>) or unless any observation of the fall, the landing's
    /// included, was <paramref name="fallImmune"/> (a featherfall effect, so a fall that began under it is free even
    /// when the effect ran out on the way down); <paramref name="flying"/>, <paramref name="caught"/> (a block holding the
    /// fall, <see cref="PlayerBodyProbe.FallCap"/>) and a step larger than <paramref name="maxStepBlocks"/> reset the peak
    /// to the current feet.
    /// </summary>
    public int Observe(float feet, bool grounded, bool flying, bool inWater, bool creative, float maxStepBlocks,
        bool cushioned = false, bool fallImmune = false, bool caught = false)
    {
        var damage = 0;
        LandedDrop = 0f;
        if (!_hasFallState)
        {
            _fallPeakFeet = feet;
            _prevFeet = feet;
            _wasGrounded = grounded;
            _hasFallState = true;
        }

        if (MathF.Abs(feet - _prevFeet) > maxStepBlocks)
        {
            _fallPeakFeet = feet;
            _wasGrounded = grounded;
            _fallImmune = false;
        }
        else if (flying || caught)
        {
            _fallPeakFeet = feet;
            _wasGrounded = grounded;
            _fallImmune = false;
        }
        else if (!grounded)
        {
            if (_wasGrounded)
                _fallPeakFeet = MathF.Max(_fallPeakFeet, _prevFeet);
            _fallPeakFeet = MathF.Max(_fallPeakFeet, feet);
            _wasGrounded = false;
            _fallImmune |= fallImmune;
        }
        else if (!_wasGrounded)
        {
            var drop = _fallPeakFeet - feet;
            LandedDrop = MathF.Max(0f, drop);
            if (!creative && !inWater && !cushioned && !fallImmune && !_fallImmune)
                damage = PlayerHealth.FallDamage(drop);
            _fallPeakFeet = feet;
            _wasGrounded = true;
            _fallImmune = false;
        }
        else
        {
            _fallPeakFeet = feet;
        }
        _prevFeet = feet;
        return damage;
    }

    /// <summary>
    /// Restarts the tracking at <paramref name="feet"/> (a respawn or a server teleport), so
    /// the drop the body had built up before it is forgotten.
    /// </summary>
    public void Reset(float feet, bool grounded)
    {
        _fallPeakFeet = feet;
        _prevFeet = feet;
        _wasGrounded = grounded;
        _hasFallState = true;
        _fallImmune = false;
        LandedDrop = 0f;
    }
}
