namespace VoxelEngine.Config;

/// <summary>
/// The rock towers' knobs (<c>WorldGen/Ranges/RockTowers</c>, Dynamic worlds only): Dolomite-style massifs (squarish,
/// tiered gray rock towers with jagged crowns and a scree apron, rising abruptly out of meadow) and karst towers
/// (round, domed limestone towers with green ledges and tops, rising straight out of a warm, wet lowland). A
/// low-frequency region noise decides where a field of towers stands; inside it one candidate per cell rolls a
/// tower. Changing a frequency, a threshold, a cell size or a seed offset re-lays every tower of an existing seed.
/// </summary>
public static class RockTowerConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("RockTower");

    // --- Seed offsets and salts (audited unused) ---
    public const int RegionSeedOffset = 541;
    public const int WobbleSeedOffset = 542;
    public const int CrownSeedOffset = 543;
    public const int GravelSeedOffset = 544;
    /// <summary>The candidate hash salt ("RTWR").</summary>
    public const int Salt = 0x52545752;

    // --- Where: the tower fields ---

    /// <summary>Frequency of the region noise: one field of towers is a thousand or two blocks across.</summary>
    public const float RegionFrequency = 1f / 2400f;

    /// <summary>Region noise level a field begins at, and the level from which its towers stand full height.
    /// Low enough that a field is a common sight in every non-desert climate.</summary>
    public const float RegionStart = -0.3f;
    public const float RegionEnd = 0.05f;

    /// <summary>How far under <see cref="RegionStart"/> a column still looks for towers: a tower is judged on its
    /// center's region, and the region noise cannot fall this much across a tower's reach.</summary>
    public const float RegionColumnMargin = 0.2f;

    /// <summary>Side of a candidate cell (blocks): one tower candidate per cell, its center anywhere inside.</summary>
    public const int CellBlocks = 192;

    /// <summary>Chance a cell inside a full-strength field holds a tower (scaled by the field's strength).</summary>
    public const float DolomiteChance = 0.7f;
    public const float KarstChance = 0.9f;

    /// <summary>Karst instead of Dolomite: a jungle weight from this, or a warm weight from
    /// <see cref="KarstMinWarm"/> with a wetness from <see cref="KarstMinWetness"/>, at the tower's center.</summary>
    public const float KarstMinJungle = 0.2f;
    public const float KarstMinWarm = 0.35f;
    public const float KarstMinWetness = 0.75f;

    /// <summary>The highest highland weight (<c>TerrainRelief.HighlandWeight</c>) at a tower's center: a Dolomite
    /// may stand on a low upland, a karst tower only on lowland.</summary>
    public const float MaxHighland = 0.5f;
    public const float KarstMaxHighland = 0.15f;
    /// <summary>The highest cordillera support (<c>TerrainRelief.CordilleraSupport</c>) at a tower's center.</summary>
    public const float MaxCordillera = 0.2f;

    /// <summary>A field's edge shrinks its towers down to this share of their rolled height.</summary>
    public const float EdgeHeightShare = 0.6f;

    // --- Shape ---

    /// <summary>Horizontal thickness (blocks) of a tier's wall: the whole climb of a tier happens across it.</summary>
    public const float WallBlocks = 2.2f;

    /// <summary>Frequency and amplitude of the outline wobble (a share of the distance), so a footprint has
    /// buttresses and gullies instead of a clean curve.</summary>
    public const float WobbleFrequency = 1f / 14f;
    public const float WobbleAmplitude = 0.14f;

    /// <summary>Dolomite: base radius, squareness (0 round, 1 square superellipse), lobes (towers joined into a
    /// massif), tier heights and radius shares.</summary>
    public const float DolomiteMinRadius = 26f;
    public const float DolomiteMaxRadius = 50f;
    public const float DolomiteSquareness = 0.85f;
    public const int DolomiteMaxLobes = 3;
    public const float DolomiteBaseMinHeight = 30f;
    public const float DolomiteBaseMaxHeight = 54f;
    public const float DolomiteUpperMinHeight = 14f;
    public const float DolomiteUpperMaxHeight = 32f;
    public const float DolomiteUpperMinShare = 0.5f;
    public const float DolomiteUpperMaxShare = 0.8f;
    /// <summary>Chance of a third, narrow tier (a summit tower on the tower).</summary>
    public const float DolomiteSpireChance = 0.5f;

    /// <summary>Frequency of the crown noise and the share of the top tier its notches cut away; the notches come
    /// in <see cref="CrownLevels"/> flat levels, so a crown is crenellated rather than smooth.</summary>
    public const float CrownFrequency = 1f / 9f;
    public const float CrownJag = 0.55f;
    public const int CrownLevels = 3;

    /// <summary>Dolomite apron: its height as a share of the base tier, its width as a share of the radius, and the
    /// inner share of it that is bare scree (the rest is meadow).</summary>
    public const float ApronHeightShare = 0.22f;
    public const float ApronWidth = 0.55f;
    public const float ApronScreeShare = 0.75f;
    /// <summary>Gravel noise frequency and the level above which an apron column is gravel rather than stone.</summary>
    public const float GravelFrequency = 1f / 5f;
    public const float GravelThreshold = -0.35f;

    /// <summary>Karst: radius, lobes, tiers and the dome that rounds the top tier.</summary>
    public const float KarstMinRadius = 13f;
    public const float KarstMaxRadius = 24f;
    public const float KarstSquareness = 0.1f;
    public const int KarstMaxLobes = 4;
    public const float KarstMinHeight = 50f;
    public const float KarstMaxHeight = 80f;
    public const float KarstLedgeMinShare = 0.62f;
    public const float KarstLedgeMaxShare = 0.82f;
    /// <summary>Share of a karst tower's height its upper tier takes.</summary>
    public const float KarstUpperHeightShare = 0.45f;
    public const float KarstDome = 0.3f;
    /// <summary>How far a karst cluster's other towers stand from its first, in radii: apart, not joined.</summary>
    public const float KarstSpreadMin = 1.4f;
    public const float KarstSpreadMax = 2.6f;
    /// <summary>A Dolomite massif's other lobes overlap its first: their offset in radii.</summary>
    public const float DolomiteSpreadMin = 0.5f;
    public const float DolomiteSpreadMax = 0.9f;

    /// <summary>The steepest slope (blocks per block) a tower column keeps grass on; steeper is bare rock.</summary>
    public const float GreenMaxSlope = 1.2f;

    /// <summary>A tower stands in open ground: within this many blocks of a footprint's outline only the share
    /// <see cref="MeadowTreeKeep"/> of the tree candidates survive.</summary>
    public const float MeadowBlocks = 40f;
    public const float MeadowTreeKeep = 0.08f;

    /// <summary>The verdict cache.</summary>
    public const int CacheCapacity = 4096;
    public const int CacheGenerations = 4;
}
