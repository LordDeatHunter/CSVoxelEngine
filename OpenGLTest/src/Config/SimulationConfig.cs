namespace VoxelEngine.Config;

/// <summary>
/// Main-thread simulation tuning: the fluid tick, tree felling, reactive tree growth, leaf decay,
/// ash fertilizer, the sapling clock and the random tick.
/// </summary>
public static class SimulationConfig
{
    // Fluid simulation: one tick every FluidTickSeconds, at most MaxFluidTicksPerFrame of them
    // in a frame so a hitch never turns into a spiral of catch-up ticks
    public const float FluidTickSeconds = 0.25f;
    public const int MaxFluidTicksPerFrame = 4;

    // Cells one fluid tick processes per frame at most. A tick's cells are spread over the
    // frames until the next tick, so per-frame work stays flat while the simulation still keeps
    // up with a chunk-load wake storm (a per-tick cap alone leaves the storm queued, which
    // makes fluid appear frozen).
    public const int MaxFluidCellsPerFrame = 2048;

    // A tick of up to this many cells, a bucket's or a small stream's, runs within one frame
    public const int MinFluidCellsPerFrame = 256;

    // Ceiling on fluid cells queued for the next tick. Chunk wakes stop scheduling once it is
    // reached, so the queue can never grow past what the tick can work through.
    public const int MaxFluidBacklogCells = 8192;

    // Chunks whose worldgen water is woken per frame (FluidManager.WakeLoadedChunks). Each wake
    // schedules the chunk's fluid frontier and scans its six borders, so a streaming burst is
    // spread over frames; leftovers simply stay queued for the next one.
    public const int MaxWakeChunksPerFrame = 16;

    // Loaded chunks the wake looks at per frame. Most hold no fluid and cost a microsecond or two, and a fast flight
    // loads up to 2,500 a second: at 16 a frame in all, the queue grew for as long as the flight went on.
    public const int MaxWakeLooksPerFrame = 256;

    // How far a spreading fluid looks for a hole to fall into before spreading evenly
    public const int FluidSlopeSearchDistance = 4;

    // --- Tree felling (TopplingTree, FellBody) ---
    // A felled tree is a rigid body: it rests TreeFellRestSeconds after it stops, then its wood
    // pops out as item drops
    public const float TreeFellRestSeconds = 0.6f;
    // A tree whose wood centers above the cut within this of straight up (a leaning palm included)
    // is still pinned to the stump and tips over it; anything leaning further out (a limb, a
    // branch set) just falls
    public const float TreePinMaxLeanRadians = 0.6f;
    // The pin lets go once the tree has leaned this far from vertical (nearly flat), or sooner when
    // wood that cannot snap off (its stem on a ledge) holds it up
    public const float TreeHingeReleaseRadians = 1.45f;
    // The shove (rad/s) that starts a tree tipping or a loose limb tumbling
    public const float TreeFellKickRadiansPerSecond = 0.6f;
    // Wood is heavier toward the root: a block's mass is 1 + this * (1 - height / tree height), so
    // a trunk base outweighs its crown and a canopy cannot stand the tree back up on its branches
    public const float TreeFellRootWeightBoost = 5f;
    // Wood that hits the ground, or runs into a wall (a neighboring trunk), faster than this
    // (blocks/s) breaks off the falling tree
    public const float TreeFellDetachSpeed = 1.5f;
    // Branches are the most fragile part: they, and the leaves on them, break at barely a touch
    public const float TreeFellBranchDetachSpeed = 0.5f;
    // A falling tree breaks into segments of this many blocks along its stem and its branches; a
    // tree that would make more than TreeFellMaxSegments of them gets longer ones
    public const int TreeFellSegmentLength = 3;
    public const int TreeFellBranchSegmentLength = 2;
    public const int TreeFellMaxSegments = 64;
    // The least time between two breaks of one tree
    public const float TreeFellBreakSeconds = 0.1f;
    // How fast (blocks/s, rad/s) a piece is thrown aside and turned as it breaks off
    public const float TreeFellScatterSpeed = 0.8f;
    public const float TreeFellScatterSpin = 1f;
    // While a tree is pinned, its wood within this (blocks) of the pin touches nothing: the butt
    // turns on the pin (a wide trunk's shells included) instead of digging into the ground beside it
    public const float TreeFellButtRadius = 2f;
    // The fastest (blocks/s) a felled body is eased out of ground it sank into; the contact
    // impulses stop a landing, so this only mops up the last sink and can never fling the tree
    public const float TreeFellDepenetrateSpeed = 2f;
    // Leaves weigh this much against a wood block (1)
    public const float TreeFellLeafMass = 0.3f;
    // Contact feel: bounce (below TreeFellBounceSpeed an impact does not bounce), ground friction,
    // and damping per second
    public const float TreeFellBounce = 0.15f;
    public const float TreeFellBounceSpeed = 2f;
    // The fastest (blocks/s) a landing block rebounds, however hard it hit
    public const float TreeFellMaxReboundSpeed = 1f;
    public const float TreeFellFriction = 0.8f;
    public const float TreeFellLinearDamping = 0.05f;
    public const float TreeFellAngularDamping = 0.8f;
    // At rest: under this speed (blocks/s, rad/s) for this long, or after the time cap
    public const float TreeFellRestSpeed = 0.3f;
    public const float TreeFellRestHoldSeconds = 0.25f;
    public const float TreeFellMaxSimSeconds = 8f;
    // Whatever is still shifting this long after the first hard impact is frozen where it lies
    public const float TreeFellSettleCapSeconds = 2.5f;
    // Falling wood hurts what it hits: nothing below TreeHitMinSpeed (blocks/s at the point of
    // contact), then TreeHitDamagePerSpeed per block/s up to TreeHitMaxDamage; a victim is not hit
    // again for TreeHitCooldownSeconds, and is shoved (horizontal speed and lift)
    public const float TreeHitMinSpeed = 3f;
    public const float TreeHitDamagePerSpeed = 2.5f;
    public const int TreeHitMaxDamage = 45;
    public const float TreeHitCooldownSeconds = 0.8f;
    public const float TreeHitShoveSpeed = 6f;

    /// <summary>Seconds between two rings of a collapse spreading through hanging falls blocks (<c>FallingCascade</c>).</summary>
    public const float FallCascadeSeconds = 0.05f;
    /// <summary>The most falling cubes in the air for a collapse to go on spreading; past it the next ring waits for some to
    /// land. Each cube is a draw and a network entity.</summary>
    public const int FallCascadeMaxCubes = 128;
    /// <summary>Milliseconds a frame may spend toppling the blocks of one ring; the rest of the ring goes on the next
    /// frame. A hundred blocks topple in about half of it.</summary>
    public const double FallCascadeBudgetMs = 1.0;

    /// <summary>The longest a falling cube waits for its chunk's mesh to let go of its block, or to take it in again
    /// (<c>FallingCubeShow</c>); a loaded chunk near the player takes a few frames.</summary>
    public const float FallingCubeMeshWaitSeconds = 0.5f;

    /// <summary>How far a falling block (sand, gravel) comes down on a body unfelt, in blocks; past it every whole block
    /// hurts more (<c>FallingBlockStrikes</c>).</summary>
    public const float FallingBlockSafeBlocks = 3f;
    public const float TreeHitShoveLift = 3f;
    // A block hitting the ground faster than this (blocks/s) is the thud
    public const float TreeFellImpactSpeed = 3f;
    // Collection bounds: the wood cap covers a fell's nodes plus a wide trunk's shells and is
    // also the TreeSupport search cap (felling and the orphan crumble share it), then the
    // overall cap including the canopy. Sized to bound a mature wide trunk's nodes, shells and
    // fins and its canopy with room to spare. Anything past the caps stays standing (and
    // still drops normally when mined).
    public const int TreeFellWoodCap = 2048;
    public const int TreeFellTotalCap = 4096;

    /// <summary>How many of a felled tree's chunks (nearest to the feller first) remesh synchronously, so the standing tree vanishes the frame its falling copy appears; the rest rebuild through the dirty queue.</summary>
    public const int TreeFellSyncRemeshChunks = 8;

    /// <summary>Longest a fell holds its chunks on the standing tree's mesh while the falling copy's mesh builds on a worker (FellRemesh); a model that is lost or late past it lets the chunks remesh anyway. A mahogany's builds in ~20 ms.</summary>
    public const float TreeFellRemeshHoldSeconds = 1f;

    /// <summary>How long a multiplayer client keeps a chunk whose tree cell the server removed on its old mesh, waiting for the fell message that may explain it (the server sends a pump's cells before its fells); a removal no fell claims (leaf decay, a lone log) remeshes after it.</summary>
    public const float TreeFellCellGraceSeconds = 0.25f;

    // --- Reactive tree growth (TreeGrowthWriter) ---
    // Node cap of a grown tree (graph nodes only, never shells); it also bounds the
    // TreeGraph.FromWorld rebuild walk. Kept well under the fell's wood cap so a grown tree's
    // wood, shells included, still fells whole
    public const int TreeGrowNodeCap = 512;
    // Growth pulses one grow call may run at most
    public const int TreeGrowMaxPulsesPerCall = 256;

    // --- Leaf decay (LeafDecayManager) ---
    // Leaf decay simulation: one tick every LeafDecayTickSeconds, like the fluid tick, at most
    // MaxLeafDecayTicksPerFrame of them in a frame; leftover time is dropped so a hitch never
    // turns into a spiral of catch-up ticks
    public const float LeafDecayTickSeconds = 0.25f;
    public const int MaxLeafDecayTicksPerFrame = 2;
    // Leaf and tree-wood cells one decay tick processes per frame at most (the tick start drops
    // the air of a scheduled box with one read each). A tick's cells are walked in per-frame
    // slices until the next tick; a leaf scans its cluster's tip offsets best first, which stops
    // at the first live tip on an intact leaf but reads every offset on a doomed one, so this
    // stays well under the fluid budget.
    public const int MaxLeafDecayCellsPerFrame = 512;
    // Leaf decays plus orphaned-wood crumbles one tick may perform. The rest re-queue for the
    // next tick, so a ~300-leaf oak crown dissolves over ~8 ticks (about 2 s) instead of
    // vanishing in one frame.
    public const int LeafDecayMaxRemovalsPerTick = 40;
    // Ceiling on cells queued for the next decay tick, only a memory bound: ScheduleBox stops
    // adding once it is reached, and a stale leaf left behind waits for the next nearby edit.
    // It must hold a whole felled tree's box (the largest worldgen tree's reach on every side,
    // grown by the schedule reach, ~132k cells today for the stone pine and the palm) with room
    // to spare, or a fell would silently skip the far side of its crown.
    public const int MaxLeafDecayBacklogCells = 1 << 18;

    // --- Ash fertilizer (ItemUseAction.Grow): growth pulses one use of ash adds to the
    // aimed tree, spent from the stack ---
    public const int AshGrowthPulses = 3;

    // --- Item drops (DropManager.MergeAndExpire), authoritative side only ---
    // Loose drops of the same id within DropMergeRadius blocks merge into one pile carrying their summed count, with no
    // cap; the pass runs every DropMergeIntervalSeconds, often enough that copies bunch up as they land
    public const float DropMergeRadius = 1.25f;
    public const float DropMergeIntervalSeconds = 0.2f;

    // A felled tree's loot lies in one pile per kind; blocks that came down further apart than this start another
    public const float FellPileReachBlocks = 8f;

    // A loose drop nobody took vanishes after this long (a drop with its own instance data, a tool or a piece of gear,
    // and one stuck in something never expire)
    public const float DropDespawnSeconds = 300f;

    // --- Saplings (SaplingManager): a planted sapling grows one pulse at a time until its
    // species' maturity step, one pulse per SaplingPulseSeconds jittered by SaplingPulseJitter ---
    public const float SaplingPulseSeconds = 6f;
    public const float SaplingPulseJitter = 0.5f;

    // --- Random ticks (RandomTickManager): every RandomTickSeconds each loaded chunk within
    // RandomTickChunkRadius chunks of a player (the streaming focus) that holds a
    // random-ticking block runs RandomTickCellsPerChunk random cells' behaviors (a cell is drawn with
    // replacement, so one cell is ticked about every 4096 / 12 / 4 = 85 s on average). At most
    // MaxRandomTicksPerFrame ticks run in a frame and leftover time is dropped, so a hitch never
    // turns into a spiral of catch-up ticks ---
    public const float RandomTickSeconds = 0.25f;
    public const int RandomTickCellsPerChunk = 12;
    public const int MaxRandomTicksPerFrame = 2;
    public const int RandomTickChunkRadius = 8;
    public const int RandomTickChunkRadiusSq = RandomTickChunkRadius * RandomTickChunkRadius;

    // Dirt (randomTick "soak") with its target fluid directly above it and at least this many cells of
    // it in its 26-neighborhood (faces, edges and corners alike) turns to mud on its random tick
    public const int MudWaterNeighbors = 2;

    // The longest a hanging plant (randomTick "growDown", the vines) grows itself by random ticks:
    // a strand already this many cells long stops, so a vine over a chasm never reaches the floor
    public const int VineMaxHangLength = 16;

    // A salt flat (randomTick "growCrust") grows a crust on this share of a cell's random ticks, and only with at most this
    // many crusts in the eight cells round it: with a pan's two to five hundred cells, a crust or two a minute while a
    // player is near, so one scraped bare has its worldgen share again after about half an hour
    public const float CrustGrowChance = 1f / 150f;
    public const int CrustMaxNeighbors = 1;

    // The farthest over itself a block may heat water (its JSON "heatsWater", HotWater): the mesher sees one chunk under
    // its own, so it must stay under a chunk's height
    public const int HeatsWaterReachLimit = 8;
}
