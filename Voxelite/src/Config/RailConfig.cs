namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the railway's carts (<c>Railway/Carts/</c>): their fixed step, the pull of a slope, friction and drag, the
/// rider's push and brake, the track drive, collisions and breaking. The laying limits (longest span, tightest turn,
/// steepest grade, bridge) are data, <c>assets/data/railway/track.json</c> (<c>TrackLimits</c>).
/// </summary>
public static class RailConfig
{
    // --- The fixed step ---
    /// <summary>Steps a second every cart moves at, on the server and every client alike, whatever the frame rate.</summary>
    public const int StepsPerSecond = 60;

    /// <summary>The most steps one frame may run, so a hitch never turns into a spiral of catch-up steps.</summary>
    public const int MaxStepsPerFrame = 8;

    // --- Motion ---
    /// <summary>The pull of a slope on a cart, in blocks per second squared at a vertical drop (scaled by the slope's sine).</summary>
    public const float Gravity = 14f;

    /// <summary>Rolling friction, in blocks per second squared: what stops a cart on the flat.</summary>
    public const float Friction = 0.35f;

    /// <summary>Air drag: the speed lost each second is this times the speed squared.</summary>
    public const float Drag = 0.006f;

    /// <summary>The fastest a cart goes, in blocks per second, however long the hill.</summary>
    public const float MaxSpeed = 18f;

    /// <summary>The share of its speed a cart keeps when it bounces off a buffer stop (back the way it came).</summary>
    public const float BufferBounce = 0.25f;

    /// <summary>A cart reaching the end of track faster than this tips its rider off (gently, ahead of it); slower it
    /// just stops there.</summary>
    public const float TipSpeed = 6f;

    /// <summary>How hard a curve leans a cart: the share of its lateral pull (speed times turn rate, against the slope
    /// gravity) taken as a lean angle.</summary>
    public const float LeanShare = 0.6f;

    /// <summary>The most a cart leans into a curve, in radians.</summary>
    public const float MaxLean = 0.35f;

    /// <summary>How fast the lean follows the curve, per second.</summary>
    public const float LeanRate = 6f;

    // --- The rider ---
    /// <summary>How fast the rider's W pushes a cart along, in blocks per second squared.</summary>
    public const float PushAccel = 2.5f;

    /// <summary>The rider pushes no faster than this, in blocks per second (a slow push, not an engine).</summary>
    public const float PushMaxSpeed = 3f;

    /// <summary>How hard the rider's S brakes, in blocks per second squared.</summary>
    public const float BrakeDecel = 8f;

    /// <summary>How high over the track bed a rider's eye sits.</summary>
    public const float SeatEyeHeight = 1.45f;

    // --- The track drive ---
    /// <summary>How far from a drive block's middle a cart is driven by it, in blocks.</summary>
    public const float DriveReachBlocks = 1.6f;

    /// <summary>The speed a drive pushes a cart to at its network's speed 1, in blocks per second.</summary>
    public const float DriveSpeed = 7f;

    /// <summary>How fast a powered drive brings a cart to its speed, in blocks per second squared.</summary>
    public const float DriveAccel = 9f;

    /// <summary>How hard an unpowered drive brakes a cart, in blocks per second squared.</summary>
    public const float DriveBrakeDecel = 12f;

    // --- Bodies ---
    /// <summary>A cart's length along the track, in blocks: two closer than this bump.</summary>
    public const float CartLength = 1.25f;

    /// <summary>Half a cart's width, in blocks.</summary>
    public const float CartHalfWidth = 0.45f;

    /// <summary>A cart's height over the bed, in blocks.</summary>
    public const float CartHeight = 0.8f;

    /// <summary>The share of its speed two bumping carts trade (1 is a perfect swap, less loses some to the bump).</summary>
    public const float BumpRestitution = 0.85f;

    /// <summary>A body walking into a cart pushes it this many blocks per second for each block per second it walks.</summary>
    public const float WalkPushShare = 0.9f;

    /// <summary>The speed a hit gives a cart along the swing, in blocks per second.</summary>
    public const float HitPush = 3f;

    /// <summary>The hits that break a cart, each within <see cref="HitDecaySeconds"/> of the last.</summary>
    public const int HitsToBreak = 3;

    /// <summary>How long the hits a cart took are remembered, in seconds.</summary>
    public const float HitDecaySeconds = 1.5f;

    /// <summary>A cart faster than this hurts what stands in its way, in blocks per second; slower it shoves it aside.</summary>
    public const float HurtSpeed = 5f;

    /// <summary>Damage a cart deals for each block per second it goes over <see cref="HurtSpeed"/>.</summary>
    public const float HurtPerSpeed = 1.5f;

    /// <summary>The share of its speed a cart loses running into a body.</summary>
    public const float HitBodySpeedLoss = 0.3f;

    /// <summary>How hard a cart shoves a body aside, in blocks per second.</summary>
    public const float ShoveSpeed = 4f;

    // --- Mining track ---
    /// <summary>The damage a section of track takes before a pickaxe breaks it (<c>TrackMining</c>), like a block's
    /// hardness.</summary>
    public const float TrackHardness = 8f;

    /// <summary>How long a section keeps the damage it took after the last blow, in seconds.</summary>
    public const float TrackMendSeconds = 2f;

    // --- Placing and reach ---
    /// <summary>How near to a span a cart is set down, in blocks from the aim.</summary>
    public const float PlaceReachBlocks = 0.8f;

    /// <summary>The slots a chest cart carries.</summary>
    public const int ChestCartSlots = 27;

    /// <summary>The fastest a chest cart may roll, in blocks a second, and still be opened (an open one stays open while
    /// it rolls on, within reach).</summary>
    public const float ChestOpenMaxSpeed = 1.5f;

    /// <summary>The most carts one world keeps.</summary>
    public const int MaxCarts = 256;

    // --- The network ---
    /// <summary>A client snaps its copy of a cart to the server's when they are further apart than this along the
    /// track, in blocks; nearer it eases there.</summary>
    public const float MirrorSnapBlocks = 2.5f;

    /// <summary>The share of the gap to the server's copy a client closes each step.</summary>
    public const float MirrorEaseShare = 0.12f;
}
