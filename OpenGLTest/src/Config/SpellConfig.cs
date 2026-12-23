using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// Spell recipe rules beside <see cref="ManaConfig"/>: when a recipe's summed complexity starts to risk a
/// fizzle, and how fast that risk grows. The part costs themselves come from the part JSON
/// (<c>assets/data/spell/&lt;kind&gt;/&lt;name&gt;.json</c>). The values are first guesses.
/// </summary>
public static class SpellConfig
{
    /// <summary>The most stages a spell design may hold, whatever the staff: the cast stage plus its nested payloads.</summary>
    public const int MaxStages = 3;

    /// <summary>
    /// How often a channeled spell is delivered while the cast is held, in seconds. Matches the pace a held
    /// right button repeats its use at, so a held channel never skips a tick.
    /// </summary>
    public const float ChannelTickSeconds = 0.2f;

    /// <summary>
    /// The share of <see cref="ChannelTickSeconds"/> two deliveries of a channel must be apart: a little under
    /// the tick, which the held button repeats on, so frame timing never costs a tick.
    /// </summary>
    public const float ChannelPaceShare = 0.9f;

    /// <summary>The share of a cast's direct damage one delivery of a channeled spell deals.</summary>
    public const float ChannelDamageShare = 0.35f;

    /// <summary>
    /// How long after its last delivery a channel still counts as held, in seconds: a delivery within it
    /// continues the channel (no new fizzle roll, cast sound or gesture) rather than starting one.
    /// </summary>
    public const float ChannelLapseSeconds = 0.5f;

    /// <summary>The least time between two spell impact sounds, in seconds: a volley or a held beam sounds once per gap.</summary>
    public const float ImpactSoundGapSeconds = 0.3f;

    /// <summary>The most reagent sockets a staff may offer per stage.</summary>
    public const int MaxReagentSockets = 4;

    /// <summary>What each payload stage's cost is multiplied by once more per depth, so nesting is never free.</summary>
    public const float StageCostFactor = 1.25f;

    /// <summary>The complexity every payload stage adds on top of its parts'.</summary>
    public const float StageComplexity = 1f;

    /// <summary>The most mob hits one cast may land across all of its stages, bursts and chains: the per-cast simulation budget.</summary>
    public const int MaxHitsPerCast = 24;

    /// <summary>The share of a stage's direct damage a burst or a chain jump deals.</summary>
    public const float SecondaryDamageShare = 0.6f;

    /// <summary>How far, in blocks, a payload bolt or beam looks for a mob to aim at from where its stage landed.</summary>
    public const float PayloadSeekBlocks = 10f;

    /// <summary>How far, in blocks, a payload stage starts off the face its stage landed on.</summary>
    public const float PayloadLiftBlocks = 0.4f;

    /// <summary>The most cells out from its center an aura or a burst converts blocks (ignite, freeze, thaw).</summary>
    public const int AreaImpactReachBlocks = 2;

    /// <summary>Sparks per block along a beam or a chain jump (cosmetic).</summary>
    public const float LineSparksPerBlock = 3f;

    /// <summary>Sparks on the rim of an aura or a burst, per block of radius (cosmetic).</summary>
    public const float RingSparksPerBlock = 10f;

    /// <summary>The summed part complexity a recipe may reach before it can fizzle at all.</summary>
    public const float FizzleFreeComplexity = 3f;

    /// <summary>The fizzle chance added per unit of complexity past <see cref="FizzleFreeComplexity"/>.</summary>
    public const float FizzleChancePerComplexity = 0.05f;

    /// <summary>The highest fizzle chance any recipe reaches, however complex.</summary>
    public const float FizzleMaxChance = 0.75f;

    /// <summary>The share of the caster's max health a fizzle backfires for before it is scaled by the recipe's fizzle chance (a first guess).</summary>
    public const float BackfireShare = 0.3f;

    /// <summary>The phrase after the caster's name in the death line of a backfire.</summary>
    public const string BackfireDeathMessage = "was killed by their own spell";

    /// <summary>The most spell slots a staff's JSON may declare (a first guess).</summary>
    public const int StaffMaxSlots = 8;

    /// <summary>
    /// The shortest gap in seconds between two casts by one caster, locally and on the server
    /// (<see cref="VoxelEngine.Magic.CastPacing"/>; a first guess).
    /// </summary>
    public const float CastCooldownSeconds = 0.5f;

    /// <summary>How fast a spell bolt flies, in blocks per second (it flies straight, with no gravity).</summary>
    public const float ProjectileSpeed = 24f;

    /// <summary>How far a spell bolt flies before it is spent, in blocks, before the recipe's range factor.</summary>
    public const float ProjectileRangeBlocks = 24f;

    /// <summary>Half the edge of a spell bolt's collision box, in blocks.</summary>
    public const float ProjectileHalfExtent = 0.15f;

    /// <summary>
    /// The longest sub-step a bolt moves in one go, in blocks, so a slow frame never carries it past a
    /// one-cell fluid layer or a thin mob.
    /// </summary>
    public const float ProjectileMaxStepBlocks = 0.25f;

    /// <summary>The most spell bolts one world keeps in flight; a new one past it replaces the oldest.</summary>
    public const int MaxLiveProjectiles = 64;

    /// <summary>How far in front of the caster's eye a bolt starts, in blocks.</summary>
    public const float ProjectileLaunchOffsetBlocks = 0.6f;

    /// <summary>
    /// How close to its target a spell flown from the staff's tip must get before a cell may stop it without the way
    /// counting as shut (<see cref="Magic.Tip.SpellAim"/>): the target lies on a cell's face, so the last stretch
    /// always touches one.
    /// </summary>
    public const float AimLandingSlackBlocks = 0.5f;

    // --- A beam's laser (Magic/Beams: SpellBeams, SpellBeamRibbon, SpellBeamRenderer, spell-beam-fragment.glsl). A
    // beam that is delivered once (a payload stage's) flashes: it holds BeamHoldSeconds and fades out by
    // BeamLifeSeconds. The ribbon is BeamHalfWidth to either side, its white core BeamCoreWidth of that, and its
    // outer layer is cut in BeamTexelsPerBlock steps along it. ---
    public const float BeamHoldSeconds = 0.12f;
    public const float BeamLifeSeconds = BeamHoldSeconds + 0.15f;
    public const float BeamHalfWidthBlocks = 0.16f;
    public const float BeamCoreWidth = 0.24f;
    public const float BeamTexelsPerBlock = 16f;

    // --- A held channel's laser (Magic/Channels/ChannelBeams): one beam per caster, followed every frame. It swells in
    // over ChannelRiseSeconds and thins out over ChannelTailSeconds once the channel ends; its far end trails the aim
    // by ChannelFollowSeconds, so a whipped cursor bends it for a moment instead of snapping it; it is
    // ChannelWidthScale as wide as a flashed beam. Where it lands it sheds a spark every ChannelContactSparkSeconds. ---
    public const float ChannelRiseSeconds = 0.08f;
    public const float ChannelTailSeconds = 0.2f;
    public const float ChannelFollowSeconds = 0.04f;
    public const float ChannelWidthScale = 1.35f;
    public const float ChannelContactSparkSeconds = 0.07f;

    // --- The flares a staff shows (Magic/Beams/SpellFlare, spell-flare-fragment.glsl), radii in blocks: the small
    // glow at the tip of a staff with a spell ready (TipReady*), growing to TipCast* through the cast gesture; the
    // flare a held channel leaves the tip through and the one where it lands. Each is drawn FlareNudgeBlocks toward
    // the camera, in front of the staff's head or the surface it sits on. ---
    public const float TipReadyRadiusBlocks = 0.1f;
    public const float TipReadyAlpha = 0.5f;
    public const float TipCastRadiusBlocks = 0.2f;
    public const float ChannelTipRadiusBlocks = 0.24f;
    public const float ChannelContactRadiusBlocks = 0.42f;
    public const float FlareNudgeBlocks = 0.1f;

    /// <summary>
    /// The most a beam's half width or a flare's radius may be, as a share of its distance from the camera: a staff in
    /// the first-person hand is a third of a block from the eye, where a size in blocks would fill the view.
    /// </summary>
    public const float NearSizeShare = 0.075f;

    /// <summary>The direct damage a bolt deals a mob before the recipe's damage factor.</summary>
    public const float BaseDamage = 4f;

    /// <summary>The cube radius, in cells, of the block conversions an impact makes around the cell it lands on.</summary>
    public const int ImpactReachBlocks = 1;

    /// <summary>Seconds between two trail sparks of a flying bolt (cosmetic).</summary>
    public const float BoltSparkSeconds = 0.03f;

    /// <summary>Sparks a flying bolt leaves per trail puff (cosmetic).</summary>
    public const int BoltSparkCount = 2;

    /// <summary>Launch speed of a bolt's trail sparks, in blocks per second (cosmetic).</summary>
    public const float BoltSparkSpeed = 0.6f;

    /// <summary>Edge of a bolt's spark cubes, in blocks (cosmetic).</summary>
    public const float BoltSparkSize = 0.06f;

    /// <summary>Sparks a bolt bursts into where it lands (cosmetic).</summary>
    public const int ImpactSparkCount = 10;

    /// <summary>Launch speed of a bolt's impact sparks, in blocks per second (cosmetic).</summary>
    public const float ImpactSparkSpeed = 2.5f;

    /// <summary>The sRGB spark color of an element whose status effect has no tint (or that applies none).</summary>
    public static readonly Vector3 BoltDefaultColor = new(0.8f, 0.7f, 1.0f);

    /// <summary>Sparks that burst at the staff when a cast leaves it (cosmetic).</summary>
    public const int CastBurstSparkCount = 8;

    /// <summary>Launch speed of the cast burst's sparks, in blocks per second (cosmetic).</summary>
    public const float CastBurstSparkSpeed = 1.6f;

    /// <summary>The sRGB color of the cast burst when the cast fizzles (cosmetic).</summary>
    public static readonly Vector3 FizzleSparkColor = new(0.55f, 0.55f, 0.55f);

    /// <summary>The view's brief pinch on a cast, in degrees as <c>Camera.PunchFov</c> takes them (negative narrows;
    /// gentler than a light punch's -0.8, cosmetic).</summary>
    public const float CastFovKickDegrees = -0.5f;
}
