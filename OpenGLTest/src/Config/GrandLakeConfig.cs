namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the grand lakes (<c>GrandLakes</c>) and of the shore forms they and the great lakes wear (<c>ShoreForms</c>):
/// peninsulas, tongues, hooked spits, headlands, bays, inlets and islets. Dynamic worlds only.
/// </summary>
internal static class GrandLakeConfig
{
    // --- Grand lakes (GrandLakes) ---
    // One candidate per CellBlocks cell (Chance) of two grids, the second laid half a cell (CellStep) over, its lakes
    // LakeGap clear of the first's. A lake's whole footprint is kept SpawnClear off the origin and never leaves its cell,
    // nor comes within CellMargin of the next. It is one bent reach MinHalfLength..MaxHalfLength either side of its center
    // and MinHalfWidth..MaxHalfWidth either side of its line, widened and narrowed along it by WidthVariation and tapering
    // to EndWidthShare at its round ends. Of Lays ways to lay it in the cell (LayRolls spots are tried for ones that hold
    // water), each cut to the longest stretch of its line that does and keeps clear of the landmarks, the one between the
    // highest flanks wins: LengthScore blocks of flank for each block of half-length, FrozenPenalty less where it would
    // freeze over. A cell where none fits tries as many again, up to Rounds times. The water stands at the sea level,
    // MinDepth..MaxDepth deep, the bed falling off over DropBlocks.
    public static readonly bool GrandLakesEnabled = WorldgenSwitches.IsOn("GrandLakes");
    public const int CellBlocks = 4096;
    public const int CellStep = CellBlocks / 2;
    public const float CellMargin = 400f;
    public const float LakeGap = 900f;
    public const float Chance = 1f;
    public const float SpawnClear = 1100f;
    public const int Lays = 64;
    public const int LayRolls = 400;
    public const int Rounds = 3;
    public const float LengthScore = 0.06f;
    public const float FrozenPenalty = 60f;
    public const float MinHalfLength = 440f;
    public const float MaxHalfLength = 1450f;
    public const float MinHalfWidth = 140f;
    public const float MaxHalfWidth = 260f;
    public const float WidthVariation = 0.24f;
    public const float WidthFrequency = 1f / 520f;
    public const float EndWidthShare = 0.5f;
    public const float Wave1Min = 1500f;
    public const float Wave1Max = 2500f;
    public const float Bend1Min = 0.05f;
    public const float Bend1Max = 0.09f;
    public const float Wave2Min = 520f;
    public const float Wave2Max = 820f;
    public const float Bend2Min = 0.02f;
    public const float Bend2Max = 0.04f;
    public const float MinDepth = 30f;
    public const float MaxDepth = 46f;
    public const float DropBlocks = 38f;

    // Past the water the land is cut down to a flank: a meadow rising MeadowSlope for up to MeadowBlocks (by the meadow
    // noise, and round the root of every low shore form), then FlankSlope + FlankCurve * d. BankRise is the ground's
    // height over the water at the shore.
    public const float BankRise = 1.1f;
    public const float MeadowBlocks = 70f;
    public const float MeadowSlope = 0.13f;
    public const float MeadowFrequency = 1f / 340f;
    public const float FlankSlope = 0.7f;
    public const float FlankCurve = 0.011f;
    public const float FlankReach = 180f;

    // The valley's sides: past the meadow the land rises by up to MinWall..MaxWall blocks to a crest WallCrest blocks from
    // the water and falls back to its own height at WallReach, along the stretches the wall mask opens; land already
    // WallFadeStart..WallFadeEnd high takes less and less of it. It never touches a river's valley, a coast, a desert, a
    // wetland or another range's body.
    public const float MinWall = 70f;
    public const float MaxWall = 112f;
    public const float WallCrest = 200f;
    public const float WallReach = 420f;
    public const float WallMaskFrequency = 1f / 430f;
    public const float WallMaskStart = -0.35f;
    public const float WallMaskEnd = 0.2f;
    public const float WallRidgeFrequency = 1f / 170f;
    public const float WallSpurBlocks = 45f;
    public const float WallFadeStart = 35f;
    public const float WallFadeEnd = 115f;

    public const float GuardBlocks = 24f;
    public const float SampleSpacing = 64f;
    // Sand rims the water where the beach noise passes BeachThreshold, up to BeachBlocks from it
    public const float BeachFrequency = 1f / 150f;
    public const float BeachThreshold = 0.42f;
    public const float BeachBlocks = 7f;
    // Steeper than BareSlope the rock shows; steeper than ThinSlope it wears one block of soil
    public const float BareSlope = 1.25f;
    public const float ThinSlope = 0.85f;
    public const int SiteCacheCapacity = 128;
    public const int SiteCacheGenerations = 4;

    // --- Shore forms (ShoreForms) ---
    // Along each shore a slot every SlotMin..SlotMax blocks holds one form or, with CalmChance, a calm stretch. A form that
    // runs into the lake is ReachMin..ReachMax of the lake's half-width there long; the ragged noise moves every outline
    // by up to RaggedBlocks (RaggedShare of a narrow neck's radius).
    public static readonly bool ShoreFormsEnabled = WorldgenSwitches.IsOn("ShoreForms");
    public const float SlotMin = 190f;
    public const float SlotMax = 360f;
    public const float CalmChance = 0.24f;
    public const float ReachMin = 0.55f;
    public const float ReachMax = 0.85f;
    public const float RaggedBlocks = 8f;
    public const float RaggedShare = 0.3f;
    public const float RaggedFrequency = 1f / 46f;
    public const float MeadowRootBlocks = 140f;
    public const float LowCrest = 4f;
    public const float KnobCrest = 11f;
    public const float HeadlandMinCrest = 24f;
    public const float HeadlandMaxCrest = 44f;
    public const float MinNeckRadius = 5f;
    // The trees of every knob, headland and island (LakeHeads): BareHeadShare of them are bare, FewTreesShare carry
    // FewTreesMin..FewTreesMax trees, GroveShare a loose grove and the rest a dense wood. A Wood is the chance a column
    // roots a tree, before the species' spacing; NeckWood is the necks' and thin tongues', WoodSoil the least soil where one
    // may stand. Open country grows the spruce of
    // the taiga below TaigaWarmth, the savanna's pines over SavannaWarmth and the forest's oaks between.
    public const float BareHeadShare = 0.22f;
    public const float FewTreesShare = 0.26f;
    public const float GroveShare = 0.26f;
    public const float FewTreesMin = 3f;
    public const float FewTreesMax = 8f;
    public const float GroveWoodMin = 0.003f;
    public const float GroveWoodMax = 0.008f;
    public const float DenseWoodMin = 0.025f;
    public const float DenseWoodMax = 0.045f;
    public const float NeckWood = 0.0004f;
    public const int WoodSoil = 3;
    public const float TaigaWarmth = 0.35f;
    public const float SavannaWarmth = 0.65f;
    // The great lakes' own: a slot every GreatLakeSlotShare of the lobe's radius round it, a form up to
    // GreatLakeReachShare of that radius long, a headland's crest GreatLakeHeadlandShare of a grand lake's
    public const float GreatLakeSlotShare = 0.8f;
    public const float GreatLakeReachMin = 0.4f;
    public const float GreatLakeReachMax = 0.7f;
    public const float GreatLakeHeadlandShare = 0.4f;
}
