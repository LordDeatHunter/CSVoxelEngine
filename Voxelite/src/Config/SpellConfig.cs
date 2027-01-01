namespace VoxelEngine.Config;

/// <summary>
/// How casts are paced and aimed, and how spells are drawn, beside <see cref="ManaConfig"/>; what the circles' forms and
/// traits do is in <c>CircleCastConfig</c> and its siblings. The values are first guesses.
/// </summary>
public static class SpellConfig
{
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

    /// <summary>
    /// How long after its last delivery a channel still counts as held, in seconds: a delivery within it
    /// continues the channel (no new cast sound or gesture) rather than starting one.
    /// </summary>
    public const float ChannelLapseSeconds = 0.5f;

    /// <summary>The least time between two spell impact sounds, in seconds: a volley or a held beam sounds once per gap.</summary>
    public const float ImpactSoundGapSeconds = 0.3f;

    /// <summary>Sparks per block along a beam or a chain jump (cosmetic).</summary>
    public const float LineSparksPerBlock = 3f;

    /// <summary>Sparks on the rim of an aura or a burst, per block of radius (cosmetic).</summary>
    public const float RingSparksPerBlock = 10f;

    /// <summary>The most spell slots a staff's JSON may declare (a first guess).</summary>
    public const int StaffMaxSlots = 8;

    /// <summary>
    /// The shortest gap in seconds between two casts by one caster, locally and on the server
    /// (<see cref="VoxelEngine.Magic.CastPacing"/>; a first guess).
    /// </summary>
    public const float CastCooldownSeconds = 0.5f;

    /// <summary>How fast a spell bolt flies, in blocks per second (it flies straight, with no gravity).</summary>
    public const float ProjectileSpeed = 24f;

    /// <summary>Half the edge of a spell bolt's collision box, in blocks.</summary>
    public const float ProjectileHalfExtent = 0.15f;

    /// <summary>
    /// The longest sub-step a bolt moves in one go, in blocks, so a slow frame never carries it past a
    /// one-cell fluid layer or a thin mob.
    /// </summary>
    public const float ProjectileMaxStepBlocks = 0.25f;

    /// <summary>How far in front of the caster's eye a bolt starts, in blocks.</summary>
    public const float ProjectileLaunchOffsetBlocks = 0.6f;

    /// <summary>
    /// How close to its target a spell flown from the staff's tip must get before a cell may stop it without the way
    /// counting as shut (<see cref="Magic.Tip.SpellAim"/>): the target lies on a cell's face, so the last stretch
    /// always touches one.
    /// </summary>
    public const float AimLandingSlackBlocks = 0.5f;

    // --- A beam's laser (Magic/Beams: SpellBeams, SpellBeamRibbon, SpellBeamRenderer, spell-beam-fragment.glsl). A
    // beam that is delivered once (an echo's) flashes: it holds BeamHoldSeconds and fades out by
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

    /// <summary>The cube radius, in cells, of the block conversions an impact makes around the cell it lands on.</summary>
    public const int ImpactReachBlocks = 1;

    /// <summary>Launch speed of a bolt's trail sparks, in blocks per second (cosmetic).</summary>
    public const float BoltSparkSpeed = 0.6f;

    /// <summary>Edge of a bolt's spark cubes, in blocks (cosmetic).</summary>
    public const float BoltSparkSize = 0.06f;

    /// <summary>Sparks a bolt bursts into where it lands (cosmetic).</summary>
    public const int ImpactSparkCount = 10;

    /// <summary>Launch speed of a bolt's impact sparks, in blocks per second (cosmetic).</summary>
    public const float ImpactSparkSpeed = 2.5f;

    /// <summary>Sparks that burst at the staff when a cast leaves it (cosmetic).</summary>
    public const int CastBurstSparkCount = 8;

    /// <summary>Launch speed of the cast burst's sparks, in blocks per second (cosmetic).</summary>
    public const float CastBurstSparkSpeed = 1.6f;

    /// <summary>The view's brief pinch on a cast, in degrees as <c>Camera.PunchFov</c> takes them (negative narrows;
    /// gentler than a light punch's -0.8, cosmetic).</summary>
    public const float CastFovKickDegrees = -0.5f;
}
