namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the underground jungle (<see cref="VoxelEngine.WorldGen.UnderJungle.UnderJungleLand"/>): the one connected
/// cavern land under most of every surface jungle, between the regular caves and hell. Lengths are blocks.
/// </summary>
public static class UnderJungleConfig
{
    /// <summary>Whether worldgen digs the land at all (Dynamic worlds only).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("UnderJungle");

    /// <summary>The land's noises take the seed offsets from this one on (<c>UnderJungleField.Reseed</c>).</summary>
    public const int SeedOffset = 420;

    // --- Halls and the ways between them (JungleHalls) ---

    /// <summary>One hall to a square cell of this side, its center at least <see cref="CellMargin"/> from the cell's
    /// edges. A hall is kept where the land over it is jungle; two side by side are always joined.</summary>
    public const int CellSize = 144;
    public const int CellMargin = 48;
    public const float MinHallRadius = 50f;
    public const float MaxHallRadius = 76f;
    public const float MinHallHeight = 30f;
    public const float MaxHallHeight = 47f;

    /// <summary>The jungle weight wanted over a hall's center and all round its rim; a hall that fails shrinks by
    /// <see cref="ShrinkStep"/> until it fits or falls under <see cref="SmallestHallRadius"/>.</summary>
    public const float CenterJungle = 0.5f;
    public const float RimJungle = 0.3f;
    public const float ShrinkStep = 0.8f;
    public const float SmallestHallRadius = 34f;

    /// <summary>The ways between two halls: the shares that are narrow and middling (the rest are broad), and the half
    /// width and height each has at its narrowest, midway.</summary>
    public const float NarrowShare = 0.45f;
    public const float MiddlingShare = 0.35f;
    public const float NarrowHalfWidth = 7.5f;
    public const float MiddlingHalfWidth = 14f;
    public const float BroadHalfWidth = 27f;
    public const float NarrowHeight = 12f;
    public const float MiddlingHeight = 20f;
    public const float BroadHeight = 31f;

    /// <summary>How much wider a way is where it opens into a hall, as a share of its half width.</summary>
    public const float WayFlare = 0.7f;

    /// <summary>The trail along a way's middle, on from it to the centers of both halls: whole and gentle within
    /// <see cref="TrailFrom"/> blocks of the line, gone at <see cref="TrailTo"/>.</summary>
    public const float TrailFrom = 3.5f;
    public const float TrailTo = 8f;

    /// <summary>The side pockets off a hall: how many, and their radius and height (low and dark).</summary>
    public const int MinPockets = 2;
    public const int MaxPockets = 5;
    public const float MinPocketRadius = 9f;
    public const float MaxPocketRadius = 16f;
    public const float MinPocketHeight = 7f;
    public const float MaxPocketHeight = 12f;

    /// <summary>Over how many blocks from its edge the roof rises to a hall's full height, a way's as a share of its
    /// half width.</summary>
    public const float WallRun = 17f;
    public const float WayWallShare = 0.75f;

    /// <summary>The two warps that bend every outline, their wavelengths and reach.</summary>
    public const float WarpFrequency = 1f / 110f;
    public const float WarpReach = 14f;
    public const float FineWarpFrequency = 1f / 28f;
    public const float FineWarpReach = 4f;

    /// <summary>The lowest opening that is still dug, and the highest cell the roof may reach.</summary>
    public const int MinOpening = 3;
    public const int RoofLimitY = -42;

    // --- Floor (UnderJungleField) ---

    /// <summary>The floor's middle height and its slow swell; it is cut into terraces of <see cref="TerraceStep"/>.</summary>
    public const float FloorY = -112f;
    public const float FloorSwell = 17f;
    public const float FloorFrequency = 1f / 460f;
    public const int TerraceStep = 6;

    /// <summary>Where in a terrace's step it climbs to the next, the share of the step the climb takes where it is a
    /// gentle ramp and where it is a cliff, and how steep the noise wants it.</summary>
    public const float TerraceEdge = 0.6f;
    public const float RampShare = 0.62f;
    public const float CliffShare = 0.06f;
    public const float CliffFrequency = 1f / 90f;
    public const float CliffFrom = 0.25f;
    public const float CliffTo = 0.55f;

    /// <summary>The small bumps everywhere, and the mounds and hollows where their noise runs high.</summary>
    public const float BumpFrequency = 1f / 26f;
    public const float BumpHeight = 1.1f;
    public const float MoundFrequency = 1f / 58f;
    public const float MoundFrom = 0.42f;
    public const float MoundHeight = 13f;

    /// <summary>The scree at the foot of a wall: how far it runs out and how high it climbs.</summary>
    public const float ScreeRun = 6f;
    public const float ScreeHeight = 4f;

    /// <summary>Where the noise runs over this, a cave under the floor is left to break through it.</summary>
    public const float BurrowFrom = 0.52f;

    // --- Roof and pillars ---

    public const float RoofFrequency = 1f / 44f;
    public const float RoofRoughness = 0.17f;

    /// <summary>Rock teeth hanging from the roof: one square of columns to a candidate, its chance, and its size.</summary>
    public const int ToothCell = 11;
    public const float ToothChance = 0.3f;
    public const float MinToothRadius = 1.3f;
    public const float MaxToothRadius = 3.2f;
    public const float ToothSlope = 3.4f;

    /// <summary>Rock pillars from floor to roof: one square of columns to a candidate, its chance, its radius, and how
    /// far inside a hall it must stand, so none closes a way.</summary>
    public const int PillarCell = 44;
    public const float PillarChance = 0.62f;
    public const float MinPillarRadius = 3f;
    public const float MaxPillarRadius = 7f;
    public const float PillarInside = 15f;
    /// <summary>How far a pillar's foot and head flare out, and how many blocks they climb.</summary>
    public const float PillarFlareRun = 7f;
    public const float PillarFlareHeight = 9f;

    // --- Water ---

    /// <summary>A river runs where its noise lies near zero, a pool where its own runs high; both fade out toward the
    /// walls of a way.</summary>
    public const float RiverFrequency = 1f / 210f;
    public const float RiverWidth = 0.052f;
    public const float RiverDepth = 3f;
    public const float PoolFrequency = 1f / 62f;
    public const float PoolFrom = 0.6f;
    public const float PoolDepth = 12f;
    public const int MaxWaterDepth = 5;
    /// <summary>How far from the edge of the open land its water keeps.</summary>
    public const float WaterInside = 3f;

    /// <summary>The falls from the roof: one square of columns to a candidate, its chance, the tries it has to find
    /// water under a high enough roof, and its radius. The chance is low, so most views hold none, and the radius is
    /// rolled toward the thin end (<c>JungleFall</c>), so a broad one is a landmark.</summary>
    public const int FallCell = 56;
    public const float FallChance = 0.22f;
    public const int FallTries = 10;
    public const int MinFallHeight = 11;
    public const float MinFallRadius = 0.6f;
    public const float MaxFallRadius = 1.8f;

    // --- Light ---

    /// <summary>The bright sections: where their noise runs high, their glowing clusters hang from the roof.</summary>
    public const float BrightFrequency = 1f / 135f;
    public const float BrightFrom = 0.3f;
    public const float BrightTo = 0.6f;

    /// <summary>The roof height over which the land's own glow rises from nothing to full, and how far past its edge
    /// (into a cave that opens on it) the glow still reaches.</summary>
    public const float GlowFromHeight = 9f;
    public const float GlowToHeight = 24f;
    public const float GlowReach = 14f;

    /// <summary>How far round the open land the caves count as the underground jungle (<c>CaveBiome.UnderJungle</c>).</summary>
    public const int BiomeReach = 8;

    // --- Ground and plants (UnderJungleGround) ---

    public const float MossFrequency = 1f / 33f;
    public const float ThicketFrequency = 1f / 47f;
    /// <summary>The share of dry floor cells that grow something in the open and in a thicket (by water, pillars and
    /// where the thicket noise runs high).</summary>
    public const float OpenPlantChance = 0.16f;
    public const float ThicketPlantChance = 0.62f;
    /// <summary>One roof cell in this many hangs vines or roots, and how long they grow.</summary>
    public const int HangRate = 18;
    public const int MaxHang = 11;
    /// <summary>One roof cell in this many of a bright section holds a glowing cluster, and in the rest of the land.</summary>
    public const int BrightClusterRate = 55;
    public const int DimClusterRate = 1100;

    // --- Tar and deep mud (UnderJungleMires; what every pit shares is in MirePitConfig) ---

    /// <summary>The chance a chunk column tries for a pit; uneven ground then turns many away.</summary>
    public const float MireChance = 0.2f;
    public const float MinMireRadius = 2f;
    public const float MaxMireRadius = 4.2f;
    public const int MinTarDepth = 2;
    /// <summary>Less than the ground the land lays (<c>UnderJungleStamp.GroundDepth</c>), so no pit opens into a cave.</summary>
    public const int MaxMireDepth = 3;
    /// <summary>The thicket over which a pit is mud and not tar.</summary>
    public const byte MudThicket = 140;

    // --- Trees (UnderJungleTrees) ---

    /// <summary>One small tree to a square of columns of this side at most, and one large one to a square of
    /// <see cref="LargeTreeCell"/> (a multiple of it).</summary>
    public const int SmallTreeCell = 12;
    public const float SmallTreeChance = 0.5f;
    public const int LargeTreeCell = 48;
    public const float LargeTreeChance = 0.85f;
    /// <summary>The columns a large tree tries before its square stays without one, and the free cells it wants between
    /// its top and the roof.</summary>
    public const int LargeTreeTries = 8;
    public const int TreeRoofGap = 2;

    /// <summary>How many hall cells out <c>/locate</c> looks.</summary>
    public const int LocateRings = 24;
}
