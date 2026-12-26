using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Simulation;

/// <summary>
/// Block-entity registry for querns: one crushable unit per cell plus how fast its top turns.
/// Right-clicking a quern with a crushable in hand inserts one unit; right-clicking
/// otherwise turns the plate and handle on to the end of their rotation at the pace of a shaft at speed 1
/// (<see cref="FullRotationSeconds"/>), ignoring further clicks while it turns. A shaft's end against it turns it at
/// that shaft's own speed (<see cref="PowerManager.QuernSpeed"/>). Each
/// completed rotation rolls <see cref="SuccessChance"/>: on success the input is consumed
/// and its crush recipe's result is thrown out (into the pipes against it first, <see cref="Output"/>, else as
/// drops), on failure the input stays for
/// the next rotation. Main thread only, like the other managers.
/// </summary>
public sealed class QuernManager
{
    /// <summary>The speed a hand turns the quern at, in the power networks' measure: a shaft's at speed 1.</summary>
    private const float HandSpeed = 1f;

    /// <summary>Seconds of one full plate rotation at speed 1: a hand's turn, or a shaft's at that speed.</summary>
    public const float FullRotationSeconds = 1f / PowerConfig.RevolutionsPerSecond;

    // How long the grind sounds: a top that goes on turning grinds again only once the last grind is over
    private const float GrindSeconds = 2f;

    // The share of its distance to the server's angle a client's driven top makes up a snapshot
    private const float MirrorCatchUp = 0.1f;

    /// <summary>Chance each completed rotation throws out the output and consumes the input.</summary>
    public const float SuccessChance = 0.6f;

    private const float TwoPi = MathF.Tau;

    /// <summary>Live state of one quern cell: its waiting input and where its top has turned.</summary>
    public sealed class QuernState
    {
        /// <summary>Waiting crushable id, or 0 when the quern is empty.</summary>
        public ushort InputId;

        /// <summary>Top angle in radians, 0..2pi: how far through its rotation it is. A top whose shaft stops stays
        /// where it is, and the next turn goes on from there.</summary>
        public float Angle;

        /// <summary>How fast the top turns, in the power networks' measure (0 at rest).</summary>
        public float Speed;

        /// <summary>Whether a turn by hand is still under way: it ends with the rotation.</summary>
        public bool HandTurn;

        /// <summary>Seconds until the grind may sound again.</summary>
        internal float GrindLeft;

        /// <summary>Whether the top turns.</summary>
        public bool Spinning => Speed > 0f;

        /// <summary>Whether a crushable is waiting for the next rotation.</summary>
        public bool HasInput => InputId != 0;
    }

    /// <summary>Where the simulation plays a quern's sounds (a group at a position): the grind as a hand's turn
    /// starts and over and over while a shaft turns it, and the crumble of a crush that came out. Set only where the querns are simulated, so a client's
    /// mirrors, which turn by <see cref="Animate"/>, never sound twice.</summary>
    public Action<string, Vector3>? PlaySound { get; set; }

    /// <summary>Where a crush goes before it drops: the item pipes against the quern (<see cref="StationOutput"/>). Set
    /// only where the querns are simulated; without it a crush simply drops.</summary>
    public StationOutput? Output { get; set; }

    private readonly Dictionary<(int X, int Y, int Z), QuernState> _querns = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();

    /// <summary>Whether any quern cell holds state (input or spin), for render early-out.</summary>
    public bool HasAny => _querns.Count > 0;

    /// <summary>Live state of a quern cell, or null when it was never touched.</summary>
    public QuernState? StateAt(int x, int y, int z) =>
        _querns.GetValueOrDefault((x, y, z));

    /// <summary>Whether this quern's top is mid-rotation: clicks on it do nothing.</summary>
    public bool IsSpinning(int x, int y, int z) =>
        _querns.TryGetValue((x, y, z), out var state) && state.Spinning;

    /// <summary>
    /// Registers a freshly placed quern so its top draws at rest before anything is
    /// inserted or spun. The chunk only meshes the base (see <see cref="QuernRenderer"/>),
    /// so without a state the placed quern would render incomplete.
    /// </summary>
    public void Ensure(int x, int y, int z)
    {
        _querns.TryAdd((x, y, z), new QuernState());
    }

    /// <summary>
    /// Puts one crushable unit into an empty quern. Refuses anything with no crush recipe
    /// and anything while the quern already holds a unit.
    /// </summary>
    public bool TryInsert(int x, int y, int z, ushort inputId)
    {
        if (ContentRegistry.CrushRecipeForInput(inputId) == null) return false;
        var key = (x, y, z);
        if (!_querns.TryGetValue(key, out var state))
        {
            state = new QuernState();
            _querns[key] = state;
        }
        if (state.HasInput) return false;
        state.InputId = inputId;
        return true;
    }

    /// <summary>
    /// Starts a turn by hand to the end of the rotation, unless the top is already turning (that click is lost).
    /// Spinning an empty quern is allowed and simply rolls nothing on completion.
    /// </summary>
    public void StartSpin(int x, int y, int z)
    {
        var key = (x, y, z);
        if (!_querns.TryGetValue(key, out var state))
        {
            state = new QuernState();
            _querns[key] = state;
        }
        if (state.Spinning) return;
        state.HandTurn = true;
        state.Speed = HandSpeed;
        Grind(key, state);
    }

    private void Grind((int X, int Y, int Z) key, QuernState state)
    {
        state.GrindLeft = GrindSeconds;
        SoundAt(SfxLibrary.QuernGrindGroup, key);
    }

    private void SoundAt(string group, (int X, int Y, int Z) key) =>
        PlaySound?.Invoke(group, new Vector3(key.X + 0.5f, key.Y + 0.5f, key.Z + 0.5f));

    /// <summary>
    /// Drops a broken quern's waiting input where the block was and forgets the cell.
    /// </summary>
    public void NotifyBlockRemoved(int x, int y, int z, DropManager? drops = null)
    {
        var key = (x, y, z);
        if (!_querns.TryGetValue(key, out var state)) return;
        _querns.Remove(key);
        if (drops != null && state.HasInput)
            drops.Spawn(state.InputId, new Vector3(x, y, z));
    }

    /// <summary>Every quern cell with state, for the spinning-top render pass.</summary>
    public IEnumerable<(Vector3 Cell, float Angle, ushort InputId)> QuernView()
    {
        foreach (var (key, state) in _querns)
            yield return (new Vector3(key.X, key.Y, key.Z), state.Angle, state.InputId);
    }

    /// <summary>
    /// Turns spinning tops and resolves each completed rotation: a 0.6 roll that consumes
    /// the waiting input and throws out its crush result, or keeps the input for the next
    /// rotation. A quern at the end of a power block that turns (<see cref="PowerManager.QuernSpeed"/>)
    /// turns on by itself at that block's speed, by the hand's roll a rotation, and stands still where it is when the
    /// block does. A quern keeps its state while its block stands — the top entity only draws
    /// for tracked cells, so dropping an idle one would blink it out of the world. Cells
    /// that stopped being querns (blasts, replacements) drop their input and are forgotten;
    /// unloaded cells freeze until their chunk is back.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, PowerManager power)
    {
        if (deltaTime <= 0f || _querns.Count == 0) return;
        _stale.Clear();
        foreach (var (key, state) in _querns)
        {
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _)
                || BlockType.ById[id]?.Renderer != BlockRenderer.Quern)
            {
                _stale.Add(key);
                continue;
            }
            state.GrindLeft = MathF.Max(0f, state.GrindLeft - deltaTime);
            var driven = power.QuernSpeed(key);
            state.Speed = state.HandTurn ? MathF.Max(HandSpeed, driven) : driven;
            if (!state.Spinning) continue;
            if (!state.HandTurn && state.GrindLeft <= 0f) Grind(key, state);
            if (!Turn(state, deltaTime)) continue;
            state.HandTurn = false;
            state.Speed = driven;
            if (state.HasInput)
                TryCrush(key, state, drops);
        }
        foreach (var key in _stale)
        {
            if (!_querns.TryGetValue(key, out var state)) continue;
            _querns.Remove(key);
            if (state.HasInput)
                drops.Spawn(state.InputId, new Vector3(key.X, key.Y, key.Z));
        }
    }

    // Turns the top on by its speed; true when that ended a rotation
    private static bool Turn(QuernState state, float deltaTime)
    {
        state.Angle += TwoPi * (state.Speed * deltaTime / FullRotationSeconds);
        if (state.Angle < TwoPi) return false;
        state.Angle %= TwoPi;
        return true;
    }

    /// <summary>
    /// A multiplayer client's quern frame: spinning tops keep turning at the server's speed between its
    /// snapshots, one turned by hand comes to rest with its rotation, but nothing is crushed or dropped - that is
    /// the server's, and its next snapshot says what the quern holds.
    /// </summary>
    public void Animate(float deltaTime)
    {
        if (deltaTime <= 0f || _querns.Count == 0) return;
        foreach (var state in _querns.Values)
        {
            if (!state.Spinning || !Turn(state, deltaTime) || !state.HandTurn) continue;
            state.HandTurn = false;
            state.Speed = 0f;
        }
    }

    /// <summary>Every tracked quern by content name, for <c>stations.json</c> (at most
    /// <see cref="StationNetCodec.MaxEntries"/>).</summary>
    internal List<StationSaveData.QuernData> Capture()
    {
        var result = new List<StationSaveData.QuernData>();
        foreach (var ((x, y, z), state) in _querns)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            result.Add(new StationSaveData.QuernData
            {
                Cell = [x, y, z],
                Input = SaveNames.NameOf(state.InputId),
                Angle = state.Angle,
                Spinning = state.HandTurn,
            });
        }
        return result;
    }

    /// <summary>Adds the querns saved by <see cref="Capture"/> to an empty registry. An entry
    /// with a bad cell, or whose input no longer resolves, is dropped (a quern with a vanished
    /// input is still registered, empty); returns how many were dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.QuernData>? saved)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key))
            {
                skipped++;
                continue;
            }
            var state = new QuernState
            {
                Angle = float.IsFinite(data.Angle) ? Math.Clamp(data.Angle, 0f, TwoPi) : 0f,
                HandTurn = data.Spinning,
                Speed = data.Spinning ? HandSpeed : 0f,
            };
            if (data.Input != null)
            {
                if (SaveNames.TryResolve(data.Input, out var input))
                    state.InputId = input;
                else
                    skipped++;
            }
            _querns[key] = state;
        }
        return skipped;
    }

    /// <summary>Writes every tracked quern (its input, top angle, turn by hand and speed), for the station
    /// broadcast (<see cref="StationNetCodec"/>).</summary>
    internal void WriteNet(PacketWriter writer)
    {
        // At most what a client accepts (StationNetCodec.MaxEntries)
        var leftQuerns = Math.Min(_querns.Count, StationNetCodec.MaxEntries);
        writer.Write(leftQuerns);
        foreach (var ((x, y, z), state) in _querns)
        {
            if (leftQuerns-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.InputId);
            writer.Write(state.Angle);
            writer.Write(state.HandTurn);
            writer.Write(PowerManager.PackSpeed(state.Speed));
        }
    }

    /// <summary>
    /// Replaces the tracked querns with a snapshot written by <see cref="WriteNet"/>: a client's
    /// display-only mirror. A top this client is already turning keeps its own angle while the
    /// server's turns too, so the 10 Hz snapshots never yank a spin backwards by the latency; one a shaft turns, which may
    /// go on for hours, eases toward the server's so the two never drift apart.
    /// </summary>
    internal void ReadNet(PacketReader reader)
    {
        var count = StationNetCodec.ReadCount(reader);
        _stale.Clear();
        _stale.AddRange(_querns.Keys);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var inputId = BlockTables.RequireAssigned(reader.ReadId());
            var angle = StationNetCodec.ReadFinite(reader);
            var handTurn = reader.ReadBool();
            var speed = PowerManager.UnpackSpeed(reader.ReadByte());
            _stale.Remove(key);
            if (!_querns.TryGetValue(key, out var state))
            {
                state = new QuernState();
                _querns[key] = state;
            }
            else if (state.Spinning && speed > 0f)
            {
                if (!handTurn)
                    angle = state.Angle + MathF.IEEERemainder(angle - state.Angle, TwoPi) * MirrorCatchUp;
                else
                    angle = state.Angle;
            }
            state.InputId = inputId;
            state.Angle = (angle + TwoPi) % TwoPi;
            state.HandTurn = handTurn;
            state.Speed = speed;
        }
        foreach (var key in _stale)
            _querns.Remove(key);
        _stale.Clear();
    }

    private void TryCrush((int X, int Y, int Z) key, QuernState state, DropManager drops)
    {
        var recipe = ContentRegistry.CrushRecipeForInput(state.InputId);
        if (recipe == null)
        {
            state.InputId = 0;
            return;
        }
        if (Random.Shared.NextSingle() >= SuccessChance) return;
        var at = new Vector3(key.X, key.Y, key.Z);
        if (Output != null) Output.ThrowOut(key, recipe.Outputs, (id, n) => drops.Spawn(id, at, n));
        else drops.SpawnCrushed(recipe, at);
        state.InputId = 0;
        SoundAt(SfxLibrary.QuernDoneGroup, key);
    }
}
