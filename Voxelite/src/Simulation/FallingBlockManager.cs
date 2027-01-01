using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Simulation;

/// <summary>
/// Owns gravity-affected blocks: topples a <c>falls</c> block into a <see cref="FallingBlock"/>
/// entity when its support goes away, ticks the live cubes, and writes rested ones back as
/// blocks (or drops them as items when the landing cell is taken). Main thread only.
/// </summary>
public class FallingBlockManager
{
    private readonly List<FallingBlock> _falling = [];
    private readonly List<FallingBlockLanding> _landings = [];
    private readonly FallingCascade _cascade;
    private readonly FallingCubeShow _show = new();

    public FallingBlockManager() => _cascade = new FallingCascade(this);

    public IReadOnlyList<FallingBlock> Falling => _falling;

    /// <summary>The collapse under way, for tests.</summary>
    internal FallingCascade Cascade => _cascade;

    /// <summary>The cubes to draw: the live ones the chunk meshes have let go of, and the landed ones they have not taken
    /// in yet (<see cref="FallingCubeShow"/>).</summary>
    public IReadOnlyList<FallingBlock> Drawn => _show.Drawn;

    /// <summary>
    /// Pops the support-fragile blocks an emptied cell (x, y, z) was holding up; the world wires it to
    /// <c>BlockEditor.PopUnsupportedAt</c>. Null in the headless tests, which pop nothing.
    /// </summary>
    internal System.Action<int, int, int>? PopUnsupported { get; set; }

    /// <summary>Hurts whoever a cube came down on, called for each cube right after its step; the world wires it to
    /// <see cref="FallingBlockStrikes"/> on the authoritative side.</summary>
    internal System.Action<FallingBlock>? Strike { get; set; }

    /// <summary>
    /// Every cube the last <see cref="Update"/> wrote back as a block, with how far it fell and whether
    /// it settled under water; valid until the next one. The world raises the settling dust from it
    /// (<see cref="GroundDust.LandBlock"/>), except on a headless server.
    /// </summary>
    public IReadOnlyList<FallingBlockLanding> Landings => _landings;

    /// <summary>Whether any live cube's body touches the world cell (x, y, z).</summary>
    public bool OverlapsAny(int x, int y, int z)
    {
        foreach (var block in _falling)
            if (block.OverlapsCell(x, y, z))
                return true;
        return false;
    }

    /// <summary>
    /// Starts a cube at the center of the cell the block occupied. The cube carries
    /// <paramref name="blockId"/> so it renders as the block that toppled. Returns the cube
    /// so <see cref="TryTopple"/> can flag chain collapses.
    /// </summary>
    public FallingBlock Spawn(Vector3 blockPosition, ushort blockId)
    {
        var block = new FallingBlock(blockPosition + new Vector3(0.5f), blockId);
        _falling.Add(block);
        return block;
    }

    /// <summary>Resumes a cube a save held mid-fall (<see cref="Saves.InFlightSaves"/>): it falls and lands like any
    /// other.</summary>
    internal void AddRestored(FallingBlock cube) => _falling.Add(cube);

    /// <summary>
    /// A multiplayer client replaces its cubes with the server's mirrors (each kept by network id and set to the
    /// server's snapshot). Only a client calls this, and it never calls <see cref="Update"/>, so a mirror never lands
    /// here; <see cref="AnimateMirrors"/> moves it on between snapshots, it is drawn, it shoves the client's player and
    /// it still blocks a placement into its cell (<see cref="OverlapsAny"/>).
    /// </summary>
    internal void ReplaceMirrors(IEnumerable<FallingBlock> mirrors)
    {
        _falling.Clear();
        _falling.AddRange(mirrors);
    }

    /// <summary>Moves every mirrored cube on by its own physics between server snapshots (a client's frame), so it
    /// glides instead of stepping at the snapshot rate.</summary>
    internal void AnimateMirrors(float deltaTime, ChunkManager chunks)
    {
        foreach (var block in _falling)
        {
            // Over an unloaded chunk a mirror holds where the server put it rather than falling through the void
            var (x, y, z) = block.Position.BlockCell();
            if (chunks.ChunkAt(x, y, z) != null) block.Update(deltaTime, chunks);
        }
        _show.Refresh(deltaTime, _falling);
    }

    /// <summary>A client's cell update wrote a mirrored cube of <paramref name="blockId"/> back at
    /// <paramref name="cell"/>: a stand-in is drawn there until the chunk's mesh holds the block, as for a cube that lands
    /// in this world.</summary>
    internal void ShowLanded(Chunk chunk, Vector3 cell, ushort blockId) =>
        _show.Land(new FallingBlock(cell + new Vector3(0.5f), blockId), chunk, cell);

    /// <summary>
    /// Moves every live cube and writes the rested ones back as blocks. The chunks this edits rebuild on the mesh workers,
    /// once each for the whole frame (<see cref="ChunkManager.DeferRemesh"/>), never here.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, FluidManager fluids)
    {
        using var edits = chunks.DeferRemesh();
        _landings.Clear();
        // Ascending, because a toppled column is stored bottom-up: the lowest cube is written
        // back as a block before the one above it moves for this frame, so each cube lands on
        // a real support. Iterating top-first let every cube fall a frame into the cell below,
        // which sank a tall column until the top cube popped out as a drop.
        for (var i = 0; i < _falling.Count; i++)
        {
            var block = _falling[i];
            block.Update(deltaTime, chunks);
            Strike?.Invoke(block);

            // Wedged somewhere physics cannot free it from: break it into its usual drops
            // rather than hovering forever
            if (!block.IsSettled && block.IsStuck)
            {
                _falling.RemoveAt(i);
                var cell = block.Position.Floor();
                drops.SpawnLoot(block.BlockId, cell);
                i--; // the cube after this one shifted down into its slot
                continue;
            }

            if (!block.IsSettled) continue;

            _falling.RemoveAt(i);
            Settle(block, chunks, drops, fluids);
            i--; // the cube after this one shifted down into its slot
        }

        _cascade.Update(deltaTime, chunks, fluids);
        _show.Refresh(deltaTime, _falling);
    }

    /// <summary>
    /// The block at (x, y, z) was just broken, swapped or placed: topples it or the falls block above it when nothing
    /// holds it any more, and wakes the ones beside and under it, which topple in their turn when they hang free
    /// (<see cref="FallingCascade"/>).
    /// </summary>
    public void Disturb(ChunkManager chunks, FluidManager fluids, int x, int y, int z)
    {
        using var edits = chunks.DeferRemesh();
        TryTopple(chunks, fluids, x, y, z);
        TryTopple(chunks, fluids, x, y + 1, z);
        _cascade.WakeAround(chunks, x, y, z);
    }

    /// <summary>
    /// Topples the <c>falls</c> block at (x, y, z) when the cell below it is loaded and not
    /// solid — fluids never support, so sand sinks through water. Unloaded cells read as air,
    /// so anything touching unloaded space is left alone rather than poured into the void.
    /// Returns whether a cube was spawned. The cells above are toppled bottom-up in the same
    /// batch, so a whole column comes down one cube at a time; when the batch holds more than
    /// one cube every member is flagged <see cref="FallingBlock.ChainCollapse"/>, so the
    /// column stacks on sand and rebuilds instead of avalanching. A lone grain keeps the
    /// default and slides. Every cell left empty wakes the falls blocks around it (<see cref="FallingCascade"/>).
    /// </summary>
    public bool TryTopple(ChunkManager chunks, FluidManager fluids, int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || !BlockType.IsFalling(id))
            return false;
        if (!chunks.TryGetCell(x, y - 1, z, out var below, out _) || BlockType.IsSolid(below))
            return false;

        using var edits = chunks.DeferRemesh();
        List<FallingBlock>? batch = null;
        var cy = y;
        while (true)
        {
            if (!chunks.TryGetCell(x, cy, z, out var curId, out _) || !BlockType.IsFalling(curId))
                break;
            // Below the base this repeats the entry check; above it the cell was just freed
            // by the iteration below, which is what lets the column come down together.
            // A level that is still supported stays put and caps the batch.
            if (!chunks.TryGetCell(x, cy - 1, z, out var curBelow, out _) || BlockType.IsSolid(curBelow))
                break;

            var cell = new Vector3(x, cy, z);
            if (!chunks.Chunks.TryGetValue(x >> Chunk.SizeShift, cy >> Chunk.SizeShift, z >> Chunk.SizeShift,
                    out var chunk)) break;
            if (!chunk.RemoveBlockAt(cell, chunks)) break;

            batch ??= [];
            var cube = Spawn(cell, curId);
            batch.Add(cube);
            _show.Leave(cube, chunk);

            // Water beside or above the freed cell pours into it on the next fluid tick
            fluids.ScheduleAround(cell);

            cy++;
        }

        if (batch == null) return false;

        for (var wy = y; wy < cy; wy++)
            _cascade.WakeAround(chunks, x, wy, z);

        // What the toppled cells held up (a torch on top, a wall torch on a side) would float
        // where the cube used to be: pop it like a mined holder
        if (PopUnsupported != null)
            for (var py = y; py < cy; py++)
                PopUnsupported(x, py, z);

        if (batch.Count > 1)
            foreach (var block in batch)
                block.ChainCollapse = true;
        return true;
    }

    /// <summary>
    /// Topples bottom-up over a column span, so a blast or felling that took out several
    /// blocks drops every unsupported <c>falls</c> block above the hole and wakes those around it.
    /// </summary>
    public void CheckColumn(ChunkManager chunks, FluidManager fluids, int x, int z, int yMin, int yMax)
    {
        using var edits = chunks.DeferRemesh();
        for (var y = yMin; y <= yMax; y++)
            Disturb(chunks, fluids, x, y, z);
    }

    /// <summary>
    /// Writes a rested cube back as a block, displacing water like a placement; when the cell
    /// is taken (a second cube won it) or unloaded, the block pops out as an item drop so
    /// nothing is ever lost or duplicated. A cube resting half off a corner can report a
    /// floored cell with air underneath — that is dropped too rather than cemented floating.
    /// </summary>
    private void Settle(FallingBlock block, ChunkManager chunks, DropManager drops, FluidManager fluids)
    {
        var x = (int)System.MathF.Floor(block.Position.X);
        var y = (int)System.MathF.Floor(block.Position.Y);
        var z = (int)System.MathF.Floor(block.Position.Z);
        var cell = new Vector3(x, y, z);

        var chunk = chunks.ChunkAt(x, y, z);
        if (chunk == null)
        {
            drops.SpawnAt(block.BlockId, block.Position);
            return;
        }

        if (!chunks.TryGetCell(x, y - 1, z, out var below, out _) || !BlockType.IsSolid(below))
        {
            drops.Spawn(block.BlockId, cell);
            return;
        }

        if (chunk.PlaceBlockAt(cell, block.BlockId, chunks))
        {
            _landings.Add(new FallingBlockLanding(cell, block.BlockId, block.FallBlocks, block.IsSubmerged));
            _show.Land(block, chunk, cell);
            fluids.ScheduleAround(cell);
        }
        else
            drops.Spawn(block.BlockId, cell);
    }
}
