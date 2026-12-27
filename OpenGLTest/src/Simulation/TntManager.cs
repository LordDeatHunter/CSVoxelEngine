using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Wheels;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation;

/// <summary>
/// Owns the live primed TNT: spawns cubes where firestarter strikes and blasts light TNT,
/// ticks their fuses, and detonates them. A blast clears a sphere of blocks (each dropping what mining it would only at
/// <see cref="TntConfig.BlastDropChance"/>) and primes any dry TNT caught in it, so blasts chain; submerged TNT just
/// clears. The player itself is never harmed, only shoved: everything loose in range is flung away from the center
/// (<see cref="BlastImpulse"/>). Main thread only.
/// </summary>
public class TntManager(Random? random = null)
{
    // Rolls which cleared blocks drop (the authoritative side's; a client never detonates)
    private readonly Random _random = random ?? new Random();

    /// <summary>Blast radius in blocks, measured from the primed cube's center.</summary>
    public const float BlastRadius = 4f;

    /// <summary>Fuse for a cube lit by hand (a firestarter, or breaking it): a short real fuse, long enough to walk out
    /// of the blast, short enough that a lit cube does not loiter. <see cref="PrimedTnt.WhiteFlash"/> ramps its
    /// strobe over whatever the fuse is, so it still reads at this length.</summary>
    public const float PlayerFuseSeconds = 3f;

    /// <summary>Fuse for a cube lit by another blast, so chains go off promptly.</summary>
    public const float ChainFuseSeconds = 0.5f;

    private readonly List<PrimedTnt> _primed = [];
    // Spawned while iterating _primed (chained TNT), each with the shove of the blast that lit it;
    // drained after the tick
    private readonly List<(Vector3 Position, ushort BlockId, Vector3 Impulse)> _pendingSpawns = [];
    // Centers of the blasts of the last Update, for the world's camera shake
    private readonly List<Vector3> _blasts = [];

    public IReadOnlyList<PrimedTnt> Primed => _primed;

    /// <summary>The center of every blast the last <see cref="Update"/> set off, in detonation order;
    /// valid until the next one. The world shakes the local camera by them (<see cref="AmbientEffects.ShakeForBlast"/>).</summary>
    public IReadOnlyList<Vector3> Blasts => _blasts;

    /// <summary>Raised with the cube's center whenever a fuse is lit here (<see cref="Spawn"/>): the world hisses
    /// there. Never raised for a client's mirrored cubes.</summary>
    public Action<Vector3>? Lit { get; set; }

    /// <summary>Shows the blocks a blast takes falling apart; null (a bare simulation) shows nothing.</summary>
    internal BlockCrumbles? Crumbles { get; set; }

    /// <summary>
    /// Primes a cube at the center of the cell the block occupied. The cube carries
    /// <paramref name="blockId"/> so it renders as the block that primed, and burns for
    /// <paramref name="fuseSeconds"/> (<see cref="PlayerFuseSeconds"/> when lit by hand,
    /// <see cref="ChainFuseSeconds"/> when lit by a blast).
    /// </summary>
    public void Spawn(Vector3 blockPosition, ushort blockId, float fuseSeconds)
    {
        _primed.Add(new PrimedTnt(blockPosition + new Vector3(0.5f), blockId, fuseSeconds));
        Lit?.Invoke(blockPosition + new Vector3(0.5f));
    }

    /// <summary>
    /// A multiplayer client replaces its cubes with the server's (see <see cref="PrimedTnt.Mirror"/>).
    /// Only a client calls this, and it never calls <see cref="Update"/>, so a mirror never falls
    /// or detonates here.
    /// </summary>
    /// <summary>Resumes a cube a save held mid-fuse (<see cref="Saves.InFlightSaves"/>): it burns and blasts like any
    /// other.</summary>
    internal void AddRestored(PrimedTnt cube) => _primed.Add(cube);

    internal void ReplaceMirrors(IEnumerable<PrimedTnt> mirrors)
    {
        _primed.Clear();
        _primed.AddRange(mirrors);
    }

    /// <summary>Burns every mirror's fuse down and moves it on between server snapshots, so the flash keeps its
    /// pace and a shoved cube glides (<see cref="PrimedTnt.AnimateMirror"/>); no detonation.</summary>
    internal void AnimateMirrors(float deltaTime, ChunkManager? chunks)
    {
        foreach (var tnt in _primed)
            tnt.AnimateMirror(deltaTime, chunks);
    }

    /// <summary>
    /// Pops the support-fragile block at (x, y, z) with its loot when the cell holding it up (see
    /// <see cref="BlockSupport"/>) is loaded and empty, then, the same way, every neighbor that block
    /// held up in turn, so a hanging chain falls whole. Air, a block that needs no support, one its site still
    /// locks and a support in an unloaded chunk are left alone.
    /// </summary>
    private static void PopIfUnsupported(ChunkManager chunks, DropManager drops, HashSet<Vector3> touchedChunks,
        int x, int y, int z)
    {
        var standing = chunks.GetBlockGlobal(x, y, z);
        if (standing == 0) return;
        var standingState = chunks.GetStateGlobal(x, y, z);
        var cell = new Vector3(x, y, z);
        if (!BlockSupport.TryGetSupportCell(standing, standingState, cell, out var support)) return;
        if (chunks.IsUnbreakableAt(standing, x, y, z)) return;

        // Support in an unloaded chunk reads as air: leave those alone.
        int sx = (int)support.X, sy = (int)support.Y, sz = (int)support.Z;
        if (!chunks.Chunks.TryGetValue(VoxelCoords.WorldToChunk(sx), VoxelCoords.WorldToChunk(sy),
                VoxelCoords.WorldToChunk(sz), out _)) return;
        if (chunks.GetBlockGlobal(sx, sy, sz) != 0) return;

        var chunkPos = VoxelCoords.ChunkPosOf(x, y, z);
        if (!chunks.Chunks.TryGetValue(chunkPos, out var chunk)) return;
        if (chunk.ClearBlockAt(cell) == 0) return;
        chunks.UnmarkPlayerPlaced(x, y, z);
        touchedChunks.Add(chunkPos);
        var partnerCleared = TallBlock.TryClearPartner(chunks, standing, standingState, cell, out var partner);
        if (partnerCleared) touchedChunks.Add(VoxelCoords.ChunkPosOf(partner));

        DropBlasted(drops, standing, standingState, cell);

        PopAround(chunks, drops, touchedChunks, cell);
        if (partnerCleared) PopAround(chunks, drops, touchedChunks, partner);
    }

    private static void PopAround(ChunkManager chunks, DropManager drops, HashSet<Vector3> touchedChunks, Vector3 cell)
    {
        for (var face = 0; face < 6; face++)
        {
            var next = cell + Chunk.CubeFaces[face].normal;
            PopIfUnsupported(chunks, drops, touchedChunks, (int)next.X, (int)next.Y, (int)next.Z);
        }
    }

    // What a cleared cell leaves, like a mined block: either half of a two-cell block drops the block once, with the
    // upgrades its state carries (the other half was cleared with it, TallBlock.TryClearPartner)
    private static void DropBlasted(DropManager drops, ushort removed, byte state, Vector3 cell)
    {
        var dropped = TallBlock.LowerOf(removed);
        drops.SpawnLoot(dropped, cell,
            DropManager.PileCount(dropped, state),
            DropManager.PileSecondary(dropped, state),
            state);
    }

    /// <summary>
    /// Whether the cell touches fluid on any face, in which case its fuse is wet and it
    /// clears instead of priming. Unloaded neighbors read as absent, never as contact.
    /// </summary>
    public static bool IsSubmerged(ChunkManager chunks, int x, int y, int z)
    {
        return (chunks.TryGetCell(x + 1, y, z, out var id, out _) && BlockType.IsFluid(id))
            || (chunks.TryGetCell(x - 1, y, z, out id, out _) && BlockType.IsFluid(id))
            || (chunks.TryGetCell(x, y + 1, z, out id, out _) && BlockType.IsFluid(id))
            || (chunks.TryGetCell(x, y - 1, z, out id, out _) && BlockType.IsFluid(id))
            || (chunks.TryGetCell(x, y, z + 1, out id, out _) && BlockType.IsFluid(id))
            || (chunks.TryGetCell(x, y, z - 1, out id, out _) && BlockType.IsFluid(id));
    }

    public void Update(float deltaTime, ChunkManager chunks, DropManager drops,
        FluidManager fluids, FallingBlockManager falling, LeafParticleSystem? leaves = null,
        LeafDecayManager? leafDecay = null)
    {
        _blasts.Clear();
        foreach (var tnt in _primed)
            tnt.Update(deltaTime, chunks);

        // Detonate after every fuse has ticked so a chained spawn never ticks twice in one frame
        for (var i = _primed.Count - 1; i >= 0; i--)
        {
            if (!_primed[i].IsDue) continue;
            var at = _primed[i].Position;
            _primed.RemoveAt(i);
            Detonate(at, chunks, drops, fluids, falling, leaves, leafDecay);
        }

        foreach (var (position, blockId, impulse) in _pendingSpawns)
        {
            var chained = new PrimedTnt(position, blockId, ChainFuseSeconds);
            chained.Push(impulse);
            _primed.Add(chained);
        }
        _pendingSpawns.Clear();
    }

    /// <summary>
    /// Clears a sphere of blocks around <paramref name="center"/> (TNT blocks are primed instead
    /// of destroyed, so blasts chain; everything else drops like a mined block), remeshing each
    /// touched chunk once. Fluid cells
    /// are left standing — clearing them would only be undone by the hundreds of sources around
    /// the crater — and the water around the blast is scheduled so it floods the hole instead.
    /// Unbreakable blocks are left standing too.
    /// </summary>
    private void Detonate(Vector3 center, ChunkManager chunks, DropManager drops,
        FluidManager fluids, FallingBlockManager falling, LeafParticleSystem? leaves, LeafDecayManager? leafDecay)
    {
        _blasts.Add(center);
        var radius = BlastRadius;
        var radiusSq = radius * radius;
        var touchedChunks = new HashSet<Vector3>();
        List<(Vector3 Cell, ushort Id)>? blastedLeaves = null;
        List<(Vector3 Cell, ushort Id, byte State)> broken = [];
        List<Vector3>? clearedPartners = null;

        var min = (center - new Vector3(radius)).Floor();
        var max = (center + new Vector3(radius)).Floor();

        for (var x = (int)min.X; x <= (int)max.X; x++)
        for (var y = (int)min.Y; y <= (int)max.Y; y++)
        for (var z = (int)min.Z; z <= (int)max.Z; z++)
        {
            var cellCenter = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            if (Vector3.DistanceSquared(cellCenter, center) > radiusSq) continue;
            var existing = chunks.GetBlockGlobal(x, y, z);
            if (existing == 0) continue;

            // A blast cannot clear water: it would refill within a tick or two anyway, and a
            // dry crater under the sea would flood from every side at once. An unbreakable block
            // survives the blast (ClearBlockAt would refuse it anyway)
            if (BlockType.IsFluid(existing) || chunks.IsUnbreakableAt(existing, x, y, z)) continue;

            var chunkPos = VoxelCoords.ChunkPosOf(x, y, z);
            if (!chunks.Chunks.TryGetValue(chunkPos, out var chunk)) continue;

            // The blast clears the state byte with the block, so a player-built pile's
            // count is read first or its loot falls back to the worldgen hash.
            var standingState = chunks.GetStateGlobal(x, y, z);
            var removedState = standingState;
            var removed = chunk.ClearBlockAt(new Vector3(x, y, z));
            if (removed == 0) continue;

            // A blasted player build stops counting as placed with the block gone (and always drops, below)
            var placed = chunks.IsPlayerPlaced(x, y, z);
            chunks.UnmarkPlayerPlaced(x, y, z);
            touchedChunks.Add(chunkPos);

            // Half a two-cell block takes its other half with it, even one just outside the sphere
            if (TallBlock.TryClearPartner(chunks, removed, removedState, new Vector3(x, y, z), out var partner))
            {
                touchedChunks.Add(VoxelCoords.ChunkPosOf(partner));
                (clearedPartners ??= []).Add(partner);
            }

            // Any cell of a big wheel takes the rest of it, wherever that stands, and what is dropped is the wheel
            var dropped = removed;
            if (WheelCells.TryClearRest(chunks, removed, removedState, new Vector3(x, y, z), out var rest, out var wheel))
            {
                foreach (var cell in rest) touchedChunks.Add(VoxelCoords.ChunkPosOf(cell));
                (clearedPartners ??= []).AddRange(rest);
                dropped = wheel;
                removedState = 0;
            }

            if (leaves != null && TreeGenerator.IsLeaf(removed))
            {
                blastedLeaves ??= [];
                blastedLeaves.Add((new Vector3(x, y, z), removed));
            }

            if (BlockType.ById[removed]?.OnBreak == BlockBreakAction.PrimeTnt
                && !IsSubmerged(chunks, x, y, z))
            {
                // Deferred: the live list is being iterated further up the call stack. The cube is
                // flung like everything else the blast reaches
                _pendingSpawns.Add((cellCenter, removed, BlastImpulse.At(center, cellCenter, radius)));
                continue;
            }

            broken.Add((new Vector3(x, y, z), removed, standingState));
            if (dropped != 0 && (placed || _random.NextSingle() < TntConfig.BlastDropChance))
            {
                // Same loot a mined block would leave (stone drops its pebbles): always for a player's build, and for the
                // share of the ground a blast does not scatter
                DropBlasted(drops, dropped, removedState, new Vector3(x, y, z));
            }
        }

        // Pebbles, torches and their kind need support: pop survivors left hanging where the
        // blast took their holder away - the ground under a floor block, the wall behind a wall
        // torch (see BlockSupport). The blast box grown by one holds every cell a blasted cell
        // could have held up, and the scan runs after all clearing, bottom-up, so a block found
        // against air genuinely lost its support (or was already floating). A popped block's own
        // dependents follow it (a vine hanging below a popped vine cell), wherever they hang.
        if (touchedChunks.Count > 0)
        {
            for (var x = (int)min.X - 1; x <= (int)max.X + 1; x++)
            for (var z = (int)min.Z - 1; z <= (int)max.Z + 1; z++)
            for (var y = (int)min.Y - 1; y <= (int)max.Y + 1; y++)
                PopIfUnsupported(chunks, drops, touchedChunks, x, y, z);
            // A partner cleared just outside the box held up its own neighbors
            foreach (var partner in clearedPartners ?? [])
                PopAround(chunks, drops, touchedChunks, partner);
        }

        // Everything loose in range is flung away from the center: the other primed TNT, the drops
        // (this blast's own loot included, so it flies out of the crater) and the falling cubes
        // already in the air. Before the sweep below, so sand this blast undermines falls straight
        // and rebuilds instead of scattering. The world shoves the players and mobs (Blasts).
        foreach (var other in _primed)
            other.Push(BlastImpulse.At(center, other.Position, radius));
        drops.ApplyBlastImpulse(center, radius);
        foreach (var block in falling.Falling)
            block.Push(BlastImpulse.At(center, block.Position, radius));

        foreach (var chunkPos in touchedChunks)
        {
            if (chunks.Chunks.TryGetValue(chunkPos, out var chunk))
                chunk.RemeshAfterBatchEdit(chunks);
        }

        // Sand above the crater loses its support with it: sweep bottom-up over the blast box
        // plus one layer, so stacked columns come down in order
        for (var x = (int)min.X; x <= (int)max.X; x++)
        for (var z = (int)min.Z; z <= (int)max.Z; z++)
            falling.CheckColumn(chunks, fluids, x, z, (int)min.Y, (int)max.Y + 1);
        foreach (var partner in clearedPartners ?? [])
            falling.Disturb(chunks, fluids, (int)partner.X, (int)partner.Y, (int)partner.Z);

        // One box for the whole blast, grown by a block so the water just outside it notices
        fluids.ScheduleBox(min - Vector3.One, max + Vector3.One);
        // ...and the water beside what came down with it further out
        foreach (var partner in clearedPartners ?? [])
        {
            fluids.ScheduleAround(partner);
            leafDecay?.ScheduleAround(partner);
        }

        // The leaves of every blasted tip, and the wood orphaned by a blasted trunk: the manager grows
        // the box by its own reach
        leafDecay?.ScheduleBox(min, max);

        Crumbles?.Blast(broken, center, radius);
        if (blastedLeaves != null)
            leaves?.BurstCells(blastedLeaves, ParticleConfig.LeafParticleBurstBlast, columns: chunks.ColumnSource);
    }
}
