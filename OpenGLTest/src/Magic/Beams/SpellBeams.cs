using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Magic.Beams;

/// <summary>One beam's laser on screen: from the caster's hand to where it lands, in its element's color and glow.</summary>
public sealed class SpellBeam
{
    /// <summary>The caster's eye it was cast from (what a channel's next tick is matched by).</summary>
    public Vector3 Eye { get; internal set; }

    /// <summary>Where the laser starts: the staff in the caster's hand (<see cref="SpellBeams.HandPoint"/>).</summary>
    public Vector3 From { get; internal set; }

    /// <summary>Where it lands.</summary>
    public Vector3 To { get; internal set; }

    /// <summary>Its sRGB color.</summary>
    public Vector3 ColorSrgb { get; internal set; }

    /// <summary>The element's glow, 0..1: the share of its light the bloom blurs.</summary>
    public float Glow { get; internal set; }

    /// <summary>Seconds since it was cast or last continued.</summary>
    public float Age { get; internal set; }
}

/// <summary>
/// The beams on screen (GL-free, main thread): every <see cref="SpellFxKind.Beam"/> a world draws becomes a laser that
/// holds for <see cref="SpellConfig.BeamHoldSeconds"/> and fades out by <see cref="SpellConfig.BeamLifeSeconds"/>. A
/// held channel delivers a beam every tick, a little sooner than that, so each delivery from the same eye continues
/// the laser already there instead of stacking a second one; a released channel's laser fades away.
/// <see cref="SpellBeamRibbon"/> builds the drawn ribbon.
/// </summary>
public sealed class SpellBeams
{
    /// <summary>The most beams on screen at once; past it the oldest is dropped.</summary>
    public const int MaxBeams = 32;

    private readonly List<SpellBeam> _active = [];

    /// <summary>The beams on screen, oldest first.</summary>
    public IReadOnlyList<SpellBeam> Active => _active;

    /// <summary>A beam cast from the eye at <paramref name="eye"/> landing at <paramref name="to"/>: continues the laser of
    /// the same eye if one is on screen, else starts one.</summary>
    public void Add(Vector3 eye, Vector3 to, Vector3 colorSrgb, float glow)
    {
        var beam = Continuing(eye);
        if (beam == null)
        {
            if (_active.Count >= MaxBeams) _active.RemoveAt(0);
            beam = new SpellBeam();
            _active.Add(beam);
        }
        beam.Eye = eye;
        beam.From = HandPoint(eye, to - eye);
        beam.To = to;
        beam.ColorSrgb = colorSrgb;
        beam.Glow = glow;
        beam.Age = 0f;
    }

    /// <summary>Ages every beam and drops those past their life.</summary>
    public void Update(float deltaTime)
    {
        foreach (var beam in _active)
            beam.Age += deltaTime;
        _active.RemoveAll(static b => b.Age >= SpellConfig.BeamLifeSeconds);
    }

    /// <summary>How opaque a beam of <paramref name="age"/> seconds is: whole while it holds, then fading to 0 at the
    /// end of its life.</summary>
    public static float Alpha(float age) =>
        age <= SpellConfig.BeamHoldSeconds
            ? 1f
            : MathUtils.Clamp01(1f - (age - SpellConfig.BeamHoldSeconds)
                / (SpellConfig.BeamLifeSeconds - SpellConfig.BeamHoldSeconds));

    /// <summary>Where a laser cast from <paramref name="eye"/> along <paramref name="direction"/> leaves the staff: a little
    /// ahead of the eye, to the right and down, where the hand holds it (off the view axis, so a caster sees their own
    /// beam run out from the staff rather than as a dot under the crosshair).</summary>
    public static Vector3 HandPoint(Vector3 eye, Vector3 direction)
    {
        var aim = direction.LengthSquared() < 1e-8f ? -Vector3.UnitZ : Vector3.Normalize(direction);
        var right = Vector3.Cross(aim, Vector3.UnitY);
        right = right.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(right);
        var up = Vector3.Cross(right, aim);
        return eye + aim * SpellConfig.BeamHandForwardBlocks + right * SpellConfig.BeamHandRightBlocks
               - up * SpellConfig.BeamHandDownBlocks;
    }

    // The beam on screen cast from (about) the same eye, or null
    private SpellBeam? Continuing(Vector3 eye)
    {
        const float sameEye = SpellConfig.BeamContinueBlocks * SpellConfig.BeamContinueBlocks;
        foreach (var beam in _active)
            if (Vector3.DistanceSquared(beam.Eye, eye) <= sameEye)
                return beam;
        return null;
    }
}
