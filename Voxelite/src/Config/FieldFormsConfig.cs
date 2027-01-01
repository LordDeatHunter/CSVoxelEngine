namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the field forms of the spell circles (<c>Magic/Arcana/Casting/Forms</c>): the void singularity, the time
/// bubble, the gravity slam, the mirror pane, the hunger maw, the echo pulse and the soul spirit, and the rules they
/// share (the grip big mobs resist). A form's base numbers are data
/// (<c>assets/data/arcana/aspects</c>); these are what the code multiplies them with. First guesses.
/// </summary>
public static class FieldFormsConfig
{
    // --- Shared ---

    /// <summary>The tallest body a spell may hold, lift, pull or throw, in blocks; a taller mob, a boss and a miniboss
    /// resist (<c>SpellGrip.Resists</c>).</summary>
    public const float GripMaxBodyHeight = 2.6f;

    /// <summary>The share of a pull or a throw a resisting mob still takes sideways.</summary>
    public const float ResistedShare = 0.15f;

    /// <summary>How far an arrow or an enemy spell is looked for around a point that returns them, beyond its radius.</summary>
    public const float ReturnSlackBlocks = 0.6f;

    /// <summary>How fast a returned arrow or enemy spell flies back, as a share of how fast it came.</summary>
    public const float ReturnSpeedShare = 1.1f;

    /// <summary>The longest a returned missile is followed for a mob it may hit on its way back, in seconds.</summary>
    public const float ReturnedTrackSeconds = 4f;

    // --- Singularity (void) ---

    /// <summary>How fast the point drifts from the staff to where it was aimed, blocks a second.</summary>
    public const float SingularitySpeed = 5f;

    /// <summary>How far around it the point pulls, per block of the reading's size.</summary>
    public const float SingularityPullPerSize = 1.5f;

    /// <summary>The pull's speed at the point's edge and at its heart, blocks a second (a held mob slides along it).</summary>
    public const float SingularityPullEdgeSpeed = 2.5f;
    public const float SingularityPullCoreSpeed = 7f;

    /// <summary>Seconds it holds where it stopped, per second of the reading's duration, before it collapses.</summary>
    public const float SingularityHoldPerDuration = 1f;

    /// <summary>How far its collapse hurts, per block of the reading's size.</summary>
    public const float SingularityCollapsePerSize = 0.9f;

    /// <summary>The drawn core's radius per block of the reading's size.</summary>
    public const float SingularityCorePerSize = 0.22f;

    /// <summary>With earth in the ring (a black hole): what its pull radius and speed are multiplied by, and how far
    /// from it the caster is drawn in too, per block of its pull radius.</summary>
    public const float BlackHoleScale = 1.5f;
    public const float BlackHoleCasterReachShare = 1.4f;

    /// <summary>The shove that draws a caster into its own black hole, blocks a second, and how often it is given.</summary>
    public const float BlackHoleCasterSpeed = 3.5f;
    public const float BlackHoleCasterGapSeconds = 0.25f;

    // --- Bubble (time) ---

    /// <summary>The dome's radius per block of the reading's size.</summary>
    public const float BubbleRadiusPerSize = 1f;

    /// <summary>What an arrow or an enemy spell inside the dome keeps of its speed, and what holds it up.</summary>
    public const float BubbleMissileShare = 0.12f;

    /// <summary>The status effect a mob inside the dome crawls under, and how long one breath of it lasts (refreshed
    /// while the mob stays inside).</summary>
    public const string BubbleEffect = "time_slowed";
    public const float BubbleEffectSeconds = 0.4f;

    /// <summary>How fast a seeking bubble drifts after the nearest mob, blocks a second.</summary>
    public const float BubbleSeekSpeed = 1.5f;

    // --- Slam (gravity) ---

    /// <summary>The ring's radius per block of the reading's size.</summary>
    public const float SlamRadiusPerSize = 1.1f;

    /// <summary>How far below the aimed point the ring looks for ground, in blocks.</summary>
    public const int SlamGroundSearchBlocks = 8;

    /// <summary>How high above the ring it still takes a mob, in blocks.</summary>
    public const float SlamHeightBlocks = 5f;

    /// <summary>Seconds of rise, the speed of it in blocks a second, and what each point of lift adds to the rise.</summary>
    public const float SlamRiseSeconds = 0.55f;
    public const float SlamRiseSpeed = 6f;
    public const float SlamRisePerLift = 0.25f;

    /// <summary>Seconds a lifted mob hangs, per second of the reading's duration.</summary>
    public const float SlamHangPerDuration = 0.3f;

    /// <summary>The throw down, blocks a second, before heavy scales it.</summary>
    public const float SlamThrowSpeed = 24f;

    /// <summary>Seconds the ring stays after the throw.</summary>
    public const float SlamAfterSeconds = 0.35f;

    /// <summary>How far from the aimed point a mob with stuck metal draws the ring to it, in blocks.</summary>
    public const float SlamMetalReach = 6f;

    // --- Pane (mirror) ---

    /// <summary>How far in front of the staff the pane stands, in blocks.</summary>
    public const float PaneDistance = 1.8f;

    /// <summary>The pane's half width per block of the reading's size, and its half height as a share of that.</summary>
    public const float PaneHalfWidthPerSize = 0.8f;
    public const float PaneHeightShare = 1.1f;

    /// <summary>How thick the pane counts as, in blocks, for what it returns and what bumps into it.</summary>
    public const float PaneThickness = 0.7f;

    /// <summary>How many things it returns before it breaks, and what each point of bounce adds.</summary>
    public const int PaneCracks = 3;
    public const int PaneCracksPerBounce = 1;

    /// <summary>The shove a mob that walks into the pane gets, blocks a second, and how often one mob is hit by it.</summary>
    public const float PaneShoveSpeed = 7f;
    public const float PaneHitGapSeconds = 0.8f;

    /// <summary>How fast a seeking pane walks forward, blocks a second.</summary>
    public const float PaneWalkSpeed = 1.6f;

    // --- Maw (hunger) ---

    /// <summary>The maw's speed while it hunts, and while it turns back on the caster, blocks a second.</summary>
    public const float MawSpeed = 8f;
    public const float MawReturnSpeed = 11f;

    /// <summary>How far it senses food, in blocks, and what each point of seek adds.</summary>
    public const float MawSenseBlocks = 6f;
    public const float MawSensePerSeek = 2f;

    /// <summary>How fast it turns toward food, radians a second.</summary>
    public const float MawTurnRate = 5f;

    /// <summary>Its radius per block of the reading's size, what each meal adds, and the most it grows to.</summary>
    public const float MawRadiusPerSize = 0.45f;
    public const float MawGrowthPerMeal = 0.12f;
    public const float MawMaxRadius = 1.4f;

    /// <summary>Seconds before the same mob can be bitten again.</summary>
    public const float MawBiteGapSeconds = 0.9f;

    /// <summary>The share of its damage a starved maw bites its caster for, and the longest it hunts the caster.</summary>
    public const float MawStarvedBiteShare = 0.5f;
    public const float MawReturnSeconds = 4f;

    // --- Pulse (echo) ---

    /// <summary>How fast the ring flies, blocks a second, and its radius as it leaves the staff.</summary>
    public const float PulseSpeed = 11f;
    public const float PulseStartRadius = 0.4f;

    /// <summary>The ring's radius at the end of its reach, per block of the reading's size.</summary>
    public const float PulseRadiusPerSize = 0.8f;

    /// <summary>How thick the ring counts as along its flight, in blocks.</summary>
    public const float PulseThickness = 0.9f;

    /// <summary>The shove a mob the ring passes gets along it, blocks a second.</summary>
    public const float PulseShoveSpeed = 8f;

    /// <summary>The most cells one ring may shatter in one step.</summary>
    public const int PulseShattersPerStep = 12;

    /// <summary>How sharply a seeking ring bends toward the nearest mob ahead, radians a second per point of seek.</summary>
    public const float PulseSeekTurn = 0.8f;

    // --- Spirit (soul) ---

    /// <summary>The spirit's cruise and dart speeds, blocks a second.</summary>
    public const float SpiritSpeed = 7f;
    public const float SpiritDartSpeed = 13f;

    /// <summary>Seconds it flies out before it starts to choose, and how often it looks for a target.</summary>
    public const float SpiritLaunchSeconds = 0.45f;
    public const float SpiritPickSeconds = 0.3f;

    /// <summary>Seconds between two of its strikes, and how far it bounces back after one, blocks a second.</summary>
    public const float SpiritStrikeGapSeconds = 0.9f;
    public const float SpiritRecoilSpeed = 6f;

    /// <summary>Where it hovers when it has nothing to strike: beside the caster's head, in blocks.</summary>
    public const float SpiritHoverSide = 1.1f;
    public const float SpiritHoverUp = 0.6f;

    /// <summary>The longest it takes to fly home once its time is over, in seconds.</summary>
    public const float SpiritReturnSeconds = 5f;

    /// <summary>The drawn spirit's radius per block of the reading's size.</summary>
    public const float SpiritRadiusPerSize = 0.5f;

    // --- How the shapes are drawn ---

    /// <summary>The motes spiraling into a singularity, and how many times its core radius they start out at.</summary>
    public const int SingularityMotes = 10;
    public const float SingularityMoteReach = 4.5f;

    /// <summary>How many glints make up a bubble's dome: per ring, and its rings above the ground ring.</summary>
    public const int BubbleGlintsPerRing = 14;
    public const int BubbleRings = 3;

    /// <summary>How many glyphs make up a slam's ring.</summary>
    public const int SlamGlyphs = 14;

    /// <summary>A pane's pieces across and up.</summary>
    public const int PanePiecesAcross = 3;

    /// <summary>How opaque a pane's pieces are drawn far off and right at the viewer's eye, and the distances between
    /// which it fades from one to the other (a pane cast close fills the first-person view otherwise).</summary>
    public const float PaneFarAlpha = 0.9f;
    public const float PaneNearAlpha = 0.4f;
    public const float PaneNearBlocks = 1.2f;
    public const float PaneFarBlocks = 4f;
    public const int PanePiecesUp = 3;

    /// <summary>How many segments trail a maw.</summary>
    public const int MawTail = 3;

    /// <summary>How many glints make up a pulse's hoop.</summary>
    public const int PulseGlints = 16;

    /// <summary>How many wisps trail a spirit.</summary>
    public const int SpiritWisps = 3;
}
