using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Simulation;

/// <summary>
/// Block-entity registry for the one-block stations a hand or a shaft turns (<see cref="HandStationKind"/>): the querns,
/// and the spinning wheels and looms that work by the same rules. It holds one unit of material per cell plus how fast it
/// turns.
/// Right-clicking a quern with a crushable in hand inserts one unit; right-clicking
/// otherwise turns the plate and handle on to the end of their rotation at the pace of a shaft at speed 1
/// (<see cref="FullRotationSeconds"/>), ignoring further clicks while it turns. A shaft's end against it turns it at
/// that shaft's own speed (<see cref="PowerManager.QuernSpeed"/>). Each
/// completed rotation rolls <see cref="SuccessChance"/>: on success the input is consumed
/// and its crush recipe's result is thrown out (into the pipes against it first, <see cref="Output"/>, else as
/// drops), on failure the input stays for
/// the next rotation. A spinning wheel and a loom roll nothing: they take several of their material
/// (<see cref="QuernState.Needed"/>) and give their product after a set count of whole turns with all of it in
/// (<see cref="CrushRecipe.Turns"/>). A finished unit whose pipes lead to another of these stations that is still full
/// waits in the station, unspent, and goes out with a later turn. Main thread only, like the other managers.
/// </summary>
public sealed class QuernManager
{
    /// <summary>The speed a hand turns the quern at, in the power networks' measure: a shaft's at speed 1.</summary>
    private const float HandSpeed = 1f;

    /// <summary>Seconds of one full plate rotation at speed 1: a hand's turn, or a shaft's at that speed.</summary>
    public const float FullRotationSeconds = 1f / PowerConfig.RevolutionsPerSecond;

    // How long the quern's grind sounds: a top that goes on turning grinds again only once the last grind is over. The sounds of
    // the wheel and the loom are one turn at speed 1 long (tools/sfx-patches) and follow each other at that
    private const float GrindSeconds = 2f;

    // The share of its distance to the server's angle a client's driven top makes up a snapshot
    private const float MirrorCatchUp = 0.1f;

    /// <summary>Chance each completed rotation throws out the output and consumes the input.</summary>
    public const float SuccessChance = 0.6f;

    private const float TwoPi = MathF.Tau;

    /// <summary>Live state of one quern, spinning wheel or loom: its waiting input and where it has turned.</summary>
    public sealed class QuernState
    {
        /// <summary>Which station it is.</summary>
        public HandStationKind Kind;

        /// <summary>Waiting crushable id, or 0 when the quern is empty.</summary>
        public ushort InputId;

        /// <summary>How many of <see cref="InputId"/> it holds: one in a quern, up to <see cref="Needed"/> in the others.</summary>
        public byte Count;

        /// <summary>Whole turns done on the unit it holds (a spinning wheel, a loom).</summary>
        public byte Turns;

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

        /// <summary>What it makes of its input, or null.</summary>
        public CrushRecipe? Recipe => HasInput ? ContentRegistry.HandStationRecipe(Kind, InputId) : null;

        /// <summary>How many of its input one unit takes.</summary>
        public int Needed => Recipe?.Ingredients[0].Count ?? 1;

        /// <summary>How much of the unit's material is in, 0..1: the lint on the distaff, the warp on the loom.</summary>
        public float Loaded01 => HasInput ? Math.Min(1f, Count / (float)Needed) : 0f;

        /// <summary>How far the unit has been worked, 0..1: the yarn on the spindle, the cloth on the loom. 0 until all
        /// of its material is in, and always for a quern.</summary>
        public float Worked01 => Recipe is { Turns: > 0 } recipe && Loaded01 >= 1f
            ? Math.Min(1f, (Turns + Angle / TwoPi) / recipe.Turns)
            : 0f;

        internal void Clear()
        {
            InputId = 0;
            Count = 0;
            Turns = 0;
        }

        internal void DropInput(DropManager drops, Vector3 at)
        {
            if (HasInput) drops.Spawn(InputId, at, Count);
        }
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
    private readonly List<(int X, int Y, int Z)> _turned = new();

    /// <summary>Whether any quern cell holds state (input or spin), for render early-out.</summary>
    public bool HasAny => _querns.Count > 0;

    /// <summary>Live state of a quern cell, or null when it was never touched.</summary>
    public QuernState? StateAt(int x, int y, int z) =>
        _querns.GetValueOrDefault((x, y, z));

    /// <summary>Whether this quern's top is mid-rotation: clicks on it do nothing.</summary>
    public bool IsSpinning(int x, int y, int z) =>
        _querns.TryGetValue((x, y, z), out var state) && state.Spinning;

    /// <summary>
    /// Registers a freshly placed quern, spinning wheel or loom. The chunk only meshes a quern's base (see
    /// <see cref="QuernRenderer"/>), so without a state the placed quern would render without its top; the others need
    /// one to know their <paramref name="kind"/>.
    /// </summary>
    public QuernState Ensure(int x, int y, int z, HandStationKind kind = HandStationKind.Grind)
    {
        if (!_querns.TryGetValue((x, y, z), out var state))
            _querns[(x, y, z)] = state = new QuernState { Kind = kind };
        return state;
    }

    /// <summary>
    /// Puts one item into the station, a quern unless it was registered as another kind (<see cref="Ensure"/>). Refuses
    /// anything the station has no recipe for, anything beside a different input, and anything past the one unit it
    /// holds: a single crushable in a quern, the recipe's count in the others.
    /// </summary>
    public bool TryInsert(int x, int y, int z, ushort inputId)
    {
        var kind = StateAt(x, y, z)?.Kind ?? HandStationKind.Grind;
        if (ContentRegistry.HandStationRecipe(kind, inputId) == null) return false;
        var state = Ensure(x, y, z);
        if (state.HasInput && (state.InputId != inputId || state.Count >= state.Needed)) return false;
        state.InputId = inputId;
        state.Count++;
        return true;
    }

    /// <summary>Takes the station's material back out into <paramref name="output"/>, one id per unit; the turns it has had
    /// are lost.</summary>
    public void TakeInputs(int x, int y, int z, List<ushort> output)
    {
        if (StateAt(x, y, z) is not { HasInput: true } state) return;
        for (var i = 0; i < state.Count; i++) output.Add(state.InputId);
        state.Clear();
    }

    /// <summary>
    /// Starts a turn by hand to the end of the rotation, unless the top is already turning (that click is lost).
    /// Spinning an empty quern is allowed and simply rolls nothing on completion.
    /// </summary>
    public void StartSpin(int x, int y, int z)
    {
        var state = Ensure(x, y, z);
        if (state.Spinning) return;
        state.HandTurn = true;
        state.Speed = HandSpeed;
        Grind((x, y, z), state);
    }

    private void Grind((int X, int Y, int Z) key, QuernState state)
    {
        state.GrindLeft = state.Kind == HandStationKind.Grind ? GrindSeconds : FullRotationSeconds;
        SoundAt(state.Kind switch
        {
            HandStationKind.Spin => SfxLibrary.WheelTurnGroup,
            HandStationKind.Weave => SfxLibrary.LoomTurnGroup,
            _ => SfxLibrary.QuernGrindGroup,
        }, key);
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
        if (drops != null) state.DropInput(drops, new Vector3(x, y, z));
    }

    /// <summary>Every quern with state, for the spinning-top render pass (a spinning wheel and a loom are drawn as model
    /// parts).</summary>
    public IEnumerable<(Vector3 Cell, float Angle, ushort InputId)> QuernView()
    {
        foreach (var (key, state) in _querns)
            if (state.Kind == HandStationKind.Grind)
                yield return (new Vector3(key.X, key.Y, key.Z), state.Angle, state.InputId);
    }

    /// <summary>
    /// Turns spinning tops and resolves each completed rotation: a 0.6 roll that consumes
    /// the waiting input and throws out its crush result, or keeps the input for the next
    /// rotation; a spinning wheel or a loom counts the rotation toward its recipe's. A quern at the end of a power block that turns (<see cref="PowerManager.QuernSpeed"/>)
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
        _turned.Clear();
        foreach (var (key, state) in _querns)
        {
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _)
                || BlockType.ById[id]?.HandStation != state.Kind)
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
                _turned.Add(key);
        }
        // After the walk: a product may go down a pipe into a station nobody used yet, which is tracked then
        foreach (var key in _turned) Work(key, _querns[key], drops);
        foreach (var key in _stale)
        {
            if (!_querns.TryGetValue(key, out var state)) continue;
            _querns.Remove(key);
            state.DropInput(drops, new Vector3(key.X, key.Y, key.Z));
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
            if (!state.Spinning || !Turn(state, deltaTime)) continue;
            if (state.Loaded01 >= 1f && state.Turns < byte.MaxValue) state.Turns++;
            if (!state.HandTurn) continue;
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
                Kind = state.Kind == HandStationKind.Grind ? null : state.Kind.ToString(),
                Count = state.Count > 1 ? state.Count : null,
                Turns = state.Turns > 0 ? state.Turns : null,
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
            var kind = HandStationKind.Grind;
            if (data.Kind != null && (!Enum.TryParse(data.Kind, out kind) || !Enum.IsDefined(kind)))
            {
                skipped++;
                continue;
            }
            var state = new QuernState
            {
                Kind = kind,
                Angle = float.IsFinite(data.Angle) ? Math.Clamp(data.Angle, 0f, TwoPi) : 0f,
                HandTurn = data.Spinning,
                Speed = data.Spinning ? HandSpeed : 0f,
            };
            if (data.Input != null)
            {
                if (SaveNames.TryResolve(data.Input, out var input))
                {
                    state.InputId = input;
                    state.Count = (byte)Math.Clamp(data.Count ?? 1, 1, state.Needed);
                    state.Turns = (byte)Math.Clamp(data.Turns ?? 0, 0, state.Recipe?.Turns ?? 0);
                }
                else
                    skipped++;
            }
            _querns[key] = state;
        }
        return skipped;
    }

    /// <summary>Writes every tracked quern (its kind, input with its count and turns, angle, turn by hand and speed), for the station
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
            writer.Write((byte)state.Kind);
            writer.WriteId(state.InputId);
            writer.Write(state.Count);
            writer.Write(state.Turns);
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
            var kind = (HandStationKind)reader.ReadByte();
            if (!Enum.IsDefined(kind)) throw new InvalidDataException($"hand station of kind {kind}");
            var inputId = BlockTables.RequireAssigned(reader.ReadId());
            var held = reader.ReadByte();
            int turns = reader.ReadByte();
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
                var told = angle;
                if (!handTurn)
                    angle = state.Angle + MathF.IEEERemainder(angle - state.Angle, TwoPi) * MirrorCatchUp;
                else
                    angle = state.Angle;
                // Kept angles may stand on the other side of a turn's end than the server's: count that turn with them
                angle = (angle + TwoPi) % TwoPi;
                if (inputId != 0) turns += (int)MathF.Round((told - angle) / TwoPi);
            }
            state.Kind = kind;
            state.InputId = inputId;
            state.Count = held;
            state.Turns = (byte)Math.Clamp(turns, 0, byte.MaxValue);
            state.Angle = (angle + TwoPi) % TwoPi;
            state.HandTurn = handTurn;
            state.Speed = speed;
        }
        foreach (var key in _stale)
            _querns.Remove(key);
        _stale.Clear();
    }

    // A whole turn on what the station holds: a quern's rolls, a spinning wheel's or a loom's counts once all of its
    // material is in
    private void Work((int X, int Y, int Z) key, QuernState state, DropManager drops)
    {
        if (state.Recipe is not { } recipe)
        {
            state.Clear();
            return;
        }
        if (state.Count < state.Needed) return;
        if (recipe.Turns > 0 ? ++state.Turns < recipe.Turns : Random.Shared.NextSingle() >= SuccessChance) return;
        var at = new Vector3(key.X, key.Y, key.Z);
        if (Output == null) drops.SpawnCrushed(recipe, at);
        else if (!Output.TryThrowOut(key, recipe.Outputs, (id, n) => drops.Spawn(id, at, n)))
        {
            state.Turns = (byte)recipe.Turns;
            return;
        }
        state.Clear();
        SoundAt(state.Kind switch
        {
            HandStationKind.Spin => SfxLibrary.WheelDoneGroup,
            HandStationKind.Weave => SfxLibrary.LoomDoneGroup,
            _ => SfxLibrary.QuernDoneGroup,
        }, key);
    }
}
