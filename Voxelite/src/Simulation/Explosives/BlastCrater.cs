using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Wheels;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation.Explosives;

/// <summary>
/// The hole one <see cref="Blast"/> makes: <see cref="Clear"/> takes the blocks of its sphere, and <see cref="Settle"/>
/// tells the world around it (the remesh, loose sand, water, leaves), once whatever is loose has been flung. Fluid cells
/// are left standing, since clearing them would only be undone by the hundreds of sources around the crater; the water
/// around the blast is scheduled so it floods the hole instead. Unbreakable blocks are left standing too. Main thread.
/// </summary>
internal sealed class BlastCrater(Blast blast, ChunkManager chunks, DropManager drops, Random random)
{
    private readonly Vector3 _min = (blast.Center - new Vector3(blast.Radius)).Floor();
    private readonly Vector3 _max = (blast.Center + new Vector3(blast.Radius)).Floor();
    private readonly HashSet<Vector3> _touchedChunks = [];
    private readonly List<(Vector3 Cell, ushort Id)> _leaves = [];
    private readonly List<(Vector3 Cell, ushort Id, byte State)> _broken = [];
    // The far halves of two-cell blocks and the rest of big wheels, which may stand outside the sphere
    private readonly List<Vector3> _partners = [];

    /// <summary>
    /// Clears the sphere, dropping what each block would leave a miner (a natural one only at
    /// <see cref="ExplosionConfig.BlastDropChance"/>). A dry explosive caught in it (<paramref name="chargeAt"/> of its id and
    /// cell) is handed to <paramref name="setOff"/> (its cell's center, its id and its charge) instead of being broken, so
    /// blasts chain; a submerged one just clears.
    /// </summary>
    // Compiled for speed at once, like the loops below: a session's first blast would otherwise walk its thousands of cells
    // in unoptimized code, a hitch of its own
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Clear(Func<ushort, Vector3, ExplosiveProfile?> chargeAt, Action<Vector3, ushort, ExplosiveProfile> setOff)
    {
        var firstDrop = drops.Drops.Count;
        var radiusSq = blast.Radius * blast.Radius;
        for (var x = (int)_min.X; x <= (int)_max.X; x++)
        for (var y = (int)_min.Y; y <= (int)_max.Y; y++)
        for (var z = (int)_min.Z; z <= (int)_max.Z; z++)
        {
            var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            if (Vector3.DistanceSquared(center, blast.Center) <= radiusSq) ClearCell(x, y, z, center, chargeAt, setOff);
        }

        PopUnsupported();
        drops.HeapSince(firstDrop, MathF.Max(1f, blast.Radius * ExplosionConfig.LootPileShare));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void ClearCell(int x, int y, int z, Vector3 center, Func<ushort, Vector3, ExplosiveProfile?> chargeAt,
        Action<Vector3, ushort, ExplosiveProfile> setOff)
    {
        var existing = chunks.GetBlockGlobal(x, y, z);
        if (existing == 0 || BlockType.IsFluid(existing) || chunks.IsUnbreakableAt(existing, x, y, z)) return;
        var chunkPos = VoxelCoords.ChunkPosOf(x, y, z);
        if (!chunks.Chunks.TryGetValue(chunkPos, out var chunk)) return;

        // The blast clears the state byte with the block, so a player-built pile's
        // count is read first or its loot falls back to the worldgen hash.
        var cell = new Vector3(x, y, z);
        var state = chunks.GetStateGlobal(x, y, z);
        var removed = chunk.ClearBlockAt(cell);
        if (removed == 0) return;

        // A blasted player build stops counting as placed with the block gone (and always drops, below)
        var placed = chunks.IsPlayerPlaced(x, y, z);
        chunks.UnmarkPlayerPlaced(x, y, z);
        _touchedChunks.Add(chunkPos);

        // Half a two-cell block takes its other half with it, even one just outside the sphere
        if (TallBlock.TryClearPartner(chunks, removed, state, cell, out var partner)) TakePartner(partner);

        // Any cell of a big wheel takes the rest of it, wherever that stands, and what is dropped is the wheel
        var dropped = removed;
        var droppedState = state;
        if (WheelCells.TryClearRest(chunks, removed, state, cell, out var rest, out var wheel))
        {
            foreach (var part in rest) TakePartner(part);
            dropped = wheel;
            droppedState = 0;
        }

        if (TreeGenerator.IsLeaf(removed)) _leaves.Add((cell, removed));

        if (chargeAt(removed, cell) is { } charge && !IsSubmerged(chunks, x, y, z))
        {
            setOff(center, removed, charge);
            return;
        }

        _broken.Add((cell, removed, state));
        // Same loot a mined block would leave (stone drops its pebbles): always for a player's build, and for the
        // share of the ground a blast does not scatter
        if (dropped != 0 && (placed || random.NextSingle() < ExplosionConfig.BlastDropChance))
            DropBlasted(dropped, droppedState, cell);
    }

    private void TakePartner(Vector3 cell)
    {
        _touchedChunks.Add(VoxelCoords.ChunkPosOf(cell));
        _partners.Add(cell);
    }

    // Pebbles, torches and their kind need support: pop survivors left hanging where the
    // blast took their holder away - the ground under a floor block, the wall behind a wall
    // torch (see BlockSupport). The blast box grown by one holds every cell a blasted cell
    // could have held up, and the scan runs after all clearing, bottom-up, so a block found
    // against air genuinely lost its support (or was already floating). A popped block's own
    // dependents follow it (a vine hanging below a popped vine cell), wherever they hang.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void PopUnsupported()
    {
        if (_touchedChunks.Count == 0) return;
        for (var x = (int)_min.X - 1; x <= (int)_max.X + 1; x++)
        for (var z = (int)_min.Z - 1; z <= (int)_max.Z + 1; z++)
        for (var y = (int)_min.Y - 1; y <= (int)_max.Y + 1; y++)
            PopIfUnsupported(x, y, z);
        // A partner cleared just outside the box held up its own neighbors
        foreach (var partner in _partners)
            PopAround(partner);
    }

    /// <summary>
    /// Pops the support-fragile block at (x, y, z) with its loot when the cell holding it up (see
    /// <see cref="BlockSupport"/>) is loaded and empty, then, the same way, every neighbor that block
    /// held up in turn, so a hanging chain falls whole. Air, a block that needs no support, one its site still
    /// locks and a support in an unloaded chunk are left alone.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void PopIfUnsupported(int x, int y, int z)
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
        _touchedChunks.Add(chunkPos);
        var partnerCleared = TallBlock.TryClearPartner(chunks, standing, standingState, cell, out var partner);
        if (partnerCleared) _touchedChunks.Add(VoxelCoords.ChunkPosOf(partner));

        DropBlasted(standing, standingState, cell);

        PopAround(cell);
        if (partnerCleared) PopAround(partner);
    }

    private void PopAround(Vector3 cell)
    {
        for (var face = 0; face < 6; face++)
        {
            var next = cell + Chunk.CubeFaces[face].normal;
            PopIfUnsupported((int)next.X, (int)next.Y, (int)next.Z);
        }
    }

    // What a cleared cell leaves, like a mined block: either half of a two-cell block drops the block once, with the
    // upgrades its state carries (the other half was cleared with it, TallBlock.TryClearPartner)
    private void DropBlasted(ushort removed, byte state, Vector3 cell)
    {
        var dropped = TallBlock.LowerOf(removed);
        drops.SpawnLoot(dropped, cell, DropManager.PileCount(dropped, state), DropManager.PileSecondary(dropped, state), state);
    }

    /// <summary>The world around the hole answers to it: the chunks remesh, sand above comes down, water beside pours in,
    /// leaves notice the wood they lost, and what broke is seen falling apart.</summary>
    public void Settle(FluidManager fluids, FallingBlockManager falling, LeafParticleSystem? leaves,
        LeafDecayManager? leafDecay, BlockCrumbles? crumbles)
    {
        // Remeshed once each, however many of its cells went
        foreach (var chunkPos in _touchedChunks)
        {
            if (chunks.Chunks.TryGetValue(chunkPos, out var chunk))
                chunk.RemeshAfterBatchEdit(chunks);
        }

        // Sand above the crater loses its support with it: sweep bottom-up over the blast box
        // plus one layer, so stacked columns come down in order
        for (var x = (int)_min.X; x <= (int)_max.X; x++)
        for (var z = (int)_min.Z; z <= (int)_max.Z; z++)
            falling.CheckColumn(chunks, fluids, x, z, (int)_min.Y, (int)_max.Y + 1);
        foreach (var partner in _partners)
            falling.Disturb(chunks, fluids, (int)partner.X, (int)partner.Y, (int)partner.Z);

        // One box for the whole blast, grown by a block so the water just outside it notices
        fluids.ScheduleBox(_min - Vector3.One, _max + Vector3.One);
        // ...and the water beside what came down with it further out
        foreach (var partner in _partners)
        {
            fluids.ScheduleAround(partner);
            leafDecay?.ScheduleAround(partner);
        }

        // The leaves of every blasted tip, and the wood orphaned by a blasted trunk: the manager grows
        // the box by its own reach
        leafDecay?.ScheduleBox(_min, _max);

        crumbles?.Blast(_broken, blast.Center, blast.Radius);
        if (_leaves.Count > 0)
            leaves?.BurstCells(_leaves, ParticleConfig.LeafParticleBurstBlast, columns: chunks.ColumnSource);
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
}
