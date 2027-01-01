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

    /// <summary>How much of a full charge the cast was released at, 0..1; 0 for a tap and for a held form. The
    /// reading already carries what the charge added.</summary>
    public float Charge { get; init; }

    /// <summary>What this delivery's damage is multiplied by: 1 for the cast itself, a share for what a trait sent
    /// on from it (a splinter, a patch's tick).</summary>
    public float PowerScale { get; init; } = 1f;

    /// <summary>Whether a trait sent this delivery on from another one (a jump, a splinter, a patch, a cloud, a bolt
    /// from the sky). A trait that sends deliveries on does nothing for one of these, so nothing feeds itself.</summary>
    public bool Secondary { get; init; }

    /// <summary>This cast as a trait sends it on: from <paramref name="origin"/> along <paramref name="direction"/>,
    /// at <paramref name="powerScale"/> of its damage, <see cref="Secondary"/>.</summary>
    public FormCast SentOn(Vector3 origin, Vector3 direction, float powerScale) =>
        Copy(origin, direction, origin + direction * Reading.Reach, false, PowerScale * powerScale, true);

    /// <summary>The same cast leaving its origin along <paramref name="direction"/> instead: a form that aims by a
    /// rule of its own (<see cref="Forms.FormSight"/>).</summary>
    public FormCast Turned(Vector3 direction) => Copy(Origin, direction, Target, FromTip, PowerScale, Secondary);

    private FormCast Copy(Vector3 origin, Vector3 direction, Vector3 target, bool fromTip, float powerScale,
        bool secondary) => new()
    {
        Caster = Caster,
        Reading = Reading,
        Traits = Traits,
        World = World,
        Origin = origin,
        Direction = direction,
        Target = target,
        FromTip = fromTip,
        Continuing = Continuing,
        Seconds = Seconds,
        Charge = Charge,
        PowerScale = powerScale,
        Secondary = secondary,
        Echo = Echo,
        Meals = Meals,
    };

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
        Charge = Charge,
        Echo = true,
    };

    /// <summary>The spell's sRGB color (<see cref="SpellLook.ColorOf"/>).</summary>
    public Vector3 ColorSrgb => SpellLook.ColorOf(Reading);

    /// <summary>The spell's sprite (<see cref="SpellLook.SpriteOf(SpellReading)"/>).</summary>
    public byte Sprite => SpellLook.SpriteOf(Reading);

    /// <summary>The damage this delivery deals a mob it hits: the reading's power for a form cast once, a tick's
    /// share of <see cref="CircleCastConfig.HeldDamagePerPower"/> a second for a held one.</summary>
    public float Damage =>
        PowerScale * (Reading.Held ? Reading.Power * CircleCastConfig.HeldDamagePerPower * Seconds : Reading.Power);
}
