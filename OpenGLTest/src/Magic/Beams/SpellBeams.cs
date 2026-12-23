using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Magic.Beams;

/// <summary>
/// The flashed beams on screen (GL-free, main thread): every <see cref="SpellFxKind.Beam"/> a world draws, a beam that
/// is delivered once (a payload stage's), becomes a laser that holds for <see cref="SpellConfig.BeamHoldSeconds"/> and
/// fades out by <see cref="SpellConfig.BeamLifeSeconds"/>. A held channel's laser is not here: it is one beam per
/// caster, followed every frame (<see cref="Channels.ChannelBeams"/>). <see cref="SpellBeamRibbon"/> builds the drawn
/// ribbon of both.
/// </summary>
public sealed class SpellBeams
{
    /// <summary>The most beams on screen at once; past it the oldest is dropped.</summary>
    public const int MaxBeams = 32;

    private readonly List<SpellBeam> _active = [];

    /// <summary>The beams on screen, oldest first.</summary>
    public IReadOnlyList<SpellBeam> Active => _active;

    /// <summary>Flashes a beam from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public void Add(Vector3 from, Vector3 to, Vector3 colorSrgb, float glow)
    {
        if (_active.Count >= MaxBeams) _active.RemoveAt(0);
        _active.Add(new SpellBeam { From = from, To = to, ColorSrgb = colorSrgb, Glow = glow });
    }

    /// <summary>Ages every beam and drops those past their life.</summary>
    public void Update(float deltaTime)
    {
        foreach (var beam in _active)
        {
            beam.Age += deltaTime;
            beam.Strength = Alpha(beam.Age);
        }
        _active.RemoveAll(static b => b.Age >= SpellConfig.BeamLifeSeconds);
    }

    /// <summary>How opaque a flashed beam of <paramref name="age"/> seconds is: whole while it holds, then fading to 0
    /// at the end of its life.</summary>
    public static float Alpha(float age) =>
        age <= SpellConfig.BeamHoldSeconds
            ? 1f
            : MathUtils.Clamp01(1f - (age - SpellConfig.BeamHoldSeconds)
                / (SpellConfig.BeamLifeSeconds - SpellConfig.BeamHoldSeconds));
}
