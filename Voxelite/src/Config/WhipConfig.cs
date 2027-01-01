namespace VoxelEngine.Config;

/// <summary>The whips' shared tuning (<see cref="VoxelEngine.Whips.WhipProfile"/> holds what each whip has of its own):
/// the attack's timing and damage, how the aim forgives, and how the lash is moved.</summary>
public static class WhipConfig
{
    /// <summary>Seconds of a hold in which the whip is only wound up, for a whip that names none: let go in them, it
    /// strikes nothing.</summary>
    public const float DefaultWindupSeconds = 1f;

    /// <summary>Seconds of a hold after which the lash is at its strongest and goes by itself, for a whip that names
    /// none.</summary>
    public const float DefaultFullSeconds = 2f;

    /// <summary>Seconds the lash takes to roll out, from the let-go to the crack, where the blow lands.</summary>
    public const float LashSeconds = 0.16f;

    /// <summary>Seconds after the crack before the whip can be wound up again.</summary>
    public const float RestSeconds = 0.24f;

    /// <summary>The share of its damage a lash let go the moment the wind-up ended deals; it grows evenly from here to all
    /// of it at the full hold, slower than the time does, so holding on is always the better damage a second.</summary>
    public const float EarlyDamageShare = 0.35f;

    /// <summary>How far past a body's edge the aim still finds it, in blocks.</summary>
    public const float AimMargin = 0.35f;

    /// <summary>How far under the aim the tip of a lash that met nothing is drawn, in blocks: it falls short of what stands
    /// out of its range.</summary>
    public const float MissSink = 0.9f;

    /// <summary>The shove of a lash against a punch's: a light tug.</summary>
    public const float ShoveShare = 0.4f;

    /// <summary>Seconds a connecting lash hangs in the air.</summary>
    public const float HitStopSeconds = 0.07f;

    /// <summary>The least and the most range a whip may have, in blocks.</summary>
    public const float MinRange = 2f, MaxRange = 12f;

    /// <summary>The most segments a whip may have.</summary>
    public const int MaxSegments = 64;

    // --- The lash as it is moved (WhipGuide, WhipChain) ---

    /// <summary>Seconds the lash takes to fall and be gathered into the hand after its crack.</summary>
    public const float GatherSeconds = 0.6f;

    /// <summary>Seconds the arm takes from the crack back to the carry.</summary>
    public const float ArmReturnSeconds = 0.5f;

    /// <summary>Seconds the arm takes from wherever it is into the pose of a new phase.</summary>
    public const float ArmBlendSeconds = 0.14f;

    /// <summary>The carried coil: how many loops, half their height and width in blocks, and the share of the lash left
    /// hanging loose.</summary>
    public const float CoilLoops = 3f, CoilHalfHeight = 0.23f, CoilHalfWidth = 0.12f, CoilTailShare = 0.2f;

    /// <summary>The coil as its holder sees it in first person, where the fist is below the view: half its height and width,
    /// how far down the handle from its upper end the loops hang and how far ahead of it and inward, in blocks.</summary>
    public const float NearCoilHalfHeight = 0.15f, NearCoilHalfWidth = 0.11f, NearCoilDrop = 0.05f, NearCoilAhead = 0.05f,
        NearCoilInward = 0.08f;

    /// <summary>How much smaller the last loop of a coil is than the first, and in first person, where the loops lie one
    /// inside the other.</summary>
    public const float CoilShrink = 0.16f, NearCoilShrink = 0.5f;

    /// <summary>How far down the loose tail of the coil hangs, in blocks.</summary>
    public const float CoilTailDrop = 0.62f;

    /// <summary>How much of the lash's length is out behind the shoulder as the wind-up starts and as it ends: the rest is
    /// still bunched up.</summary>
    public const float TrailStartShare = 0.38f, TrailShare = 0.6f;

    /// <summary>The share of the wind-up by which the tip follows the handle.</summary>
    public const float TrailLag = 0.34f;

    /// <summary>The share of the lash that is bent over at once as it rolls out, and how far back the part beyond the bend
    /// still points, in radians.</summary>
    public const float RollWidth = 0.26f, RollBack = 2.9f;

    /// <summary>How quickly the handle's end of the lash and its tip follow where they are led, per second.</summary>
    public const float RootFollowRate = 45f, TipFollowRate = 13f;

    /// <summary>The share of the hand's own travel the whole lash is carried along with; it lags behind the rest.</summary>
    public const float CarriedShare = 0.85f;

    /// <summary>How far from the eye the lash is kept, so it never crosses the head or fills the view, and from the axis of
    /// the body, in blocks.</summary>
    public const float HeadClearance = 0.42f, BodyClearance = 0.34f;

    /// <summary>In first person a piece of the lash nearer than this narrows with the distance, down to a share.</summary>
    public const float FullWidthDistance = 1.1f, MinWidthShare = 0.3f;

    /// <summary>How loud the creak and the swish of the wind-up, the crack and the thud on a body are.</summary>
    public const float CreakVolume = 0.55f, SwishVolume = 0.6f, CrackVolume = 0.9f, ThudVolume = 0.95f;

    /// <summary>The share of the wind-up at which the lash swishes round.</summary>
    public const float SwishAt = 0.5f;
}
