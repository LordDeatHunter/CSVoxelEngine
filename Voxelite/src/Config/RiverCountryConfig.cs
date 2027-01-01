namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the jungle's river country (<c>WorldGen/RiverCountry</c>): where it lies, the rivers it opens with their side
/// arms, fords and islands, its mud shores, and what grows there. Dynamic worlds only.
/// </summary>
public static class RiverCountryConfig
{
    public static readonly bool Enabled = WorldgenSwitches.IsOn("RiverCountry");

    // Seed offsets of its noises, clear of every other channel
    public const int ProvinceSeedOffset = 641;
    public const int ArmSeedOffset = 642;
    public const int GroundSeedOffset = 643;
    public const int DriftSeedOffset = 644;

    // --- Where it lies ---
    // One slow noise takes about half of the hot, soaked climate: ProvinceStart..ProvinceEnd straddle its middle, so the
    // border with the dense jungle is a broad blend. The climate share is already full just inside the jungle's own line
    // (JungleShareEnd of the jungle weight), so a river runs on past the biome's edge and tapers out there. Half the
    // jungle's climate lies on highlands and cordilleras, so it does not keep off them: their relief sinks away as its
    // weight rises to ReliefGone, and it lies as a basin among the hills
    public const float ProvinceFrequency = 1f / 1000f;
    public const float ProvinceStart = -0.5f;
    public const float ProvinceEnd = 0.15f;
    // How far the arms' faster noise bends that line in and out
    public const float ProvinceRagged = 0.12f;
    public const float JungleShareStart = 0.02f;
    public const float JungleShareEnd = 0.45f;
    /// <summary>The volcanic province weight no river country is left at: under the biome's own
    /// <see cref="WorldGenerationConfig.VolcanicClassifyThreshold"/>, so none reaches the scorched land.</summary>
    public const float VolcanicGone = 0.35f;
    public const float ReliefGone = 0.4f;
    // The weight is a grid of nodes 2^GridShift blocks apart, blended between them
    public const int GridShift = 4;
    // Each worldgen thread keeps the last nodes it read, in a square of 2^NodeSlotShift by 2^NodeSlotShift
    public const int NodeSlotShift = 6;
    // At this weight a jungle column is river country: its trees, plants and ground. A hashed roll frays the line by up to
    // LineFray each way, so the two kinds of forest mix across it
    public const float Line = 0.5f;
    public const float LineFray = 0.22f;

    // --- Its land and its rivers ---
    // The hills and the land's broad swell flatten by these shares, so a river keeps one level for a long way
    public const float HillReduction = 0.75f;
    public const float SwellReduction = 0.6f;
    // Rivers open from OpenStart of the weight, where the relief has all but sunk away, fully from OpenEnd. Between the two
    // a river that no other rule lets run narrows to a head: Pinch is how far its field is pushed off its line
    public const float OpenStart = 0.38f;
    public const float OpenEnd = 0.65f;
    public const float Pinch = 0.24f;
    // The least grade of the big rivers' swelling its rivers have (BigRivers.Grade)
    public const float MinGrade = 0.22f;
    // Side arms: the river's own field shifted by a noise, so an arm leaves the river, runs beside it up to ArmReach away
    // (in the field's units) and comes back wherever the shift crosses zero; ArmNarrowing times as narrow
    public const float ArmFrequency = 1f / 210f;
    public const float ArmReach = 0.3f;
    public const float ArmNarrowing = 1.8f;
    // The bed under the river's level: shallow runs to deep pools by the pool noise; a ford where it falls under FordStart
    public const float RunDepth = 2.2f;
    public const float PoolDepth = 5f;
    public const float FordStart = -0.34f;
    public const float FordFull = -0.5f;
    // One block of water either way: heights round toward zero
    public const float RaisedFordDepth = 0.95f;
    public const float SeaLevelFordDepth = 1.9f;
    // Small islands out of the channel where the braid noise passes, in a channel at least IslandWidthShare times the
    // ordinary width; they crest IslandCrest over the level
    public const float IslandWidthShare = 1.1f;
    public const float IslandFullWidthShare = 1.7f;
    public const float IslandThreshold = 0.52f;
    public const float IslandFull = 0.7f;
    public const float IslandCrest = 1.7f;

    // --- Shores ---
    // A shore is measured in channel half-widths past the channel's edge: OuterShore on the outside of a bend and on a
    // straight, InnerShore on the inside. Over it the bank slopes up from ShoreFoot to BankRise over the river's level
    public const float OuterShore = 0.3f;
    public const float InnerShore = 1.05f;
    public const float ShoreFoot = 0.4f;
    public const float BankRise = 2.2f;
    // Where the slope has eased back into higher land, in shore widths, and how far out from the river's middle anything
    // of it is asked for, in channel half-widths
    public const float ShoreFade = 1.6f;
    public const float ReachShare = 2.7f;
    // The bend: the curvature (1 / radius in blocks) of the river's line, read on a grid of 2^BendGridShift blocks with
    // samples BendProbe apart. A bend counts from BendStart and fully at BendFull
    public const int BendGridShift = 3;
    public const float BendProbe = 11f;
    public const float BendStart = 0.003f;
    public const float BendFull = 0.016f;
    public const int BendCacheCapacity = 8192;
    public const int BendCacheGenerations = 4;
    // Mud covers the shore out to a ragged edge, and never ground more than MudMaxRise over the river's level
    public const float GroundFrequency = 1f / 13f;
    public const float MudRagged = 0.35f;
    public const int MudMaxRise = 1;

    // --- What grows there (RiverCountryFlora) ---
    // One noise patches it all; read KindStretch slower it keeps one kind of flower, or of raft, to a patch
    public const float DriftFrequency = 1f / 22f;
    public const float KindStretch = 0.25f;
    // Over the water: rafts and pads in water up to PadMaxDepth deep, reeds in the shallowest, seagrass below
    public const int PadMaxDepth = 3;
    public const float PadThreshold = 0.22f;
    public const float PadChance = 0.4f;
    public const int ReedMaxDepth = 1;
    public const float ReedChance = 0.4f;
    public const float SeagrassChance = 0.16f;
    // On the mud, which stays mostly bare
    public const float TaroThreshold = 0.3f;
    public const float TaroChance = 0.32f;
    public const float ShoreFernChance = 0.03f;
    // On the open ground: a drift's flower from DriftStart of the noise, thick from DriftFull, then the other cover
    public const float DriftStart = 0.18f;
    public const float DriftFull = 0.6f;
    public const float DriftDensity = 0.5f;
    public const float FanPalmChance = 0.014f;
    public const float BankTaroChance = 0.02f;
    public const float TallFernChance = 0.05f;
    public const float FernChance = 0.08f;
    public const float GrassChance = 0.3f;
    // The dense jungle's bushes stand this much sparser there
    public const float BushShare = 0.4f;
}
