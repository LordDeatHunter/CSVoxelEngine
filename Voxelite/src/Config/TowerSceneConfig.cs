using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning of a battle tower's end (<see cref="Simulation.Tower.TowerDomeFalls"/>): once its king is dead the roof altar
/// gathers light, fires a beam into the forcefield dome, and the dome dissolves from the hit outward. While it goes the tower
/// begins to tremble and shed dust, which grows on past the scene until the collapse. Every time is in seconds of one clock,
/// which the authoritative side runs; the shader's side of the film counts from <see cref="HitSeconds"/>.
/// </summary>
public static class TowerSceneConfig
{
    // --- The three shots: from the ground outside, close over the parapet, and level with the dome ---
    public const float WideShotSeconds = 2.3f;
    public const float AltarShotSeconds = 2.8f;
    public const float DomeShotSeconds = 4.2f;

    /// <summary>The whole scene: the shots and the cut back to the viewers' own eyes.</summary>
    public const float ShowSeconds = WideShotSeconds + AltarShotSeconds + DomeShotSeconds + SceneConfig.CutSeconds;

    /// <summary>The end of the clock: the tower has trembled for a while after the scene, and the collapse begins. Not a block
    /// of it gives way before.</summary>
    public const float EndSeconds = ShowSeconds + MobConfig.TowerCollapseDelaySeconds;

    // --- What happens when ---
    /// <summary>The altar has gathered its light and fires.</summary>
    public const float FireSeconds = 3.3f;
    /// <summary>The beam reaches the dome.</summary>
    public const float HitSeconds = 3.45f;
    /// <summary>The first of the film gives way, at the hit.</summary>
    public const float DissolveFromSeconds = 4.4f;
    /// <summary>The last of it is gone.</summary>
    public const float DissolveToSeconds = 8.4f;
    /// <summary>The beam starts to thin out; it is spent when the dome is.</summary>
    public const float BeamFadeFromSeconds = 7.3f;
    /// <summary>The tower begins to tremble, in sight of the last shot; it goes on until <see cref="EndSeconds"/>.</summary>
    public const float TremorFromSeconds = 6.4f;

    /// <summary>How far below a tower's ground floor a player close by still counts as at the tower.</summary>
    public const float ViewerBelowBlocks = 24f;

    // --- Where the camera stands (TowerSceneShots): blocks out from the tower's outer edge, over the ground or over the
    // dome's base, and its field of view ---
    public const float WideFov = 70f;
    public const float AltarFov = 50f;
    public const float DomeFov = 56f;
    /// <summary>The bearings tried round the tower for a clear view.</summary>
    public const int ShotBearings = 24;
    /// <summary>The least angle between two shots' bearings, in degrees, so a cut reads as a new place.</summary>
    public const float ShotTurnDegrees = 60f;

    // --- The film once it is hit (ForcefieldDissolve and test-fragment.glsl) ---
    /// <summary>Blocks a second the light runs out over the dome.</summary>
    public const float RingSpeed = 15f;
    /// <summary>Blocks between two rings.</summary>
    public const float RingSpacing = 5.5f;
    /// <summary>Alpha a ring's crest adds.</summary>
    public const float RingAlpha = 0.42f;
    /// <summary>Alpha the lit film gains everywhere behind the first ring.</summary>
    public const float ChargeAlpha = 0.05f;
    /// <summary>Alpha its honeycomb gains there.</summary>
    public const float ChargeHexAlpha = 0.2f;
    /// <summary>How ragged the dissolving front is: the share of its way a patch may hold out or go early.</summary>
    public const float DissolveNoiseShare = 0.42f;
    /// <summary>How long before it goes a patch glows, as a share of the dissolve.</summary>
    public const float DissolveEdgeShare = 0.09f;
    /// <summary>sRGB color of the light in the film.</summary>
    public static readonly Vector3 LightColor = new(0.55f, 0.93f, 1f);
    /// <summary>Linear brightness of that light.</summary>
    public const float LightGlow = 1.6f;

    // --- The beam and the altar's light (TowerBeam, tower-beam-fragment.glsl) ---
    public const float BeamHalfWidthBlocks = 1.15f;
    public const float BeamTexelsPerBlock = 8f;
    /// <summary>How far the beam runs on into the sky once the dome is open over it, and how fast.</summary>
    public const float BeamSkyBlocks = 150f;
    public const float BeamSkySpeed = 190f;
    public const float AltarFlareRadiusBlocks = 4.6f;
    public const float HitFlareRadiusBlocks = 4.2f;
    /// <summary>Motes that fly in from round the tower while the altar gathers its light, how long each is under way and
    /// how far out they come from.</summary>
    public const int MoteCount = 90;
    public const float MoteFlightSeconds = 1.25f;
    public const float MoteNearBlocks = 13f;
    public const float MoteFarBlocks = 34f;
    public const float MoteRadiusBlocks = 0.34f;

    /// <summary>Sparks a second that drift off the dissolving front.</summary>
    public const float SparksPerSecond = 210f;

    /// <summary>The point lights at the altar and at the hit, against a torch's.</summary>
    public const float AltarLight = 2.4f;
    public const float HitLight = 2.8f;

    // --- The trembling tower (TowerTremor, TowerTremorEffects) ---
    /// <summary>How long the tremor takes to set in, the strength (0..1) it sets in at, and from there it grows to 1.</summary>
    public const float TremorRiseSeconds = 0.6f;
    public const float TremorStartStrength = 0.4f;
    /// <summary>How far the top of the tower sways at full strength; the foot stands still.</summary>
    public const float TremorSwayBlocks = 0.22f;
    /// <summary>The camera shake each pulse adds at full strength, within how many blocks of the tower it is felt whole and
    /// where it ends.</summary>
    public const float TremorShake = 0.4f;
    public const float TremorShakeNearBlocks = 6f;
    public const float TremorShakeRangeBlocks = 48f;
    public const float TremorPulseSeconds = 0.3f;
    /// <summary>Seconds between two rumbles, which overlap: a clip is longer.</summary>
    public const float TremorRumbleSeconds = 1.6f;
    /// <summary>Trickles of dust a second at full strength, for a camera within the range, the puffs in each and how far
    /// they lie apart down the wall, in blocks.</summary>
    public const float DustPerSecond = 130f;
    public const int DustTricklePuffs = 4;
    public const float DustTrickleSpacing = 0.55f;
    /// <summary>How far round the tower from the side a camera outside sees it from the dust falls, in radians either way.</summary>
    public const float DustSeenArc = 1.6f;
    /// <summary>The share of its daylight color dust keeps by night.</summary>
    public const float DustNightLight = 0.12f;
    public const float DustRangeBlocks = 140f;
    /// <summary>The share of the dust that comes off the roof's edge, and, for a camera on a floor inside, off the ceiling
    /// over it.</summary>
    public const float DustEdgeShare = 0.45f;
    public const float DustCeilingShare = 0.4f;
    /// <summary>The share of the puffs that crumble grit with them.</summary>
    public const float DustGritShare = 0.3f;
    public const float DustGritSize = 0.09f;
    public const float DustGritSpeed = 0.7f;
    /// <summary>How fast dust sinks and how fast it drifts off the wall, in blocks a second, how long it hangs, its size and
    /// how fast it spreads.</summary>
    public const float DustFall = 1.5f;
    public const float DustDrift = 0.8f;
    public const float DustLifetime = 2.2f;
    public const float DustSize = 0.7f;
    public const float DustGrow = 0.7f;

    /// <summary>How far off the show is still heard, and within how many blocks at full volume. The camera stands far
    /// outside a sound's usual range.</summary>
    public const float SoundRangeBlocks = 140f;
    public const float SoundFullBlocks = 60f;

    /// <summary>How far a client's own clock of the show may run from its server's before it is set right.</summary>
    public const float ClockSlackSeconds = 0.5f;
    /// <summary>The steps the clock is sent in, so a snapshot changes a few times a second and not every tick.</summary>
    public const float ClockStepSeconds = 0.25f;
}
