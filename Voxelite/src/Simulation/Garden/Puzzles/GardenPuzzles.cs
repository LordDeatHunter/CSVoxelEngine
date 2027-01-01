using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The puzzles of the Lost Gardens at play. Wakes a room's puzzle the first time something asks for it, hands it the
/// players' right-clicks (<see cref="TryUse"/>), their gifts to its statues and their steps, ticks it while a player is
/// near, shows its looks in the world's cells and tells the garden's rooms when it is solved (<see cref="RoomsOf"/>), again
/// after a load and as often as it takes. A conquered garden's puzzles are dead: nothing answers and nothing is written any more. What is remembered of a
/// puzzle is one <see cref="GardenPuzzleState"/>, saved (<see cref="Capture()"/>) and sent whole to every client whenever
/// <see cref="Version"/> moves. Built without a writer it is such a client's mirror: it claims the same clicks, shows the
/// same numbers and never changes anything itself. Main thread only.
/// </summary>
public sealed class GardenPuzzles
{
    private readonly GardenManager _gardens;
    private readonly ChunkManager _chunks;
    private readonly WorldSounds _sounds;
    private readonly TowerBlockWriter? _writer;
    private readonly GardenStatues? _statues;

    // The puzzles awake, and the states told or loaded for ones that are not
    private readonly Dictionary<((int, int, int) Garden, int Room), LivePuzzle> _awake = [];
    private readonly Dictionary<((int, int, int) Garden, int Room), GardenPuzzleState> _asleep = [];
    private readonly Dictionary<(int, int, int), IGardenRooms> _rooms = [];

    // The piece each player's body is on, by player id
    private readonly Dictionary<int, (GardenPuzzleRoom Room, int Piece)> _standing = [];
    private readonly List<(GardenCell Cell, ushort Block, byte State)> _looks = [];

    // The bodies of this frame's players, as the puzzles meet them
    private readonly List<(Vector3 Min, Vector3 Max)> _bodies = [];

    public GardenPuzzles(GardenManager gardens, ChunkManager chunks, WorldSounds sounds, TowerBlockWriter? writer,
        GardenStatues? statues = null)
    {
        _gardens = gardens;
        _chunks = chunks;
        _sounds = sounds;
        _writer = writer;
        _statues = statues;
        if (statues != null) statues.Used += OnStatueUsed;
        RoomsOf = record =>
        {
            if (!_rooms.TryGetValue(record.Key, out var rooms)) _rooms[record.Key] = rooms = new FinishedRooms();
            return rooms;
        };
    }

    /// <summary>The rooms of a garden that solved puzzles are reported to. The garden's own progress takes this place; until
    /// something does, each garden has a <see cref="FinishedRooms"/>.</summary>
    public Func<GardenRecord, IGardenRooms> RoomsOf { get; set; }

    /// <summary>Drops an item a puzzle hands out into the world (authoritative side only).</summary>
    internal Action<ushort, Vector3>? SpawnDrop { get; init; }

    /// <summary>Moves whenever anything remembered of a puzzle changed.</summary>
    public int Version { get; private set; }

    /// <summary>The living puzzle of a room of <paramref name="record"/>'s garden, woken from what is remembered of it.</summary>
    public LivePuzzle Of(GardenRecord record, GardenPuzzleRoom room)
    {
        var key = (record.Key, room.Room.Index);
        if (_awake.TryGetValue(key, out var live)) return live;
        live = room.Kind.Wake(room);
        if (_asleep.Remove(key, out var told) && told.Kind == room.Kind.Name) live.Restore(told.State);
        live.Changed += () => Version++;
        return _awake[key] = live;
    }

    /// <summary>
    /// A right-click of <paramref name="player"/>: claimed when it is aimed at a piece that takes one, in a garden not yet
    /// conquered. The authoritative side runs it; a client only claims it, and its server's replay of the click decides.
    /// </summary>
    internal bool TryUse(PlayerContext player, float maxDistance)
    {
        if (_gardens.Records.Count == 0 || !player.Raycast(maxDistance, _chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!TryFindPiece(x, y, z, out var record, out var room, out var piece)) return false;
        var live = Of(record, room);
        if (live.IsSolved || !live.TakesUse(piece)) return false;
        if (_writer != null) live.Use(piece, player.IsSneaking, new Stage(this, record));
        return true;
    }

    /// <summary>Whether a petrified key in the world <paramref name="cell"/> would be restored: in the water of a waterfall
    /// room that is not solved, in a garden not yet conquered.</summary>
    internal bool WantsKey((int X, int Y, int Z) cell) =>
        TryFindPiece(cell.X, cell.Y, cell.Z, out var record, out var room, out var piece) && Of(record, room).WantsKey(piece);

    /// <summary>A petrified key turned back in the world <paramref name="cell"/> (<see cref="WantsKey"/>): its room is
    /// solved.</summary>
    internal void TakeKey((int X, int Y, int Z) cell)
    {
        if (TryFindPiece(cell.X, cell.Y, cell.Z, out var record, out var room, out _)) Of(record, room).TakeKey();
    }

    /// <summary>Uses a piece as a player's click on it does, wherever the players are: for a scenario.</summary>
    internal void Click(GardenRecord record, GardenPuzzleRoom room, int piece)
    {
        if (_writer == null) return;
        var live = Of(record, room);
        if (!live.IsSolved && live.TakesUse(piece)) live.Use(piece, sneaking: false, new Stage(this, record));
    }

    // A gift laid into a statue's hands or taken out again: raised on the authoritative side only
    private void OnStatueUsed(StatueUse use)
    {
        var (x, y, z) = use.Statue.Cell;
        if (!TryFindPiece(x, y, z, out var record, out var room, out var piece)) return;
        var live = Of(record, room);
        if (!live.IsSolved) live.Use(piece, sneaking: false, new Stage(this, record));
    }

    /// <summary>Runs the puzzles of the gardens with a player near (authoritative side only).</summary>
    public void Update(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        if (_writer == null) return;
        _writer.BeginFrame();
        NoteBodies(targets);
        foreach (var record in _gardens.Records)
        {
            if (record.Conquered || !IsAnyoneNear(record, targets)) continue;
            var stage = new Stage(this, record);
            foreach (var room in record.Site.Furniture.Puzzles)
            {
                var live = Of(record, room);
                live.Tick(deltaTime, stage);
                Report(record, live, stage);
                ShowLooks(record, live, stage);
            }
        }
        foreach (var target in targets) StepOn(target);
    }

    /// <summary>Plays on a client's copies of the puzzles near its <paramref name="eye"/> (<see cref="LivePuzzle.Mirror"/>);
    /// nothing on the side that runs them.</summary>
    internal void UpdateMirror(float deltaTime, Vector3 eye)
    {
        if (_writer != null) return;
        foreach (var record in _gardens.Records)
        {
            if (record.Conquered || !IsNear(record, eye)) continue;
            foreach (var room in record.Site.Furniture.Puzzles) Of(record, room).Mirror(deltaTime);
        }
    }

    private void NoteBodies(IReadOnlyList<IMobTarget> targets)
    {
        _bodies.Clear();
        foreach (var target in targets)
        {
            if (target.IsDead || target.IsFlying) continue;
            var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
            const float radius = PlayerPhysics.PlayerRadius;
            // Feet that rest on a block are not in it, however their height was rounded
            const float skin = 0.02f;
            _bodies.Add((feet + new Vector3(-radius, skin, -radius), feet + new Vector3(radius, PlayerPhysics.PlayerHeight, radius)));
        }
    }

    private static bool IsAnyoneNear(GardenRecord record, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var target in targets)
            if (IsNear(record, target.Eye)) return true;
        return false;
    }

    private static bool IsNear(GardenRecord record, Vector3 eye)
    {
        const float reach = GardenConfig.PuzzleRadiusBlocks;
        var (dx, dz) = (eye.X - record.Site.CenterX, eye.Z - record.Site.CenterZ);
        return dx * dx + dz * dz <= reach * reach;
    }

    // A solved puzzle's room is finished. Asked every frame, so it does not matter which of the two was loaded first
    private void Report(GardenRecord record, LivePuzzle live, Stage stage)
    {
        if (!live.IsSolved) return;
        var rooms = RoomsOf(record);
        var index = live.Room.Room.Index;
        if (rooms.IsFinished(index)) return;
        rooms.FinishRoom(index);
        var box = live.Room.Room.Box;
        stage.Sound("garden_puzzle_solved", new GardenCell(box.CenterU, live.Room.Room.FloorY + 2, box.CenterV));
    }

    private void ShowLooks(GardenRecord record, LivePuzzle live, Stage stage)
    {
        _looks.Clear();
        live.Looks(_looks);
        foreach (var (cell, block, state) in _looks)
        {
            var (x, z) = record.Site.ToWorld(cell.U, cell.V);
            if (!_chunks.TryGetCell(x, cell.Y, z, out var id, out var shown) || (id == block && shown == state)
                || !live.MayReplace(id, block)) continue;
            // Nothing solid closes round a body that is in its place
            if (!BlockType.IsSolid(id) && BlockType.IsSolid(block) && stage.IsBodyIn(cell)) continue;
            _writer!.TryReplace(x, cell.Y, z, id, block, state);
        }
    }

    // A step counts when the body comes onto a piece: into its cell, or onto it from above
    private void StepOn(IMobTarget target)
    {
        var feet = target.Eye - new Vector3(0f, Camera.EyeHeight - 0.05f, 0f);
        var (x, y, z) = feet.BlockCell();
        if (target.IsDead || target.IsFlying || !target.IsGrounded
            || (!TryFindPiece(x, y, z, out var record, out var room, out var piece)
                && !TryFindPiece(x, y - 1, z, out record, out room, out piece)))
        {
            _standing.Remove(target.PlayerId);
            return;
        }
        if (_standing.TryGetValue(target.PlayerId, out var on) && on == (room, piece)) return;
        _standing[target.PlayerId] = (room, piece);
        var live = Of(record, room);
        if (!live.IsSolved) live.Step(piece, new Stage(this, record));
    }

    // The piece in a world cell of a garden still unconquered
    private bool TryFindPiece(int x, int y, int z, out GardenRecord record, out GardenPuzzleRoom room, out int piece)
    {
        foreach (var candidate in _gardens.Records)
        {
            if (candidate.Conquered || !candidate.Site.Holds(x, y, z)) continue;
            var (u, v) = candidate.Site.ToLocal(x, z);
            record = candidate;
            return candidate.Site.Furniture.TryFindPiece(new GardenCell(u, y, v), out room, out piece);
        }
        record = null!;
        room = null!;
        piece = -1;
        return false;
    }

    /// <summary>What is remembered of every puzzle somebody touched.</summary>
    public List<GardenPuzzleState> Capture()
    {
        var states = new List<GardenPuzzleState>(_asleep.Values);
        foreach (var ((garden, room), live) in _awake)
            if (!live.IsUntouched) states.Add(new GardenPuzzleState(garden, room, live.Room.Kind.Name, live.Capture()));
        return states;
    }

    /// <summary>Replaces everything remembered with <paramref name="states"/>: a client's with its server's. A puzzle not
    /// among them, or told in bytes it cannot have, is as it was laid out.</summary>
    public void Replace(IEnumerable<GardenPuzzleState> states)
    {
        _asleep.Clear();
        foreach (var state in states) _asleep[(state.Garden, state.Room)] = state;
        foreach (var (key, live) in _awake)
        {
            var known = _asleep.Remove(key, out var told) && told.Kind == live.Room.Kind.Name && live.Restore(told.State);
            if (!known) live.Restore([0]);
        }
        Version++;
    }

    /// <summary>The puzzles for <c>stations.json</c>, or null when nobody touched one.</summary>
    public List<StationSaveData.GardenPuzzleData>? Save()
    {
        var states = Capture();
        return states.Count == 0 ? null : states.ConvertAll(s => new StationSaveData.GardenPuzzleData
        {
            Cell = [s.Garden.CellX, s.Garden.CellZ, s.Garden.Set], Room = s.Room, Kind = s.Kind, State = s.State,
        });
    }

    /// <summary>Takes back what <see cref="Save"/> gave; returns how many entries were skipped for lacking a part.</summary>
    public int Restore(List<StationSaveData.GardenPuzzleData>? saved)
    {
        if (saved == null) return 0;
        var states = new List<GardenPuzzleState>();
        foreach (var data in saved)
            if (data is { Cell: { Length: 3 } cell, Kind: { } kind, State: { } state })
                states.Add(new GardenPuzzleState((cell[0], cell[1], cell[2]), data.Room, kind, state));
        Replace(states);
        return saved.Count - states.Count;
    }

    // The world of one garden, for its puzzles
    private sealed class Stage(GardenPuzzles owner, GardenRecord record) : IPuzzleStage
    {
        public void Sound(string group, GardenCell at)
        {
            var (x, z) = record.Site.ToWorld(at.U, at.V);
            owner._sounds.PlayAt(group, new Vector3(x + 0.5f, at.Y + 0.5f, z + 0.5f));
        }

        public void Drop(ushort item, GardenCell from)
        {
            var (x, z) = record.Site.ToWorld(from.U, from.V);
            owner.SpawnDrop?.Invoke(item, new Vector3(x + 0.5f, from.Y + 1.1f, z + 0.5f));
        }

        public bool TryGetBlock(GardenCell cell, out ushort block)
        {
            var (x, z) = record.Site.ToWorld(cell.U, cell.V);
            return owner._chunks.TryGetCell(x, cell.Y, z, out block, out _);
        }

        public bool IsBodyIn(GardenCell cell)
        {
            var (x, z) = record.Site.ToWorld(cell.U, cell.V);
            foreach (var (min, max) in owner._bodies)
                if (min.X < x + 1 && max.X > x && min.Y < cell.Y + 1 && max.Y > cell.Y && min.Z < z + 1 && max.Z > z) return true;
            return false;
        }

        public ushort HeldAt(GardenCell statue) => TryFind(statue, out var found) ? found.HeldId : (ushort)0;

        public void Seal(GardenCell statue)
        {
            if (TryFind(statue, out var found)) owner._statues!.Seal(found);
        }

        public void HideThornling(GardenCell at, bool dropsLoot = true) =>
            owner._gardens.Garrisons?.HideThornling(record, at, dropsLoot);

        public void WakeThornling(GardenCell at) => owner._gardens.Garrisons?.WakeThornling(record, at);

        public void ReleaseThornling(GardenCell at) => owner._gardens.Garrisons?.ReleaseThornling(record, at);

        public bool HasThornling(GardenCell at) => owner._gardens.Garrisons?.HasThornling(record, at) == true;

        private bool TryFind(GardenCell cell, out GardenStatue statue)
        {
            statue = null!;
            if (owner._statues == null) return false;
            var (x, z) = record.Site.ToWorld(cell.U, cell.V);
            return owner._statues.TryFind((x, cell.Y, z), out statue);
        }
    }
}
