using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation;

/// <summary>
/// Block-entity registry for cast molds: one pour per mold cell. Right-clicking a fired mold with
/// a crucible of molten metal binds that vessel to the cell and starts a pour, which drains it at
/// <see cref="PourMlPerSecond"/> only while the pourer holds the button (<see cref="PlayerContext.UseHeld"/>) and
/// aims at that mold, with the same crucible selected, alive and within reach. Looking away holds the pour
/// (it flows again when the aim comes back), letting go of the button, stepping away or switching slots
/// unbinds it, all losing nothing, and the next held right-click resumes it. A
/// smeltery's faucet over the mold pours the same way from the furnace instead
/// (<see cref="TryStartFaucetPour"/>), until the mold is full, the metal runs out or it is turned off.
/// Once the mold is brim-full it cools for the recipe's <see cref="CastRecipe.CoolSeconds"/> and
/// then holds its result until a right-click collects it. Mining the mold drops a finished cast
/// and loses an unfinished one. Main thread only, like the other managers.
/// </summary>
public sealed class CastingManager
{
    /// <summary>How fast a crucible pours into a mold, in milliliters per second.</summary>
    public const float PourMlPerSecond = 100f;

    /// <summary>Live state of one mold cell: how full it is, who is pouring and how far it cooled.</summary>
    public sealed class CastState
    {
        public CastState(CastRecipe recipe)
        {
            Recipe = recipe;
        }

        /// <summary>The metalworks recipe this cell is casting; fixed for the cell's lifetime.</summary>
        public CastRecipe Recipe { get; }

        /// <summary>Milliliters poured in so far, up to the recipe's amount.</summary>
        public int FilledMl;

        /// <summary>Sub-milliliter remainder of the pour, so a fractional frame is never lost.</summary>
        public float PourCarry;

        /// <summary>Tool instance currently pouring, or 0 while the pour is paused.</summary>
        public int PourInstance;

        /// <summary>Whether metal ran from a crucible into the mold on the last <see cref="Update"/>: bound, held and
        /// aimed. Authoritative only; a client's mirror knows a running pour by <see cref="Pouring"/>.</summary>
        public bool Flowing;

        /// <summary>
        /// The player pouring when it is not the one <see cref="Update"/> is handed (a server's
        /// connected player): the pour drains that player's inventory, follows its selection and
        /// its eye, and pauses once it left. Null for the local player.
        /// </summary>
        public PlayerContext? PourSource;

        /// <summary>The anchor of the smeltery a faucet is pouring from, or null while no faucet pours.</summary>
        public (int X, int Y, int Z)? Faucet;

        /// <summary>Whether a faucet (not a crucible) is pouring: set on a client's mirror from the wire, where
        /// <see cref="Faucet"/> stays null, so the stream from the faucet is drawn.</summary>
        public bool FromFaucet;

        /// <summary>Whether the full mold is cooling down.</summary>
        public bool Cooling;

        /// <summary>Seconds of cooling left.</summary>
        public float CoolLeft;

        /// <summary>Whether the cast has cooled and is waiting to be collected.</summary>
        public bool Done;

        /// <summary>How full the pocket is, 0..1, for the liquid's rendered height.</summary>
        public float Fill01 => MathUtils.Clamp01(FilledMl / (float)Recipe.AmountMl);

        /// <summary>How far the cast has cooled, 0..1, driving the liquid-to-result dissolve.</summary>
        public float Cool01 => Done
            ? 1f
            : Cooling ? 1f - MathUtils.Clamp01(CoolLeft / Recipe.CoolSeconds) : 0f;

        /// <summary>Whether a crucible or a faucet is actively pouring into this mold.</summary>
        public bool Pouring => PourInstance > 0 || Faucet != null;
    }

    private readonly Dictionary<(int X, int Y, int Z), CastState> _casts = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();
    private readonly List<ushort> _collected = new();

    /// <summary>Whether any mold cell holds a pour, for render early-out.</summary>
    public bool HasAny => _casts.Count > 0;

    /// <summary>Live state of a mold cell, or null when nothing was ever poured into it.</summary>
    public CastState? StateAt(int x, int y, int z) => _casts.GetValueOrDefault((x, y, z));

    /// <summary>
    /// Binds <paramref name="crucible"/> to the mold at <paramref name="cell"/> and starts (or
    /// resumes) the pour. A half-filled mold takes more of the metal it was started with; an empty
    /// one takes, of the crucible's molten metals that cast in this mold, the one with the most ml
    /// (the lowest material id on a tie). Refuses anything that is not a crucible, a crucible with
    /// no molten metal this mold casts, and a mold that is cooling or waiting to be collected — a
    /// refusal never disturbs the state standing there.
    /// <paramref name="source"/> binds the pour to a player other than the one <see cref="Update"/>
    /// is handed (a server's connected player, see <see cref="CastState.PourSource"/>).
    /// </summary>
    public bool TryStartPour(Vector3 cell, ushort moldId, ItemStack crucible, PlayerContext? source = null)
    {
        if (crucible.Item is not CrucibleItem) return false;
        var contents = crucible.Get<CrucibleComponent>();
        var key = VoxelCoords.BlockCellOf(cell);
        if (_casts.TryGetValue(key, out var state))
        {
            // A half-filled mold only takes more of the same metal, and never once it is set
            if (state.Cooling || state.Done || contents.MoltenOf(state.Recipe.MaterialId) <= 0) return false;
        }
        else
        {
            if (PourRecipe(moldId, contents) is not { } recipe) return false;
            state = new CastState(recipe);
            _casts[key] = state;
        }

        state.PourInstance = crucible.InstanceId;
        state.PourSource = source;
        return true;
    }

    /// <summary>
    /// Starts (or resumes) pouring <paramref name="materialId"/> from the smeltery anchored at <paramref name="furnace"/>
    /// through a faucet into the mold at <paramref name="cell"/>. A half-filled mold only takes more of the metal it was
    /// started with; an empty one needs a cast recipe for that metal. Refuses a mold that is cooling or waiting to be
    /// collected; a refusal never disturbs the state standing there. A pour down a fluid pipe passes
    /// <paramref name="stream"/> false: no faucet hangs over the mold, so no stream is drawn.
    /// </summary>
    public bool TryStartFaucetPour(Vector3 cell, ushort moldId, Vector3 furnace, byte materialId, bool stream = true)
    {
        if (materialId == 0) return false;
        var key = VoxelCoords.BlockCellOf(cell);
        if (_casts.TryGetValue(key, out var state))
        {
            if (state.Cooling || state.Done || state.Recipe.MaterialId != materialId) return false;
        }
        else
        {
            if (ContentRegistry.CastRecipeFor(moldId, materialId) is not { } recipe) return false;
            state = new CastState(recipe);
            _casts[key] = state;
        }
        state.PourInstance = 0;
        state.PourSource = null;
        state.Faucet = VoxelCoords.BlockCellOf(furnace);
        state.FromFaucet = stream;
        return true;
    }

    /// <summary>Turns off the faucet pouring into the mold at <paramref name="cell"/>, keeping what it poured; false
    /// when no faucet pours there.</summary>
    public bool StopFaucetPour(Vector3 cell)
    {
        if (!_casts.TryGetValue(VoxelCoords.BlockCellOf(cell), out var state) || state.Faucet == null) return false;
        state.Faucet = null;
        state.FromFaucet = false;
        return true;
    }

    /// <summary>The cast recipe an empty mold <paramref name="moldId"/> takes from a crucible holding
    /// <paramref name="contents"/>: the molten metal with the most ml among those it casts (the lowest
    /// material id on a tie), or null when it casts none of them.</summary>
    public static CastRecipe? PourRecipe(ushort moldId, CrucibleComponent contents)
    {
        CastRecipe? best = null;
        var bestMl = 0;
        foreach (var metal in contents.Metals)
        {
            if (metal.MoltenMl <= bestMl) continue;
            if (ContentRegistry.CastRecipeFor(moldId, metal.MaterialId) is not { } recipe) continue;
            best = recipe;
            bestMl = metal.MoltenMl;
        }
        return best;
    }

    /// <summary>
    /// Runs every tracked mold: drains the bound crucible into the pocket, then — from the frame
    /// after the pocket fills — cools the cast down. The two are mutually exclusive per frame, so
    /// the Update that completes the fill never also cools (the leftover pour time in it is
    /// discarded, which is a sub-frame cosmetic and keeps the state machine unambiguous).
    /// A pour pauses, keeping everything already poured, whenever its crucible stops being the
    /// selected instance, goes out of <paramref name="reach"/>, is thrown away, runs dry or its button
    /// is let go, and it holds without flowing while the pourer looks away from the mold. A pour not bound
    /// to another player (<see cref="CastState.PourSource"/>) runs against <paramref name="local"/>.
    /// Cells that stopped being their mold (blasts, replacements) throw out a finished cast and
    /// are forgotten; unloaded cells freeze until their chunk is back.
    /// </summary>
    public void Update(
        float dt,
        ChunkManager chunks,
        DropManager drops,
        PlayerContext local,
        float reach,
        KilnManager? kilns = null)
    {
        if (dt <= 0f || _casts.Count == 0) return;
        _stale.Clear();

        foreach (var (key, state) in _casts)
        {
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _)) continue;
            if (id != state.Recipe.MoldId)
            {
                _stale.Add(key);
                continue;
            }

            if (state.Faucet is { } furnace)
            {
                FaucetPour(state, dt, kilns, furnace);
            }
            else if (state.Pouring)
            {
                // A pour bound to another player runs against that player, and pauses once it left
                var pourer = state.PourSource ?? local;
                if (pourer.Present)
                    Pour(key, state, dt, pourer, chunks, reach);
                else
                    Unbind(state);
            }
            else if (state.Cooling)
                Cool(state, dt);
        }

        foreach (var key in _stale)
        {
            if (!_casts.TryGetValue(key, out var state)) continue;
            _casts.Remove(key);
            if (state.Done)
                SpawnResult(state, new Vector3(key.X, key.Y, key.Z), drops);
        }
    }

    private static void Pour(
        (int X, int Y, int Z) key,
        CastState state,
        float dt,
        PlayerContext pourer,
        ChunkManager chunks,
        float reach)
    {
        var inventory = pourer.Inventory;
        var stack = inventory.GetToolStack(state.PourInstance);
        var contents = stack?.Get<CrucibleComponent>() ?? default;
        var material = state.Recipe.MaterialId;
        var center = new Vector3(key.X + 0.5f, key.Y + 0.5f, key.Z + 0.5f);
        if (stack == null
            || !pourer.UseHeld
            || state.PourInstance != inventory.SelectedToolInstance
            || Vector3.Distance(pourer.Eye, center) > reach
            || contents.MoltenOf(material) <= 0)
        {
            Unbind(state);
            return;
        }

        // Looking away holds the pour where it is: it flows again as soon as the aim is back on the mold
        state.Flowing = AimsAt(pourer, chunks, key, reach);
        if (!state.Flowing) return;

        state.PourCarry += PourMlPerSecond * dt;
        var ml = Math.Min((int)state.PourCarry,
            Math.Min(state.Recipe.AmountMl - state.FilledMl, contents.MoltenOf(material)));
        state.PourCarry -= ml;
        state.FilledMl += ml;

        // An emptied metal leaves the vessel's books, so an empty vessel takes any charge next
        var left = contents.With(material, -ml, 0);
        stack.Set(left);
        // A poured-out latex bucket is a plain bucket again
        LiquidVessels.SettleEmpty(inventory, stack);
        var leftMolten = left.MoltenOf(material);

        if (state.FilledMl >= state.Recipe.AmountMl)
        {
            state.Cooling = true;
            state.CoolLeft = state.Recipe.CoolSeconds;
            Unbind(state);
            state.PourCarry = 0f;
        }
        else if (leftMolten == 0)
        {
            Unbind(state);
        }
    }

    // A crucible pour let go: what it poured stays, and the next held right-click binds it again
    private static void Unbind(CastState state)
    {
        state.PourInstance = 0;
        state.Flowing = false;
    }

    /// <summary>Whether <paramref name="pourer"/>'s aim lands on the mold cell <paramref name="key"/> within
    /// <paramref name="reach"/>: the same ray its right-click is judged by.</summary>
    private static bool AimsAt(PlayerContext pourer, ChunkManager chunks, (int X, int Y, int Z) key, float reach) =>
        pourer.Raycast(reach, chunks, out var hit, out _) && VoxelCoords.BlockCellOf(hit) == key;

    /// <summary>The mold cell <paramref name="source"/>'s crucible is pouring into right now (bound to it and
    /// flowing), or null: what the others are shown that player pouring into.</summary>
    public (int X, int Y, int Z)? FlowingCellOf(PlayerContext source)
    {
        foreach (var (key, state) in _casts)
            if (state.Flowing && state.PourSource == source)
                return key;
        return null;
    }

    // A faucet's pour: drains the furnace's molten metal at the crucible's pace; a furnace that is gone or out of the
    // metal turns the faucet off, keeping what was poured
    private static void FaucetPour(CastState state, float dt, KilnManager? kilns, (int X, int Y, int Z) furnace)
    {
        state.PourCarry += PourMlPerSecond * dt;
        var want = Math.Min((int)state.PourCarry, state.Recipe.AmountMl - state.FilledMl);
        var ml = kilns?.Drain(new Vector3(furnace.X, furnace.Y, furnace.Z), state.Recipe.MaterialId, want) ?? 0;
        state.PourCarry -= ml;
        state.FilledMl += ml;
        if (state.FilledMl >= state.Recipe.AmountMl)
        {
            state.Cooling = true;
            state.CoolLeft = state.Recipe.CoolSeconds;
            state.PourCarry = 0f;
            state.Faucet = null;
            state.FromFaucet = false;
        }
        else if (ml == 0 && want > 0)
        {
            state.Faucet = null;
            state.FromFaucet = false;
        }
    }

    private static void Cool(CastState state, float dt)
    {
        state.CoolLeft -= dt;
        if (state.CoolLeft > 0f) return;
        state.Cooling = false;
        state.CoolLeft = 0f;
        state.Done = true;
    }

    /// <summary>
    /// Takes a cooled cast out of the mold. Returns what came out — empty while the mold is still
    /// filling, pouring or cooling. The list is reused between calls, so a caller must consume it
    /// before the next one.
    /// </summary>
    public IReadOnlyList<ushort> Collect(Vector3 cell)
    {
        _collected.Clear();
        var key = VoxelCoords.BlockCellOf(cell);
        if (!_casts.TryGetValue(key, out var state) || !state.Done) return _collected;

        for (var n = 0; n < state.Recipe.ResultCount; n++)
            _collected.Add(state.Recipe.ResultId);
        _casts.Remove(key);
        return _collected;
    }

    /// <summary>
    /// Drops a broken mold's finished cast where the block was and forgets the cell. Metal that
    /// had not set yet is simply lost with the mold.
    /// </summary>
    public void NotifyBlockRemoved(Vector3 cell, DropManager? drops = null)
    {
        var key = VoxelCoords.BlockCellOf(cell);
        if (!_casts.TryGetValue(key, out var state)) return;
        _casts.Remove(key);
        if (drops != null && state.Done)
            SpawnResult(state, new Vector3(key.X, key.Y, key.Z), drops);
    }

    /// <summary>Every mold cell holding a pour, for the molten/cooling render pass; <c>FaucetStream</c> says a faucet
    /// over it is pouring, so its stream is drawn.</summary>
    public IEnumerable<(Vector3 Cell, byte MaterialId, float Fill01, float Cool01, bool Done, ushort ResultId, bool FaucetStream)>
        CastingView()
    {
        foreach (var (key, state) in _casts)
            yield return (new Vector3(key.X, key.Y, key.Z), state.Recipe.MaterialId,
                state.Fill01, state.Cool01, state.Done, state.Recipe.ResultId, state.FromFaucet);
    }

    /// <summary>Every mold cell holding a pour by content name, for <c>stations.json</c> (at most
    /// <see cref="StationNetCodec.MaxEntries"/>). A pour in progress is saved paused: the crucible
    /// or faucet binding is transient and a right-click resumes it.</summary>
    internal List<StationSaveData.CastData> Capture()
    {
        var result = new List<StationSaveData.CastData>();
        foreach (var ((x, y, z), state) in _casts)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            if (SaveNames.NameOf(state.Recipe.MoldId) is not { } mold
                || SaveNames.MaterialNameOf(state.Recipe.MaterialId) is not { } material)
                continue;
            result.Add(new StationSaveData.CastData
            {
                Cell = [x, y, z],
                Mold = mold,
                Material = material,
                FilledMl = state.FilledMl,
                Cooling = state.Cooling,
                CoolLeft = state.CoolLeft,
                Done = state.Done,
            });
        }
        return result;
    }

    /// <summary>Adds the casts saved by <see cref="Capture"/> to an empty registry, all paused. An
    /// entry with a bad cell, a name that no longer resolves or no cast recipe for its mold and
    /// metal is dropped; returns how many were.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.CastData>? saved)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key)
                || !SaveNames.TryResolve(data.Mold, out var mold)
                || !SaveNames.TryResolveMaterial(data.Material, out var material)
                || ContentRegistry.CastRecipeFor(mold, material) is not { } recipe
                || data.FilledMl < 0 || !float.IsFinite(data.CoolLeft))
            {
                skipped++;
                continue;
            }
            _casts[key] = new CastState(recipe)
            {
                FilledMl = Math.Min(data.FilledMl, recipe.AmountMl),
                Cooling = data.Cooling,
                CoolLeft = Math.Clamp(data.CoolLeft, 0f, recipe.CoolSeconds),
                Done = data.Done,
            };
        }
        return skipped;
    }

    /// <summary>Writes every mold cell holding a pour (its recipe by mold and metal, fill, cooling),
    /// for the station broadcast (<see cref="StationNetCodec"/>).</summary>
    internal void WriteNet(PacketWriter writer)
    {
        // At most what a client accepts (StationNetCodec.MaxEntries)
        var leftCasts = Math.Min(_casts.Count, StationNetCodec.MaxEntries);
        writer.Write(leftCasts);
        foreach (var ((x, y, z), state) in _casts)
        {
            if (leftCasts-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.Recipe.MoldId);
            writer.WriteMaterial(state.Recipe.MaterialId);
            writer.Write(state.FilledMl);
            // Running, not merely bound: a held pour aimed away from its mold shows still on every client
            writer.Write(state.Flowing || state.Faucet != null);
            writer.Write(state.FromFaucet);
            writer.Write(state.Cooling);
            writer.Write(state.CoolLeft);
            writer.Write(state.Done);
        }
    }

    // Seconds since the last snapshot a client's mirror took; it runs a pour on for at most MirrorLeadSeconds past it
    private float _sinceSnapshot;

    /// <summary>How far past its last snapshot a client's mirror runs a pour and a cooling on: one and a half station
    /// snapshots, so a pour the server stopped (an emptied crucible) overshoots by at most a sliver before the next one.</summary>
    internal const float MirrorLeadSeconds = (float)(NetworkConfig.NetEntitySyncSeconds * 1.5);

    /// <summary>
    /// A client's frame between station snapshots: a mirrored pour keeps filling at <see cref="PourMlPerSecond"/> (never
    /// past its recipe) and a cooling cast keeps counting down, so the fill rises smoothly instead of stepping at the
    /// snapshot rate; the next snapshot puts both right. Nothing is drained, finished or handed out here.
    /// </summary>
    internal void AnimateMirrors(float deltaTime)
    {
        if (deltaTime <= 0f || _sinceSnapshot >= MirrorLeadSeconds) return;
        var dt = MathF.Min(deltaTime, MirrorLeadSeconds - _sinceSnapshot);
        _sinceSnapshot += dt;
        foreach (var state in _casts.Values)
        {
            if (state.Cooling)
            {
                state.CoolLeft = MathF.Max(0f, state.CoolLeft - dt);
                continue;
            }
            if (state.PourInstance == 0 || state.Done) continue;
            state.PourCarry += PourMlPerSecond * dt;
            var ml = Math.Min((int)state.PourCarry, state.Recipe.AmountMl - state.FilledMl);
            state.PourCarry -= ml;
            state.FilledMl += ml;
        }
    }

    /// <summary>
    /// Replaces the tracked molds with a snapshot written by <see cref="WriteNet"/>: a multiplayer
    /// client's display-only mirror (run on between snapshots by <see cref="AnimateMirrors"/>). An entry whose mold and
    /// metal name no cast recipe this client knows is skipped.
    /// </summary>
    internal void ReadNet(PacketReader reader)
    {
        _sinceSnapshot = 0f;
        _casts.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var moldId = BlockTables.RequireAssigned(reader.ReadId());
            var materialId = reader.ReadMaterial();
            var filled = reader.ReadInt();
            var pouring = reader.ReadBool();
            var fromFaucet = reader.ReadBool();
            var cooling = reader.ReadBool();
            var coolLeft = StationNetCodec.ReadFinite(reader);
            var done = reader.ReadBool();
            if (filled < 0)
                throw new System.IO.InvalidDataException("cast snapshot with negative fill");
            var recipe = ContentRegistry.CastRecipeFor(moldId, materialId);
            if (recipe == null)
                continue;
            _casts[key] = new CastState(recipe)
            {
                FilledMl = Math.Min(filled, recipe.AmountMl),
                // Display only: the mirror never drains anything, it just knows a pour is running
                PourInstance = pouring ? 1 : 0,
                FromFaucet = pouring && fromFaucet,
                Cooling = cooling,
                CoolLeft = coolLeft,
                Done = done,
            };
        }
    }

    private static void SpawnResult(CastState state, Vector3 cell, DropManager drops)
    {
        for (var n = 0; n < state.Recipe.ResultCount; n++)
            drops.Spawn(state.Recipe.ResultId, cell);
    }
}
