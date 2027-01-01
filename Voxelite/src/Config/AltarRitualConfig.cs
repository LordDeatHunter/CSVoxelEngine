using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// The look of a battle tower's roof altar before, during and at the end of the Skeleton King's ritual
/// (<c>Effects/Tower/AltarRitualEffects</c>). The moments are shares of <see cref="MobConfig.SkeletonKingRitualSeconds"/>
/// (<c>AltarRitual</c>), so the show keeps its order whatever the ritual lasts.
/// </summary>
public static class AltarRitualConfig
{
    // --- The tablets: eight shards round the altar, a sign each, joined by a circle of light ---
    public const int Tablets = 8;
    // The circle painted in ritual_halo.png runs through them (60 of 32 texels a block)
    public const float TabletRadius = 1.875f;
    // Blocks their middles hover over the altar's top: before the ritual, and once it has lifted them
    public const float TabletIdleLift = 0.5f;
    public const float TabletRitualLift = 1.2f;
    public const float TabletBob = 0.06f;
    // Turns a second round the altar: at rest, and as the king arrives
    public const float IdleTurnsPerSecond = 0.012f;
    public const float RitualTurnsPerSecond = 0.28f;
    // The first sign lights here, the others one step after another
    public const float FirstSignAt = 0.04f;
    public const float SignStep = 0.045f;
    public const float SignFade = 0.05f;
    // How bright a waiting altar's signs get as the light passes from one to the next, and how fast it goes round
    public const float IdleSignLight = 0.4f;
    public const float IdleSignTurnsPerSecond = 0.12f;

    // --- The idle altar: pale motes over it ---
    public const float IdleRangeBlocks = 32f;
    public const float IdleMotesPerSecond = 2.2f;
    public const float IdleMoteSpread = 2f;

    // --- The gathering: bone dust and souls drawn in from the roof's edge ---
    public const float GatherFrom = 0.15f;
    public const float GatherFull = 0.5f;
    // The last ones set out here: what is left of the ritual is their longest life, so none is still on its way as the
    // king stands there
    public const float GatherUntil = 0.59f;
    public const float BonesPerSecond = 34f;
    public const float SoulsPerSecond = 11f;
    // Never farther out than this on a wide roof
    public const float GatherRadiusMax = 9f;
    public const float GatherTurns = 0.8f;

    // --- The column and the light, growing to the end ---
    public const float ColumnFrom = 0.48f;
    public const float ColumnBlocks = 9f;
    public const float LightFrom = 0.1f;
    public const float LightStrength = 2.6f;
    public static readonly Vector3 LightColor = new(0.55f, 0.88f, 1f);

    // --- The arrival ---
    public const float ArrivalFadeSeconds = 1.1f;
    public const float ArrivalLight = 3.6f;
    public const float ArrivalShakeStrength = 0.5f;
    public const int WaveBlocks = 24;
    public const float WaveRadius = 1.6f;
    public const float WaveSpeed = 11f;
    public const int ArrivalSouls = 12;
    public const float ArrivalSoulSpeed = 5.5f;
    public const int ArrivalBones = 18;
    public const float ArrivalBoneSpeed = 6f;
    public const int ChipsPerTablet = 3;
    // The altar's own stone (sRGB), for the tablets' chips
    public static readonly Vector3 TabletTint = new(0.62f, 0.64f, 0.66f);
}
