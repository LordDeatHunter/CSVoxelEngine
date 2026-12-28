using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Fossils;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Simulation.Museum;

/// <summary>
/// The museum pedestals: the space each keeps free and the bones that stand in it. The space is filled with an unseen,
/// unbreakable block, so whatever sets, grows, pours or drops a block finds the cell taken by the rule it has anyway. Its
/// first four cells hold the rest in their state bytes: which pedestal it is and how it faces, the dinosaur, and its parts.
/// So a pedestal is saved, sent and mirrored as cells are, needs no record of its own, and is known from its space alone
/// even when a blast took the whole plinth. The authoritative side writes; a client only reads. Main thread only.
/// </summary>
public sealed class MuseumPedestals(ChunkManager chunks, FluidManager fluids)
{
    // The first cell is told from the space's others by its top bit, which none of the data uses
    private const int HeadBit = 0x80;
    private const int PartBits = 7;

    private static BlockIdMask? _spaces;

    private readonly List<Pedestal> _standing = [];
    private float _clock;

    private static BlockIdMask Spaces => _spaces ??= new BlockIdMask(BlockType.Types.Values
        .Where(type => type.Pedestal != null).Select(type => type.Pedestal!.SpaceId).Distinct());

    /// <summary>Every loaded pedestal as of this frame.</summary>
    public IReadOnlyList<Pedestal> Standing => _standing;

    /// <summary>Told of each part seen to be set in its place, by its index, on every side that shows the world.</summary>
    internal Action<Pedestal, int>? BoneSet { get; set; }

    /// <summary>
    /// One frame: reads what stands on every known pedestal, and every <see cref="MuseumConfig.SweepSeconds"/> looks for
    /// them anew. The authoritative side, which passes its <paramref name="drops"/>, then takes down each whose plinth lost a
    /// cell other than by mining (a blast), its bones dropping where it stood.
    /// </summary>
    public void Update(float deltaTime, DropManager? drops)
    {
        for (var i = _standing.Count - 1; i >= 0; i--)
        {
            var before = _standing[i];
            if (Read(before.Type, before.Anchor, before.Facing) is not { } now)
            {
                _standing.RemoveAt(i);
                continue;
            }
            _standing[i] = now;
            if (BoneSet == null || now.Bones == before.Bones) continue;
            var added = now.Bones & (before.Skeleton == now.Skeleton ? ~before.Bones : ~0);
            for (var part = 0; added >> part != 0; part++)
                if ((added >> part & 1) != 0)
                    BoneSet(now, part);
        }

        _clock -= deltaTime;
        if (_clock > 0f) return;
        _clock = MuseumConfig.SweepSeconds;
        foreach (var (cell, _) in PaletteSweep.CellsHolding(chunks, Spaces))
            if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out var state) && ReadHead(new Vector3(cell.X, cell.Y, cell.Z), state) is { } found
                && !_standing.Exists(found.IsSameAs))
                _standing.Add(found);
        if (drops == null) return;
        foreach (var pedestal in _standing.ToArray()) TakeDownBroken(pedestal, drops);
    }

    private void TakeDownBroken(Pedestal pedestal, DropManager drops)
    {
        if (Multiblock.IsIntact(chunks, pedestal.Anchor, pedestal.Facing, pedestal.Type, out var anyUnloaded) || anyUnloaded) return;
        var touched = new HashSet<Vector3>();
        Multiblock.Revert(chunks, pedestal.Anchor, pedestal.Facing, pedestal.Type, null, touched);
        foreach (var at in touched)
            if (chunks.Chunks.TryGetValue(at, out var chunk))
                chunk.RemeshAfterBatchEdit(chunks);
        // Over the plinth, whose own cells may stand yet: a drop inside a block could not be reached
        TakeDown(pedestal.Type, pedestal.Anchor, pedestal.Facing, drops, pedestal.Anchor + Vector3.UnitY);
    }

    /// <summary>The pedestal one of whose cells, of the plinth or of the space over it, is <paramref name="cell"/>.</summary>
    public bool TryAt(Vector3 cell, out Pedestal pedestal)
    {
        var (x, y, z) = cell.BlockCell();
        if (Multiblock.TryResolveAnchor(chunks, x, y, z, out var anchor, out var facing, out var type) && type is { Pedestal: not null }
            && Read(type, anchor, facing) is { } stands)
        {
            pedestal = stands;
            return true;
        }
        if (Spaces.Contains(chunks.GetBlockGlobal(x, y, z)))
        {
            var middle = cell.Floor() + new Vector3(0.5f);
            foreach (var known in _standing)
            {
                var (min, max) = known.Bounds;
                if (Vector3.Clamp(middle, min, max) != middle || Read(known.Type, known.Anchor, known.Facing) is not { } now) continue;
                pedestal = now;
                return true;
            }
        }
        pedestal = default;
        return false;
    }

    /// <summary>Whether <paramref name="taken"/> spares every cell a new pedestal's space would fill, and each is loaded and
    /// empty but for growth that anything placed there would replace.</summary>
    internal bool HasRoom(BlockType type, Vector3 anchor, int facing, Func<int, int, int, bool> taken)
    {
        foreach (var cell in type.Pedestal!.CellsAt(type, anchor, facing))
        {
            var (x, y, z) = cell.BlockCell();
            if (!chunks.TryGetCell(x, y, z, out var id, out var state) || taken(x, y, z)) return false;
            if (id != BlockType.Air && (!BlockType.IsReplaceableByPlacement(id, state) || BlockType.ById[id] is { HasItem: true })) return false;
        }
        return true;
    }

    /// <summary>Fills the space of a pedestal that was just built, with nothing on it.</summary>
    internal void Raise(BlockType type, Vector3 anchor, int facing)
    {
        var grown = new HashSet<Chunk>();
        for (var i = 0; i < type.Pedestal!.Size.Count; i++)
        {
            var (x, y, z) = type.Pedestal.CellAt(type, anchor, facing, i).BlockCell();
            var chunk = chunks.ChunkAt(x, y, z)!;
            if (Write(chunk, x, y, z, type.Pedestal.SpaceId, i == 0 ? HeadState(type.Pedestal, facing) : (byte)0) != BlockType.Air) grown.Add(chunk);
            chunks.UnmarkPlayerPlaced(x, y, z);
        }
        foreach (var chunk in grown) chunk.RemeshAfterBatchEdit(chunks);
        _clock = 0f;
    }

    /// <summary>Sets the part <paramref name="itemId"/> in its place on the pedestal, which locks an empty one to its
    /// dinosaur. False, with nothing changed, when it does not belong there or is there already.</summary>
    internal bool TrySet(Pedestal pedestal, ushort itemId)
    {
        if (Read(pedestal.Type, pedestal.Anchor, pedestal.Facing) is not { } now || FossilRegistry.OfPart(itemId) is not { } skeleton) return false;
        if (skeleton.PedestalId != now.Type.Id || (now.Skeleton != null && now.Skeleton != skeleton)) return false;
        var bit = skeleton.BitOf(itemId);
        if ((now.Bones & bit) != 0) return false;
        WriteBones(now, skeleton.SaveId, now.Bones | bit);
        return true;
    }

    /// <summary>Takes every part off the pedestal, which any dinosaur may then go on.</summary>
    internal List<ushort> TakeAll(Pedestal pedestal)
    {
        if (Read(pedestal.Type, pedestal.Anchor, pedestal.Facing) is not { } now) return [];
        WriteBones(now, 0, 0);
        return now.Parts();
    }

    /// <summary>Clears the space of a pedestal whose plinth is gone and drops the bones at <paramref name="at"/>. While a part
    /// of the space is not loaded nothing happens: the bones keep, and the sweep comes back to it.</summary>
    internal void TakeDown(BlockType type, Vector3 anchor, int facing, DropManager drops, Vector3 at)
    {
        if (Read(type, anchor, facing) is not { } pedestal) return;
        var cells = type.Pedestal!.CellsAt(type, anchor, facing).Select(cell => cell.BlockCell()).ToList();
        if (cells.Exists(cell => chunks.ChunkAt(cell.X, cell.Y, cell.Z) is not { IsBlockDataReady: true })) return;
        foreach (var (x, y, z) in cells)
        {
            if (chunks.GetBlockGlobal(x, y, z) != type.Pedestal.SpaceId) continue;
            Write(chunks.ChunkAt(x, y, z)!, x, y, z, BlockType.Air, 0);
            // Water that stood against the space runs in
            fluids.ScheduleAround(x, y, z);
        }
        drops.SpawnAll(pedestal.Parts(), at);
    }

    private void WriteBones(Pedestal pedestal, int saveId, int bones)
    {
        ReadOnlySpan<int> states = [saveId, bones & ((1 << PartBits) - 1), bones >> PartBits];
        for (var i = 0; i < states.Length; i++)
        {
            var (x, y, z) = pedestal.Profile.CellAt(pedestal.Type, pedestal.Anchor, pedestal.Facing, i + 1).BlockCell();
            Write(chunks.ChunkAt(x, y, z)!, x, y, z, pedestal.Profile.SpaceId, (byte)states[i]);
        }
    }

    private static ushort Write(Chunk chunk, int x, int y, int z, ushort id, byte state) =>
        chunk.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask, id, state);

    private static byte HeadState(PedestalProfile profile, int facing) => (byte)(HeadBit | (profile.SaveId << 2) | facing);

    // The pedestal whose space starts in the cell, or null when the state is none of a first cell's
    private Pedestal? ReadHead(Vector3 cell, byte state)
    {
        if ((state & HeadBit) == 0 || FossilRegistry.PedestalOf((state & ~HeadBit) >> 2) is not { } type) return null;
        var facing = state & 3;
        return Read(type, cell - type.Pedestal!.CellAt(type, Vector3.Zero, facing, 0), facing);
    }

    // What stands there now; null when it has no space there or its first cells are not all loaded
    private Pedestal? Read(BlockType type, Vector3 anchor, int facing)
    {
        var profile = type.Pedestal!;
        Span<byte> states = stackalloc byte[PedestalProfile.DataCells];
        for (var i = 0; i < states.Length; i++)
        {
            var (x, y, z) = profile.CellAt(type, anchor, facing, i).BlockCell();
            if (!chunks.TryGetCell(x, y, z, out var id, out states[i]) || id != profile.SpaceId) return null;
        }
        if (states[0] != HeadState(profile, facing)) return null;
        var skeleton = FossilRegistry.OfSave(states[1]);
        return new Pedestal(type, anchor, facing, skeleton, skeleton == null ? 0 : states[2] | (states[3] << PartBits));
    }
}
