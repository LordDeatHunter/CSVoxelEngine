using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// Everything a form needs to deliver one cast (or one tick of a held one): who cast what, where it leaves the staff
/// and toward what, the traits to apply and the world to act on. A <see cref="SpellBody"/> the form launches keeps it
/// for its whole flight.
/// </summary>
internal sealed class FormCast
{
    /// <summary>Who cast it.</summary>
    public required PlayerContext Caster { get; init; }

    /// <summary>What the circle compiled to: the form's numbers after the ring's traits scaled them.</summary>
    public required SpellReading Reading { get; init; }

    /// <summary>The spell's traits, bound to what they do.</summary>
    public required SpellTraits Traits { get; init; }

    /// <summary>The world the cast acts on.</summary>
    public required FormWorld World { get; init; }

    /// <summary>Where the spell leaves: the staff's tip, else just ahead of the eye (<see cref="Tip.SpellAim"/>).</summary>
    public required Vector3 Origin { get; init; }

    /// <summary>The unit direction from <see cref="Origin"/> to <see cref="Target"/>.</summary>
    public required Vector3 Direction { get; init; }

    /// <summary>What the crosshair points at, at most the form's reach away.</summary>
    public required Vector3 Target { get; init; }

    /// <summary>Whether it leaves the staff's tip rather than the eye.</summary>
    public bool FromTip { get; init; }

    /// <summary>Whether this is a further tick of a held form.</summary>
    public bool Continuing { get; init; }

    /// <summary>The seconds this delivery stands for: a held form's tick, 0 for a form cast once.</summary>
    public float Seconds { get; init; }

    /// <summary>Whether this is a repeat of an earlier delivery (the <c>repeat</c> trait's echo): it is not repeated
    /// again, costs nothing and discovers nothing.</summary>
    public bool Echo { get; init; }

    /// <summary>How many mobs and plants this cast has eaten so far (a maw's meals, a devouring spell's), on the
    /// authoritative side: its hits grow with them (<see cref="FormTuning.Hunger"/>).</summary>
    public int Meals { get; set; }

    /// <summary>A copy of this delivery as its echo: the same spot, aim, spell and traits, a fresh appetite, and
    /// <paramref name="seconds"/> standing in for a held form's tick.</summary>
    public FormCast AsEcho(float seconds) => new()
    {
        Caster = Caster,
        Reading = Reading,
        Traits = Traits,
        World = World,
        Origin = Origin,
        Direction = Direction,
        Target = Target,
        FromTip = FromTip,
        Continuing = Continuing,
        Seconds = Reading.Held ? seconds : 0f,
        Echo = true,
    };

    /// <summary>The spell's sRGB color (<see cref="SpellLook.ColorOf"/>).</summary>
    public Vector3 ColorSrgb => SpellLook.ColorOf(Reading);

    /// <summary>The spell's sprite (<see cref="SpellLook.SpriteOf(SpellReading)"/>).</summary>
    public byte Sprite => SpellLook.SpriteOf(Reading);

    /// <summary>The damage this delivery deals a mob it hits: the reading's power for a form cast once, a tick's
    /// share of <see cref="CircleCastConfig.HeldDamagePerPower"/> a second for a held one.</summary>
    public float Damage => Reading.Held ? Reading.Power * CircleCastConfig.HeldDamagePerPower * Seconds : Reading.Power;
}
