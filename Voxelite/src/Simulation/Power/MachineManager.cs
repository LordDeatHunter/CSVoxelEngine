using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// The powered machines (plans/TODO.md P-21): the machine blocks of the power networks (<see cref="PowerKind.Machine"/>)
/// worked at their network's speed. A stamp mill, a sawmill or another that takes items
/// (<see cref="MachineKinds.HoldsInput"/>) holds a stack of one input (up to
/// <see cref="MachineConfig.InputCap"/>, put in by right-click, <see cref="TryInsert"/>) and works one unit (its recipe's
/// input count) for its block's <see cref="PowerProfile.Seconds"/> at speed 1 by the recipe its player picked
/// (<see cref="Pick"/>, <see cref="MachineRecipes"/>; the first that takes the input until one is picked), throwing the
/// recipe's result and byproducts out on top of itself; a
/// mechanical bellows strokes the tuyere it stands against every <see cref="MachineConfig.BellowsStrokeSeconds"/> at speed
/// 1. A stamp mill or a sawmill also moves items through the chests against it by its side roles (<see cref="Ports"/>,
/// plans/TODO.md P-20): every <see cref="MachineConfig.PortSeconds"/> it pulls an input it has a recipe for from a chest
/// on a pulling side, and what it makes goes into a chest or an item pipe (<see cref="PipeManager.Deliver"/>) on a pushing
/// side, or out on top of it when none takes it.
/// Everything here is the authoritative side's (singleplayer, the server); a client mirrors what each machine holds, its
/// progress and its stroke clock from the station snapshot (<see cref="WriteNet"/>), for the look-at label and the
/// moving parts (<see cref="Motion"/>), and carries them on between snapshots (<see cref="UpdateMirror"/>). A machine
/// whose block is gone drops what it held. Main thread only.
/// </summary>
public sealed class MachineManager(
    Func<(int X, int Y, int Z), bool>? pipedWater = null,
    Action<(int X, int Y, int Z), float>? strike = null,
    Func<(int X, int Y, int Z), bool>? hammerHasWork = null)
{
    /// <summary>What one stamp mill or sawmill holds: its stacks (one input, or one per part of a mix, each id once), and
    /// how far the unit being worked is.</summary>
    public sealed class MachineState
    {
        /// <summary>Every stack held, in the order they went in, each id once and never empty.</summary>
        public List<(ushort Id, int Count)> Held { get; } = [];

        /// <summary>Seconds of work done on the current unit, at speed 1.</summary>
        public float Progress;

        /// <summary>The first stack's id (the one input of a plain recipe), or 0 when empty.</summary>
        public ushort InputId => Held.Count > 0 ? Held[0].Id : (ushort)0;

        /// <summary>How many the first stack holds (the one input of a plain recipe), or 0 when empty.</summary>
        public int Count => Held.Count > 0 ? Held[0].Count : 0;

        /// <summary>How many of <paramref name="id"/> the machine holds.</summary>
        public int CountOf(ushort id)
        {
            foreach (var (held, count) in Held)
                if (held == id) return count;
            return 0;
        }

        /// <summary>The distinct ids held.</summary>
        public List<ushort> Ids() => Held.Select(h => h.Id).ToList();

        /// <summary>Adds <paramref name="count"/> to the stack of <paramref name="id"/>, starting one when there is none.</summary>
        public void Add(ushort id, int count)
        {
            for (var i = 0; i < Held.Count; i++)
                if (Held[i].Id == id)
                {
                    Held[i] = (id, Held[i].Count + count);
                    return;
                }
            Held.Add((id, count));
        }

        /// <summary>Takes <paramref name="count"/> off the stack of <paramref name="id"/>, dropping a stack that empties.</summary>
        public void Spend(ushort id, int count)
        {
            for (var i = 0; i < Held.Count; i++)
            {
                if (Held[i].Id != id) continue;
                if (Held[i].Count <= count) Held.RemoveAt(i);
                else Held[i] = (id, Held[i].Count - count);
                return;
            }
        }
    }

    private readonly Dictionary<(int X, int Y, int Z), MachineState> _machines = new();
    private readonly Dictionary<(int X, int Y, int Z), (MachineKind Kind, int Index)> _picks = new();
    private readonly Dictionary<(int X, int Y, int Z), float> _strokeClocks = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();
    private readonly Dictionary<(int X, int Y, int Z), MachineStatus> _statuses = new();
    // Where each machine's last finished unit went: Running, or what fell out on top and why
    private readonly Dictionary<(int X, int Y, int Z), MachineStatus> _outputs = new();
    private float _portClock;

    /// <summary>Where each machine's working parts stand in their cycle, for the part pass.</summary>
    public MachineMotion Motion { get; } = new();

    /// <summary>The seconds one work cycle of a machine takes at speed 1: a stroke, or a unit of what it holds.</summary>
    public static float CycleSeconds(PowerProfile profile) =>
        profile.Machine == MachineKind.Bellows ? MachineConfig.BellowsStrokeSeconds : profile.Seconds;

    /// <summary>
    /// How far the machine at <paramref name="cell"/> is through the work cycle it is really working, 0..1, or null
    /// while it has no work: a bellows always strokes, a trip hammer while the station under it has something to hit
    /// (the world's <c>hammerHasWork</c>), an assembler once a recipe is picked (whether its chests hold the
    /// ingredients is the server's to know), and a machine that holds a stack while it works a unit of it. Reads only
    /// what a client mirrors, so both sides answer alike.
    /// </summary>
    public float? WorkCycle((int X, int Y, int Z) cell, PowerProfile profile, ChunkManager chunks)
    {
        var seconds = CycleSeconds(profile);
        if (seconds <= 0f) return null;
        if (!MachineKinds.Strokes(profile.Machine))
            return _machines.TryGetValue(cell, out var state) && Working(cell, profile.Machine, state, chunks) != null
                ? state.Progress / seconds
                : null;
        var works = profile.Machine switch
        {
            MachineKind.Hammer => hammerHasWork?.Invoke(cell) ?? false,
            MachineKind.Assemble => PickAt(cell, MachineKind.Assemble) != MachineRecipes.Auto,
            _ => true,
        };
        return works && _strokeClocks.TryGetValue(cell, out var clock) ? clock / seconds : null;
    }

    /// <summary>
    /// One frame of a client's mirror: every stroke clock and every unit under way runs on at its machine's speed until
    /// the next snapshot sets it right, and the working parts follow (<see cref="Motion"/>). Nothing is worked: a clock
    /// that runs out only starts over.
    /// </summary>
    public void UpdateMirror(float deltaTime, ChunkManager chunks, PowerManager power)
    {
        if (deltaTime <= 0f) return;
        var networks = power.Networks;
        for (var n = 0; n < networks.Count; n++)
        foreach (var cell in networks[n].Cells)
        {
            var seconds = CycleSeconds(cell.Profile);
            var turned = deltaTime * networks[n].SpeedOf(cell.Cell);
            if (!cell.Works || seconds <= 0f || turned <= 0f) continue;
            if (MachineKinds.Strokes(cell.Profile.Machine))
            {
                if (_strokeClocks.TryGetValue(cell.Cell, out var clock)) _strokeClocks[cell.Cell] = (clock + turned) % seconds;
            }
            else if (_machines.TryGetValue(cell.Cell, out var state)
                     && Working(cell.Cell, cell.Profile.Machine, state, chunks) != null)
                state.Progress = (state.Progress + turned) % seconds;
        }
        Motion.Update(deltaTime, this, chunks, power);
    }

    // The recipe the machine is working a unit of now, or null while what it holds waits
    private MachineRecipe? Working((int X, int Y, int Z) cell, MachineKind kind, MachineState state, ChunkManager chunks) =>
        Judge(cell, kind, state, chunks, out var recipe).Works ? recipe : null;

    /// <summary>What the machine at <paramref name="cell"/> is doing or waits for, as the last <see cref="Update"/> decided it
    /// (the authoritative side's; a client is sent it in a <see cref="MachineReport"/>).</summary>
    public MachineStatus StatusAt((int X, int Y, int Z) cell) =>
        _statuses.GetValueOrDefault(cell, new MachineStatus(MachineWait.NoPower));

    // Whether a turning machine works what it holds (by recipe) or waits: for input, for a recipe that takes its stacks, for
    // enough of every part or, an ore washer, for water
    private MachineStatus Judge((int X, int Y, int Z) cell, MachineKind kind, MachineState? state, ChunkManager chunks,
        out MachineRecipe? recipe)
    {
        recipe = null;
        if (state is not { Held.Count: > 0 })
        {
            var pick = PickAt(cell, kind);
            return new MachineStatus(MachineWait.NoInput, pick == MachineRecipes.Auto ? (ushort)0 : MachineRecipes.For(kind)[pick].InputIds[0]);
        }
        recipe = RecipeFor(cell, kind, state);
        if (recipe == null) return new MachineStatus(MachineWait.WrongInput, state.InputId);
        if (Missing(recipe, state) is [var (id, count), ..]) return new MachineStatus(MachineWait.MissingPart, id, count);
        if (kind == MachineKind.Wash && !Watered(cell, chunks)) return new MachineStatus(MachineWait.NoWater);
        return _outputs.GetValueOrDefault(cell);
    }

    // Why a machine's network does not turn it, or Running while it does
    private static MachineWait Drive(PowerNetwork? network, float speed) => network switch
    {
        { Jammed: true } => MachineWait.GearsJammed,
        { Stalled: true } => MachineWait.Overloaded,
        _ => speed > 0f ? MachineWait.Running : MachineWait.NoPower,
    };

    /// <summary>The recipe the <paramref name="kind"/> machine at <paramref name="cell"/> works what it holds by (its
    /// pick, or the first that takes every stack), or null when none takes them together.</summary>
    public MachineRecipe? RecipeFor((int X, int Y, int Z) cell, MachineKind kind, MachineState state) =>
        MachineRecipes.Resolve(kind, PickAt(cell, kind), state.Ids());

    /// <summary>What a machine holding <paramref name="state"/> still lacks for one unit of <paramref name="recipe"/>: each
    /// part (or the one input) short, with how many more it needs. Empty once a unit can be worked.</summary>
    public static List<(ushort Id, int Count)> Missing(MachineRecipe recipe, MachineState state)
    {
        var missing = new List<(ushort Id, int Count)>();
        if (recipe.Mix != null)
        {
            foreach (var (id, count) in recipe.Mix)
                if (state.CountOf(id) < count) missing.Add((id, count - state.CountOf(id)));
        }
        else if (state.Count < recipe.InputCount) missing.Add((state.InputId, recipe.InputCount - state.Count));
        return missing;
    }

    /// <summary>Each machine's side roles: which sides pull input from a chest and which push output into one.</summary>
    public SideRoles Ports { get; } = new(SideRoles.MachineDefault);

    /// <summary>What the machine at <paramref name="cell"/> holds, or null when it holds nothing.</summary>
    public MachineState? StateAt((int X, int Y, int Z) cell) => _machines.GetValueOrDefault(cell);

    /// <summary>The recipe the <paramref name="kind"/> machine at <paramref name="cell"/> was set to work (an index into
    /// <see cref="MachineRecipes.For"/>), or <see cref="MachineRecipes.Auto"/> when nobody set one.</summary>
    public int PickAt((int X, int Y, int Z) cell, MachineKind kind) =>
        _picks.TryGetValue(cell, out var pick) && pick.Kind == kind ? pick.Index : MachineRecipes.Auto;

    /// <summary>Sets the <paramref name="kind"/> machine at <paramref name="cell"/> to work recipe <paramref name="pick"/>
    /// (or <see cref="MachineRecipes.Auto"/>); false when it is none of that kind's. What it holds stays: a stack the new
    /// recipe does not take waits, unworked, to be taken back.</summary>
    public bool Pick((int X, int Y, int Z) cell, MachineKind kind, int pick)
    {
        if (!MachineKinds.HasRecipes(kind) || !MachineRecipes.IsPick(kind, pick)) return false;
        if (pick == MachineRecipes.Auto) _picks.Remove(cell);
        else _picks[cell] = (kind, pick);
        return true;
    }

    /// <summary>The machine kind of the block at <paramref name="cell"/> (<see cref="MachineKind.None"/> for none); a
    /// machine structure's part answers with its anchor's.</summary>
    public static MachineKind KindAt(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BlockType.ById[id] is { } type
            ? (type.Power ?? (type.MultiblockAnchorId != 0 ? BlockType.ById[type.MultiblockAnchorId]?.Power : null))?.Machine
              ?? MachineKind.None
            : MachineKind.None;

    /// <summary>The cell a machine's state is kept under: a machine structure's anchor for any of its cells, else the
    /// cell itself.</summary>
    public static (int X, int Y, int Z) AnchorOf(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out var anchor, out _, out var type) && type?.Power != null
            ? ((int)anchor.X, (int)anchor.Y, (int)anchor.Z)
            : cell;

    /// <summary>Whether the <paramref name="kind"/> machine at <paramref name="cell"/> would take <paramref name="inputId"/>
    /// beside what it holds: some recipe its pick allows takes every stack together with it (a mix's parts, or more of
    /// its one input).</summary>
    public bool Takes((int X, int Y, int Z) cell, MachineKind kind, ushort inputId)
    {
        var ids = _machines.TryGetValue(cell, out var state) ? state.Ids() : [];
        if (!ids.Contains(inputId)) ids.Add(inputId);
        return MachineRecipes.Resolve(kind, PickAt(cell, kind), ids) != null;
    }

    /// <summary>
    /// Puts up to <paramref name="count"/> of <paramref name="inputId"/> into the <paramref name="kind"/> machine at
    /// <paramref name="cell"/>: only what a recipe its pick allows takes together with every stack it already holds
    /// (<see cref="Takes"/>: more of its one input, or another part of the mix it holds), each stack up to
    /// <see cref="MachineConfig.InputCap"/>. Anything else is refused, so a wrong mix never forms and a missing part
    /// never stops the others going in. Returns how many it took.
    /// </summary>
    public int TryInsert((int X, int Y, int Z) cell, MachineKind kind, ushort inputId, int count)
    {
        if (count <= 0 || !Takes(cell, kind, inputId)) return 0;
        if (!_machines.TryGetValue(cell, out var state))
        {
            state = new MachineState();
            _machines[cell] = state;
        }
        var taken = Math.Min(count, MachineConfig.InputCap - state.CountOf(inputId));
        if (taken <= 0) return 0;
        state.Add(inputId, taken);
        return taken;
    }

    /// <summary>Takes everything the machine at <paramref name="cell"/> holds out of it, every stack; false when it holds
    /// nothing.</summary>
    public bool TryTake((int X, int Y, int Z) cell, out List<(ushort Id, int Count)> held)
    {
        held = [];
        if (!_machines.Remove(cell, out var state) || state.Held.Count == 0) return false;
        held = state.Held;
        return true;
    }

    /// <summary>
    /// One authoritative frame: drops what a machine whose block is gone held, lets the stamp mills and sawmills pull from
    /// the chests on their pulling sides every <see cref="MachineConfig.PortSeconds"/>, then works every machine of
    /// <paramref name="power"/>'s turning networks. A finished unit goes into the chests on the machine's pushing sides,
    /// and what none takes out on top of it; a bellows stroke calls <paramref name="pumpBellows"/> with its cell and
    /// <see cref="MachineConfig.BellowsStrokeFallBlocks"/>.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, PowerManager power, DropManager drops, ChestManager chests,
        PipeManager pipes, Func<(int X, int Y, int Z), float, bool> pumpBellows)
    {
        if (deltaTime <= 0f) return;
        SweepGone(chunks, drops);
        _portClock -= deltaTime;
        var pull = _portClock <= 0f;
        if (pull) _portClock = MachineConfig.PortSeconds;
        foreach (var (cell, profile, speed) in power.Machines())
        {
            // A track drive works the carts beside it (Railway.RailWorld) and a dynamo its wires (Electricity), not a stack
            // or a stroke of its own
            if (profile.Machine is MachineKind.Drive or MachineKind.Dynamo) continue;
            if (profile.Machine == MachineKind.Bellows)
            {
                Stroke(cell, speed, deltaTime, MachineConfig.BellowsStrokeSeconds,
                    at => pumpBellows(at, MachineConfig.BellowsStrokeFallBlocks));
                continue;
            }
            // A trip hammer lands a hit on the work station under it at its pace (the world's strike, when it has one)
            if (profile.Machine == MachineKind.Hammer)
            {
                if (strike != null) Stroke(cell, speed, deltaTime, profile.Seconds, at => strike(at, profile.Seconds / speed));
                continue;
            }
            // An assembler crafts its picked recipe out of the chests on its pulling sides once a stroke
            var drive = Drive(power.NetworkAt(cell), speed);
            if (profile.Machine == MachineKind.Assemble)
            {
                if (drive != MachineWait.Running) _statuses[cell] = new MachineStatus(drive);
                else if (pull) _statuses[cell] = JudgeAssembler(cell, chunks, chests, out _, out _);
                Stroke(cell, speed, deltaTime, profile.Seconds, at => Assemble(at, chunks, chests, pipes, drops));
                continue;
            }
            if (pull) PullInput(cell, profile.Machine, chunks, chests);
            var state = _machines.GetValueOrDefault(cell);
            MachineRecipe? recipe = null;
            var status = drive == MachineWait.Running
                ? Judge(cell, profile.Machine, state, chunks, out recipe)
                : new MachineStatus(drive);
            _statuses[cell] = status;
            if (!status.Works || state == null || recipe == null) continue;
            state.Progress += deltaTime * speed;
            if (state.Progress < profile.Seconds) continue;
            state.Progress = 0f;
            if (recipe.Mix != null)
                foreach (var (id, count) in recipe.Mix) state.Spend(id, count);
            else state.Spend(state.InputId, recipe.InputCount);
            ThrowOut(cell, recipe, chunks, chests, pipes, drops);
            if (state.Held.Count == 0) _machines.Remove(cell);
        }
        Motion.Update(deltaTime, this, chunks, power);
    }

    // Takes one stack's worth (up to the room left for it) of an input the machine would take beside what it already
    // holds (TryInsert's rule, so a mix's missing part is pulled while a full part is passed over), from the first chest
    // on a pulling side that has one
    private void PullInput((int X, int Y, int Z) cell, MachineKind kind, ChunkManager chunks, ChestManager chests)
    {
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            if (!Ports.Pulls(cell, face)) continue;
            foreach (var chest in ChestsAt(cell, face, chunks, chests))
                for (var slot = 0; slot < chest.SlotCount; slot++)
                {
                    var stack = chest[slot];
                    if (stack.IsEmpty || stack.Instance != null) continue;
                    var taken = TryInsert(cell, kind, stack.Id, stack.Count);
                    if (taken <= 0) continue;
                    chest.Set(slot, stack with { Count = stack.Count - taken });
                    return;
                }
        }
    }

    // One finished unit: the result and byproducts go into the chests and pipes on the pushing sides in turn, and what
    // none of them takes falls out on top of the machine, which its status then tells (_outputs)
    private void ThrowOut((int X, int Y, int Z) cell, MachineRecipe recipe, ChunkManager chunks, ChestManager chests,
        PipeManager pipes, DropManager drops)
    {
        // Out on top of the machine, a structure's whole height up
        var height = chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var machineId, out _)
            ? BlockType.ById[machineId]?.Multiblock?.Size.Y ?? 1
            : 1;
        var top = new Vector3(cell.X, cell.Y + height, cell.Z);
        var receivers = false;
        ushort spilled = 0;
        foreach (var (id, count) in recipe.Byproducts.Prepend((recipe.ResultId, recipe.ResultCount)))
        {
            var left = count;
            for (var face = 0; face < SideRoles.Faces.Length && left > 0; face++)
            {
                if (!Ports.Pushes(cell, face)) continue;
                foreach (var (own, at) in MachineSides.Against(chunks, cell, face))
                {
                    var link = MachineSides.LinkAt(chunks, at, face);
                    if (link == SideLink.None || left <= 0) continue;
                    receivers = true;
                    left -= link == SideLink.Pipe ? pipes.Deliver(at, own, id, left, chunks, chests, this)
                        : chests.Open(chunks, at.X, at.Y, at.Z) is { } chest ? ChestTransfer.Place(chest, id, left)
                        : 0;
                }
            }
            if (left > 0 && spilled == 0) spilled = id;
            drops.Spawn(id, top, left);
        }
        if (spilled == 0) _outputs.Remove(cell);
        else _outputs[cell] = new MachineStatus(receivers ? MachineWait.OutputFull : MachineWait.Spilling, spilled);
    }

    // One craft of the assembler's picked recipe: when the chests on its pulling sides hold every ingredient, they are
    // taken out (AssemblerStock) and the result is pushed out like a machine's; else nothing happens
    private void Assemble((int X, int Y, int Z) cell, ChunkManager chunks, ChestManager chests, PipeManager pipes,
        DropManager drops)
    {
        _statuses[cell] = JudgeAssembler(cell, chunks, chests, out var recipe, out var sources);
        if (recipe is not { Ingredients: { } needs } || !AssemblerStock.TrySpend(sources, needs)) return;
        ThrowOut(cell, recipe, chunks, chests, pipes, drops);
        _statuses[cell] = _outputs.GetValueOrDefault(cell);
    }

    // Whether a turning assembler has a recipe picked and its chests (sources) hold one craft of it
    private MachineStatus JudgeAssembler((int X, int Y, int Z) cell, ChunkManager chunks, ChestManager chests,
        out MachineRecipe? recipe, out List<ChestState> sources)
    {
        recipe = null;
        sources = [];
        var pick = PickAt(cell, MachineKind.Assemble);
        if (pick == MachineRecipes.Auto) return new MachineStatus(MachineWait.NoRecipe);
        recipe = MachineRecipes.For(MachineKind.Assemble)[pick];
        for (var face = 0; face < SideRoles.Faces.Length; face++)
            if (Ports.Pulls(cell, face)) sources.AddRange(ChestsAt(cell, face, chunks, chests));
        if (AssemblerStock.Short(sources, recipe.Ingredients!) is not var (id, count)) return _outputs.GetValueOrDefault(cell);
        return new MachineStatus(sources.TrueForAll(c => c.IsEmpty) ? MachineWait.NoInput : MachineWait.MissingPart, id, count);
    }

    // The chests against side face of the machine
    private static List<ChestState> ChestsAt((int X, int Y, int Z) cell, int face, ChunkManager chunks, ChestManager chests)
    {
        var found = new List<ChestState>();
        foreach (var (_, at) in MachineSides.Against(chunks, cell, face))
            if (chests.Open(chunks, at.X, at.Y, at.Z) is { } chest) found.Add(chest);
        return found;
    }

    /// <summary>Whether water reaches the machine at <paramref name="cell"/>: a water cell (<see cref="BlockType.IsWater"/>)
    /// beside, below or above it, or a fluid pipe against it that pulls from water (the world's
    /// <c>FluidPipeManager.SuppliesWater</c>, when it was handed one).</summary>
    public bool Watered((int X, int Y, int Z) cell, ChunkManager chunks)
    {
        foreach (var (dx, dy, dz) in SideRoles.Faces)
        {
            if (!chunks.TryGetCell(cell.X + dx, cell.Y + dy, cell.Z + dz, out var id, out _)) continue;
            if (BlockType.IsWater(id)) return true;
        }
        return pipedWater?.Invoke(cell) ?? false;
    }

    // A bellows strokes once its clock has run a stroke's length at its network's speed; a still one keeps its place,
    // as its parts do, and goes on from there
    private void Stroke((int X, int Y, int Z) cell, float speed, float deltaTime, float seconds,
        Action<(int X, int Y, int Z)> act)
    {
        if (speed <= 0f) return;
        var clock = _strokeClocks.GetValueOrDefault(cell) + deltaTime * speed;
        if (clock >= seconds)
        {
            clock -= seconds;
            act(cell);
        }
        _strokeClocks[cell] = clock;
    }

    // A loaded machine cell that no longer holds a machine its input fits drops the input where it stood
    private void SweepGone(ChunkManager chunks, DropManager drops)
    {
        _stale.Clear();
        foreach (var (cell, state) in _machines)
        {
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) == null) continue;
            var kind = KindAt(chunks, cell);
            if (!state.Held.TrueForAll(h => MachineRecipes.Accepts(kind, h.Id))) _stale.Add(cell);
        }
        foreach (var cell in _stale)
        {
            _machines.Remove(cell, out var state);
            foreach (var (id, count) in state!.Held)
                drops.Spawn(id, new Vector3(cell.X, cell.Y, cell.Z), count);
        }

        // Plain loops: this runs every frame
        _stale.Clear();
        foreach (var cell in _strokeClocks.Keys)
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) != null
                && !MachineKinds.Strokes(KindAt(chunks, cell)))
                _stale.Add(cell);
        foreach (var cell in _stale) _strokeClocks.Remove(cell);

        _stale.Clear();
        foreach (var cell in Ports.Cells)
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) != null && KindAt(chunks, cell) == MachineKind.None) _stale.Add(cell);
        foreach (var cell in _stale) Ports.Forget(cell);

        _stale.Clear();
        foreach (var cell in _statuses.Keys)
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) != null && !MachineKinds.HasRecipes(KindAt(chunks, cell))) _stale.Add(cell);
        foreach (var cell in _stale)
        {
            _statuses.Remove(cell);
            _outputs.Remove(cell);
        }

        _stale.Clear();
        foreach (var (cell, pick) in _picks)
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) != null && KindAt(chunks, cell) != pick.Kind) _stale.Add(cell);
        foreach (var cell in _stale) _picks.Remove(cell);
    }

    /// <summary>Writes every machine holding something (at most <see cref="StationNetCodec.MaxEntries"/>), the picked
    /// recipes, the stroke clocks and then the side roles, for the station snapshot: what a client's look-at label
    /// shows, its wrench panel reads and its machines' parts move by.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var count = Math.Min(_machines.Count, StationNetCodec.MaxEntries);
        writer.Write(count);
        foreach (var ((x, y, z), state) in _machines.Take(count))
        {
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write((byte)state.Held.Count);
            foreach (var (id, held) in state.Held)
            {
                writer.WriteId(id);
                writer.Write(held);
            }
            writer.Write(state.Progress);
        }
        var picks = Math.Min(_picks.Count, StationNetCodec.MaxEntries);
        writer.Write(picks);
        foreach (var ((x, y, z), pick) in _picks.Take(picks))
        {
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write((byte)pick.Kind);
            writer.Write(pick.Index);
        }
        var clocks = Math.Min(_strokeClocks.Count, StationNetCodec.MaxEntries);
        writer.Write(clocks);
        foreach (var ((x, y, z), clock) in _strokeClocks.Take(clocks))
        {
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write(clock);
        }
        Ports.WriteNet(writer);
    }

    /// <summary>Replaces the machines and their side roles with a snapshot written by <see cref="WriteNet"/> (a client's
    /// display-only mirror; a client never works a machine).</summary>
    internal void ReadNet(PacketReader reader)
    {
        var count = StationNetCodec.ReadCount(reader);
        _machines.Clear();
        for (var i = 0; i < count; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var stacks = reader.ReadByte();
            if (stacks is 0 or > MachineConfig.MaxMixParts)
                throw new System.IO.InvalidDataException($"machine holding {stacks} stacks");
            var state = new MachineState();
            for (var s = 0; s < stacks; s++)
            {
                var input = BlockTables.RequireAssigned(reader.ReadId());
                var held = reader.ReadInt();
                if (held is <= 0 or > MachineConfig.InputCap || state.CountOf(input) > 0)
                    throw new System.IO.InvalidDataException($"machine holding {held} of a stack");
                state.Add(input, held);
            }
            state.Progress = Math.Max(0f, StationNetCodec.ReadFinite(reader));
            _machines[cell] = state;
        }
        var picks = StationNetCodec.ReadCount(reader);
        _picks.Clear();
        for (var i = 0; i < picks; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var kind = (MachineKind)reader.ReadByte();
            var index = reader.ReadInt();
            if (index == MachineRecipes.Auto || !Pick(cell, kind, index))
                throw new System.IO.InvalidDataException($"machine pick {kind}/{index}");
        }
        var clocks = StationNetCodec.ReadCount(reader);
        _strokeClocks.Clear();
        for (var i = 0; i < clocks; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            _strokeClocks[cell] = Math.Max(0f, StationNetCodec.ReadFinite(reader));
        }
        Ports.ReadNet(reader);
    }

    /// <summary>Every machine holding something by content name, for <c>stations.json</c> (at most
    /// <see cref="StationNetCodec.MaxEntries"/>).</summary>
    internal List<StationSaveData.MachineData> Capture() => _machines
        .Take(StationNetCodec.MaxEntries)
        .Select(pair => new StationSaveData.MachineData
        {
            Cell = [pair.Key.X, pair.Key.Y, pair.Key.Z],
            Input = SaveNames.NameOf(pair.Value.InputId),
            Count = pair.Value.Count,
            Mix = pair.Value.Held.Count > 1
                ? pair.Value.Held.Skip(1)
                    .Select(h => new StationSaveData.MachinePartData { Input = SaveNames.NameOf(h.Id), Count = h.Count })
                    .ToList()
                : null,
            Progress = pair.Value.Progress,
        })
        .ToList();

    /// <summary>Every picked recipe by its machine kind and recipe name, for <c>stations.json</c> (at most
    /// <see cref="StationNetCodec.MaxEntries"/>).</summary>
    internal List<StationSaveData.MachinePickData> CapturePicks() => _picks
        .Take(StationNetCodec.MaxEntries)
        .Select(pair => new StationSaveData.MachinePickData
        {
            Cell = [pair.Key.X, pair.Key.Y, pair.Key.Z],
            Kind = pair.Value.Kind.ToString(),
            Recipe = MachineRecipes.For(pair.Value.Kind)[pair.Value.Index].Name,
        })
        .ToList();

    /// <summary>Adds the picks saved by <see cref="CapturePicks"/>; an entry with a bad cell or kind, or a recipe that no
    /// longer exists, is dropped. Returns how many were dropped.</summary>
    internal int RestorePicks(IReadOnlyList<StationSaveData.MachinePickData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var cell)
                || !Enum.TryParse<MachineKind>(data.Kind, out var kind))
            {
                skipped++;
                continue;
            }
            var index = MachineRecipes.IndexOf(kind, data.Recipe);
            if (index == MachineRecipes.Auto || !Pick(cell, kind, index)) skipped++;
        }
        return skipped;
    }

    /// <summary>Adds the machines saved by <see cref="Capture"/>; an entry with a bad cell, count or an input that no
    /// longer resolves is dropped. Returns how many were dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.MachineData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var cell) || data.Input == null
                || !SaveNames.TryResolve(data.Input, out var input) || data.Count <= 0)
            {
                skipped++;
                continue;
            }
            var state = new MachineState { Progress = float.IsFinite(data.Progress) ? Math.Max(0f, data.Progress) : 0f };
            state.Add(input, Math.Min(data.Count, MachineConfig.InputCap));
            // The further parts of a mix; one that no longer resolves is dropped with the rest of the entry's count kept
            foreach (var part in (data.Mix ?? []).Take(MachineConfig.MaxMixParts - 1))
            {
                if (part?.Input == null || !SaveNames.TryResolve(part.Input, out var id) || part.Count <= 0
                    || state.CountOf(id) > 0)
                {
                    skipped++;
                    continue;
                }
                state.Add(id, Math.Min(part.Count, MachineConfig.InputCap));
            }
            _machines[cell] = state;
        }
        return skipped;
    }
}
