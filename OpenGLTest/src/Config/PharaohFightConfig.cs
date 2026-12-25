namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the start and the end of the pharaoh's fight (<c>Simulation/Pyramids/PharaohFight</c>): when each thing in
/// the scene of its rise happens, where that scene's camera stands and how the slab that seals its chamber moves
/// (<c>Effects/Pyramid</c>). The fight itself is <see cref="PyramidMobConfig"/>'s. Scene seconds count from the moment the
/// scene begins; its first shot is in view after <see cref="SceneConfig.CutSeconds"/>.
/// </summary>
public static class PharaohFightConfig
{
    // --- The scene: the slab grinds shut, the dark throne down the hall, the rise ---
    /// <summary>How long each of the three shots holds.</summary>
    public const float DoorShotSeconds = 1.9f;
    public const float HallShotSeconds = 2.2f;
    public const float RiseShotSeconds = 2.9f;
    /// <summary>Everybody is brought in and the slab starts down while the screen is black.</summary>
    public const float SealSeconds = SceneConfig.CutSeconds;
    /// <summary>Its eyes light, late in the push along the hall.</summary>
    public const float StirSeconds = DoorShotSeconds + 1.15f;
    /// <summary>It rises, just after the cut to the low shot.</summary>
    public const float RiseSeconds = DoorShotSeconds + HallShotSeconds + 0.15f;

    // Where the camera stands: blocks in from the doorway or out from the throne, up from the floor, and to the side
    /// <summary>The first shot, from in the hall back at the doorway: how far in, how high and how far aside it stands, how
    /// far it backs away, and its field of view.</summary>
    public const float DoorShotIn = 6.2f;
    public const float DoorShotUp = 2.9f;
    public const float DoorShotSide = 2.4f;
    public const float DoorShotBack = 0.9f;
    public const float DoorShotFov = 58f;
    /// <summary>The second, down the middle of the hall to the throne.</summary>
    public const float HallShotIn = 5.5f;
    public const float HallShotUp = 2.6f;
    public const float HallShotPush = 5f;
    public const float HallShotFov = 42f;
    /// <summary>The third, from under the dais up at it: how far out from the throne, how high, how far aside, how far it
    /// closes in, and how high over its feet it looks, before and after it stands.</summary>
    public const float RiseShotOut = 5.6f;
    public const float RiseShotUp = 1.55f;
    public const float RiseShotSide = 1.7f;
    public const float RiseShotPush = 0.8f;
    public const float RiseShotFov = 54f;
    public const float RiseLookLow = 1.2f;
    public const float RiseLookHigh = 1.6f;

    // --- The slab ---
    /// <summary>Seconds the slab takes to come down out of the lintel, and to go back up into it.</summary>
    public const float SlabFallSeconds = 1.25f;
    public const float SlabLiftSeconds = 1.8f;
    /// <summary>Seconds the slab's show waits for the world to have written what it ends on.</summary>
    public const float SlabHoldSeconds = 3f;
    /// <summary>How near the camera must be for the slab to throw dust and shake it, and the shake it lands with.</summary>
    public const float SlabShowBlocks = 48f;
    public const float SlabLandShake = 0.42f;
    public const float SlabGrindShake = 0.1f;
    public const float SlabShakeNearBlocks = 7f;
    /// <summary>Sand that trickles out along the moving slab (chips a second), and what it throws up as it lands.</summary>
    public const float SlabTrickleChips = 46f;
    public const int SlabLandChips = 54;
    public const float SlabChipSize = 0.075f;

    // --- The end ---
    /// <summary>Seconds the chamber stays shut once nobody living is left in it.</summary>
    public const float EmptySeconds = 3f;
    /// <summary>The least room between two players brought into the chamber.</summary>
    public const float GatherSpacing = 1.1f;
}
