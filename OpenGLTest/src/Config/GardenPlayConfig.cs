namespace VoxelEngine.Config;

/// <summary>
/// Tuning for playing a Lost Garden (<c>Simulation/Garden</c>, <c>Rendering/Actors/GardenPass</c>): how its gates open, how a
/// key is taken, what a fight sends and how a floor's scene runs. Its place and shape are <see cref="GardenConfig"/>'s.
/// </summary>
public static class GardenPlayConfig
{
    // --- Gates (GardenGates, GardenWither) ---
    /// <summary>Seconds a gate takes to open: its heart gives way, then the leaves wither outward from it. The blocks go,
    /// and with them the way through opens, when this is over.</summary>
    public const float GateOpenSeconds = 2.3f;
    /// <summary>Seconds the heart moves alone before the leaves round it start to wither.</summary>
    public const float GateHeartSeconds = 0.95f;
    /// <summary>Seconds from one ring of leaves starting to wither to the next.</summary>
    public const float GateRingSeconds = 0.32f;
    /// <summary>Seconds one cell of leaves takes to curl up.</summary>
    public const float GateCellSeconds = 0.66f;
    /// <summary>Seconds a gate that will not open rattles, and the least time between two rattles of one garden.</summary>
    public const float GateRattleSeconds = 0.45f;
    /// <summary>Seconds a side that shows an opening waits for the gate's cells to go before it gives them back to the
    /// chunk mesh.</summary>
    public const float GateHoldSeconds = 3f;

    // --- Fight vines ---
    /// <summary>Seconds the thorn vines take to grow over a doorway, and to wither once the fight is over.</summary>
    public const float VinesRiseSeconds = 0.7f;
    public const float VinesFallSeconds = 1.1f;

    // --- Keys ---
    /// <summary>How near a player's body must come, on the ground plane, to take a floating key, and how far over or under
    /// it their eye may be.</summary>
    public const float KeyReachBlocks = 1.5f;
    public const float KeyReachRows = 2.6f;
    /// <summary>Seconds a taken key flies to the HUD strip.</summary>
    public const float KeyFlySeconds = 0.7f;

    /// <summary>How far over a room's floor a key floats: over its pedestal, or where a finished room gave it.</summary>
    public const float KeyOverPedestal = 2.25f;
    public const float KeyOverFloor = 2f;

    // --- The restoring waterfall (LiveWaterfall, PetrifiedRestorer) ---
    /// <summary>How far over its cell of the pool a restored key floats, how far below that it comes up, and in how many
    /// seconds.</summary>
    public const float KeyOverPool = 2.1f;
    public const float KeyRiseBlocks = 1.7f;
    public const float KeyRiseSeconds = 1.6f;
    /// <summary>Seconds a restored key that no gate waits for hangs over the pool before it dissolves, and how long that
    /// takes.</summary>
    public const float KeyLingerSeconds = 1.2f;
    public const float KeyDissolveSeconds = 0.6f;
    /// <summary>Seconds until a petrified key lies on its pedestal again after somebody took it.</summary>
    public const float PetrifiedKeySeconds = 60f;
    /// <summary>Seconds a petrified thing soaks in restoring water before it turns back.</summary>
    public const float RestoreSeconds = 1.6f;
    /// <summary>How far round it a restored thing looks for dry ground, and the rows up and down.</summary>
    public const int DryGroundReach = 7;
    public const int DryGroundRows = 3;
    /// <summary>How fast a restored item leaps out, upward and at most sideways, in blocks a second.</summary>
    public const float RestoredLeap = 4.5f;
    public const float RestoredToss = 5f;
    /// <summary>How high a bird climbs out of the stone it was, how long that takes it, and how long it then hangs there
    /// before it flies off.</summary>
    public const float RestoredRiseBlocks = 1.5f;
    public const float RestoredRiseSeconds = 1.4f;
    public const float RestoredHoverSeconds = 0.9f;
    /// <summary>How far away the restoring water still shows its lights and mist.</summary>
    public const float WaterfallEffectBlocks = 32f;

    // --- Fights (GardenFight) ---
    /// <summary>The fewest and most waves of a fight.</summary>
    public const int MinWaves = 2;
    public const int MaxWaves = 3;
    /// <summary>The mobs of a fight's first wave for one player, what each later wave adds, what each further player inside
    /// adds, and the most a wave ever has.</summary>
    public const int WaveBaseMobs = 2;
    public const float WaveStepMobs = 0.5f;
    public const float WavePlayerMobs = 0.75f;
    public const int WaveMaxMobs = 8;
    /// <summary>Seconds from the vines closing to the first wave, between two waves, and between two mobs of one.</summary>
    public const float FirstWaveSeconds = 1.4f;
    public const float NextWaveSeconds = 1.8f;
    public const float SpawnGapSeconds = 0.35f;
    /// <summary>Seconds a fight tries to place a mob that is refused (a full mob cap) before it does without, and how long a
    /// room rests after a wave of which none could be placed.</summary>
    public const float SpawnGiveUpSeconds = 5f;
    public const float CalledOffSeconds = 10f;
    /// <summary>The least distance from a player to a mob rising beside them.</summary>
    public const float SpawnClearBlocks = 2.5f;

    // --- The rooms' own mobs (GardenGarrisons) ---
    /// <summary>The fewest and most mobs waiting in a key room, and in a puzzle room.</summary>
    public const int KeyGarrisonMin = 2;
    public const int KeyGarrisonMax = 3;
    public const int PuzzleGarrisonMin = 1;
    public const int PuzzleGarrisonMax = 2;
    /// <summary>How far outside a room's walls a player on its floor may be for its mobs to be set down, and the least
    /// distance between two of them, or from one to a player.</summary>
    public const int GarrisonNearBlocks = 18;
    public const float GarrisonGapBlocks = 3f;

    // --- The root channels (ChannelView, ChannelEffects) ---
    /// <summary>Seconds the root takes to come to life once the water has reached it, and into them the moment it
    /// greens.</summary>
    public const float RootBloomSeconds = 1.6f;
    public const float RootGreenSeconds = 0.6f;
    /// <summary>How near the middle of a room of them the camera sees their water, their turns and their drops.</summary>
    public const float ChannelSightBlocks = 48f;

    // --- The boss's hall (GardenHalls) ---
    /// <summary>How near the hall's middle a player comes for its boss to be raised, asleep, and how far everybody must be
    /// for it to be let go.</summary>
    public const float BossRaiseBlocks = 48f;
    public const float BossLetGoBlocks = 90f;

    // --- The floor's scene (GardenScenes, GardenSceneShot) ---
    /// <summary>Seconds from a floor's last room to its scene, from the scene's start to the gate opening, and the whole
    /// scene, after which every player is back whatever happened.</summary>
    public const float SceneBeatSeconds = 0.9f;
    public const float SceneGateSeconds = 1.3f;
    public const float SceneSeconds = 5.6f;
    /// <summary>How far before the gate the camera stands, how far it pushes in, its height over the floor and its step off
    /// the gate's middle line.</summary>
    public const float SceneBackBlocks = 8.5f;
    public const float ScenePushBlocks = 1.6f;
    public const float SceneEyeRows = 2.9f;
    public const float SceneSideBlocks = 1.3f;
    /// <summary>The field of view of the scene, in degrees.</summary>
    public const float SceneFov = 58f;

    // --- Telling the clients ---
    /// <summary>How near a garden's middle a player is told what its gates and keys do.</summary>
    public const float ShowRadiusBlocks = 140f;
}
