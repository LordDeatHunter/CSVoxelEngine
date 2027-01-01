using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Crucibles;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation;

/// <summary>
/// Block-entity registry for mud brick kilns, keyed by the structure's anchor cell (the volume's
/// minimum corner). How a kiln behaves comes from its anchor block's <see cref="KilnProfile"/>
/// (<see cref="KilnState.Profile"/>): it stores up to <see cref="KilnProfile.FuelCap"/> units of
/// one fuel item; striking it with a firestarter burns one unit at once and the next whenever the
/// burn timer runs out, so a plain kiln with four coal stays lit for four minutes and then goes
/// out.
///
/// <para>
/// A kiln also holds one crucible. Right-clicking a melt input into it charges the vessel with
/// <em>pending</em> metal; a lit kiln then turns <see cref="MeltChunkMl"/> of that pending charge
/// molten every <see cref="KilnProfile.MeltSeconds"/> of its profile. Melting only
/// <em>pauses</em> when the fire goes out or the vessel is taken — <see cref="KilnState.MeltLeft"/> simply stops ticking — so relighting
/// resumes the partial chunk instead of starting it over. <see cref="MeltProgress01"/> and
/// <see cref="DisplayMoltenMl"/> are what the render pass reads, and neither depends on
/// <see cref="KilnState.Lit"/>, so the pool never drops when the last unit burns out.
/// </para>
///
/// <para>
/// The per-frame <see cref="Update"/> doubles as the structure's integrity sweep: nothing but
/// mining goes through <c>BlockEditor.RemoveBlock</c>, so a blast that takes a cell (a part
/// <em>or</em> the anchor) would otherwise leave the rest standing as invisible solid blocks.
/// <see cref="KilnState.AnchorId"/> is what lets the sweep revert a kiln whose anchor cell is
/// already gone. Only kilns get this: a future multiblock that is not a kiln would need its own
/// registry, or a generic one.
/// </para>
///
/// Main thread only, like <see cref="QuernManager"/> and <see cref="CampfireManager"/>. Fuel,
/// fire, crucible and melt progress are saved to <c>stations.json</c> (<see cref="Capture"/>,
/// <see cref="Restore"/>).
/// </summary>
public sealed class KilnManager
{
    /// <summary>Milliliters that turn molten per melt interval while a kiln burns, the same for
    /// every kiln: a faster kiln (<see cref="KilnProfile.MeltSpeed"/>) shortens the interval
    /// rather than melting bigger chunks.</summary>
    public const int MeltChunkMl = 100;

    /// <summary>Live state of one kiln structure.</summary>
    public sealed class KilnState
    {
        /// <summary>Block id of the anchor this kiln was registered with. Remembered so the
        /// integrity sweep can revert the structure even when the anchor cell itself is gone.</summary>
        public ushort AnchorId;

        /// <summary>How this kiln behaves, derived from <see cref="AnchorId"/>'s block whenever
        /// the kiln is registered, restored or mirrored (<see cref="ProfileOf"/>); never saved or
        /// sent.</summary>
        public KilnProfile Profile = KilnProfile.Default;

        /// <summary>Which way the opening points (engine face index 0..3).</summary>
        public int Facing;

        /// <summary>Unburnt units waiting in the hearth, 0..<see cref="KilnProfile.FuelCap"/>.</summary>
        public int Fuel;

        /// <summary>Item id of the stored fuel; 0 when the hearth is empty.</summary>
        public ushort FuelItemId;

        /// <summary>Seconds one stored unit burns for.</summary>
        public float FuelSeconds;

        /// <summary>Milliliters of liquid fuel in the tank (<see cref="KilnProfile.LiquidCapMl"/>), burnt once no
        /// <see cref="Fuel"/> unit is left.</summary>
        public int LiquidMl;

        /// <summary>Whether the kiln is burning right now.</summary>
        public bool Lit;

        /// <summary>Seconds left on the unit currently burning.</summary>
        public float BurnLeft;

        /// <summary>Whether a crucible is standing in the hearth.</summary>
        public bool HasCrucible;

        /// <summary>Item id of that crucible; 0 when the slot is empty.</summary>
        public ushort CrucibleItemId;

        /// <summary>What the crucible holds. Moves back onto the item's stack when it is taken
        /// out, and is lost when the structure is broken.</summary>
        public CrucibleComponent Contents;

        /// <summary>Seconds of fire still owed on the chunk currently melting. Counts down only
        /// while the kiln is lit, so taking the fire away pauses the chunk rather than
        /// restarting it.</summary>
        public float MeltLeft;

        /// <summary>The molten metal a faucet on this smeltery pours (<see cref="Select"/>), 0 for none picked: then
        /// it pours the metal with the most molten ml (<see cref="PourMaterial"/>).</summary>
        public byte SelectedMaterial;

        /// <summary>The bake chamber (<see cref="KilnBakeChamber"/>), used when the profile's
        /// <see cref="KilnProfile.BakeCap"/> is above 0.</summary>
        public KilnBakeChamber Bake = new();

        /// <summary>The carburizer (<see cref="KilnCarburizer"/>), used when the profile has a
        /// <see cref="KilnProfile.Carburize"/>.</summary>
        public KilnCarburizer Carburizer = new();
    }

    private readonly Dictionary<(int X, int Y, int Z), KilnState> _kilns = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();
    private readonly List<Vector3> _litCells = new();
    private readonly List<Vector3> _flueCells = new();

    /// <summary>The share of its draw the electric furnace at an anchor gets, 0..1 (<c>Electricity.ElectricManager</c>);
    /// null where no networks run.</summary>
    internal Func<(int X, int Y, int Z), float>? ElectricShare { get; set; }

    /// <summary>Whether the kiln holds something its heat would work on: a charge to melt or a load to bake.</summary>
    public static bool HasWork(KilnState state) => (HoldsMetal(state) && MeltingPendingMl(state) > 0) || state.Bake.Recipe != null;

    /// <summary>Whether any kiln is tracked, for render early-out.</summary>
    public bool HasAny => _kilns.Count > 0;

    /// <summary>
    /// Particle/light origins of every lit kiln, one entry each. The entry is the flame's world
    /// position minus <see cref="FireParticleSystem.SpawnOffset"/>, so the particle system (which
    /// adds that offset back) spawns exactly at its layout's <see cref="KilnLayout.FireLocal"/> and the point
    /// light lands the usual 0.65 blocks above it — still under the kiln's lintel.
    /// </summary>
    public IReadOnlyList<Vector3> LitCells => _litCells;

    /// <summary>Smoke origins of every lit kiln: the mouth of its flue (<see cref="KilnLayout.FlueLocal"/>), in
    /// the same form as <see cref="LitCells"/>.</summary>
    public IReadOnlyList<Vector3> FlueCells => _flueCells;

    /// <summary>
    /// Registers a kiln structure (or refreshes the facing and anchor id of one already known),
    /// so a converted kiln is tracked from the frame it went up.
    /// </summary>
    public void Ensure(Vector3 anchor, int facing, ushort anchorId)
    {
        var key = KeyOf(anchor);
        var created = !_kilns.TryGetValue(key, out var state);
        if (created)
        {
            state = new KilnState();
            _kilns[key] = state;
        }
        state!.Facing = facing;
        state.AnchorId = anchorId;
        state.Profile = ProfileOf(anchorId);
        // A fresh melt owes a whole chunk's fire: a smeltery never stands a crucible (which restarts it), so without
        // this a cold one would show its first chunk already melted
        if (created) state.MeltLeft = state.Profile.MeltSeconds;
    }

    /// <summary>The kiln profile of the block <paramref name="anchorId"/>, or
    /// <see cref="KilnProfile.Default"/> when that block is not (or no longer) a kiln.</summary>
    public static KilnProfile ProfileOf(ushort anchorId) => BlockType.ById[anchorId]?.Kiln ?? KilnProfile.Default;

    /// <summary>Live state of the kiln anchored at this cell, or null when none is tracked.</summary>
    public KilnState? StateAt(int x, int y, int z) => _kilns.GetValueOrDefault((x, y, z));

    /// <summary>
    /// Puts one unit of <paramref name="fuel"/> into a tracked kiln. Refuses anything that is not
    /// a fuel, a full hearth, and a second kind of fuel while another is already stored.
    /// </summary>
    public bool TryAddFuel(Vector3 anchor, Item fuel)
    {
        if (!_kilns.TryGetValue(KeyOf(anchor), out var state) || state.Profile.Electric) return false;
        if (!StationFuel.Accepts(state.Profile.FuelTag, fuel)) return false;
        if (state.Fuel >= state.Profile.FuelCap) return false;
        if (state.Fuel > 0 && state.FuelItemId != fuel.Id) return false;

        state.FuelItemId = fuel.Id;
        state.FuelSeconds = fuel.FuelSeconds;
        state.Fuel++;
        return true;
    }

    /// <summary>Pours up to <paramref name="ml"/> of <paramref name="liquid"/> into the tank of the hearth at
    /// <paramref name="anchor"/> and returns how much it took: none when it burns no such liquid.</summary>
    public int AddLiquid(Vector3 anchor, byte liquid, int ml)
    {
        if (liquid == 0 || !_kilns.TryGetValue(KeyOf(anchor), out var state) || state.Profile.LiquidId != liquid) return 0;
        var taken = Math.Clamp(ml, 0, Math.Max(0, state.Profile.LiquidCapMl - state.LiquidMl));
        state.LiquidMl += taken;
        return taken;
    }

    // Seconds of fire in an amount of the liquid the hearth burns
    private static float LiquidSeconds(KilnState state, int ml) =>
        ml > 0 && ContentRegistry.MoltenMaterialById(state.Profile.LiquidId) is { } liquid ? liquid.BurnSeconds * ml / 1000f : 0f;

    /// <summary>Seconds a lit kiln still burns on everything it holds.</summary>
    public static float BurnSecondsLeft(KilnState state) =>
        state.BurnLeft + state.Fuel * state.FuelSeconds + LiquidSeconds(state, state.LiquidMl);

    // Puts the next unit of fuel, else the next sip of liquid, on the fire; false when there is neither
    private static bool Stoke(KilnState state)
    {
        if (state.Fuel > 0)
        {
            state.Fuel--;
            state.BurnLeft += state.FuelSeconds;
            return true;
        }
        var sip = Math.Min(KilnConfig.LiquidSipMl, state.LiquidMl);
        if (sip <= 0) return false;
        state.LiquidMl -= sip;
        state.BurnLeft += LiquidSeconds(state, sip);
        return true;
    }

    /// <summary>
    /// Whether a vessel holding <paramref name="contents"/> can take one more charge of <paramref name="recipe"/> in a
    /// kiln that may (<paramref name="canAlloy"/>, a smeltery) or may not alloy: the metal has to mix with what the
    /// vessel holds (<see cref="AlloyRules.CanMix"/>: one metal in a crucible, any in a smeltery) and the charge has to
    /// fit inside <paramref name="capacityMl"/>, every metal, pending and molten, counted together.
    /// </summary>
    public static bool CanAccept(CrucibleComponent contents, MeltRecipe recipe, int capacityMl, bool canAlloy) =>
        AlloyRules.CanMix(contents, recipe.MaterialId, canAlloy) && contents.TotalMl + recipe.AmountMl <= capacityMl
        && (contents.Holds(recipe.MaterialId) || contents.Metals.Count < CrucibleComponent.MaxMetals);

    /// <summary>Whether this kiln holds metal right now: a crucible stands in it, or it is its own vessel.</summary>
    public static bool HoldsMetal(KilnState state) => state.HasCrucible || state.Profile.IsVessel;

    /// <summary>The metal this kiln's next melt chunk melts, or 0 when nothing may melt
    /// (<see cref="AlloyRules.NextToMelt"/>).</summary>
    public static byte MeltingMaterial(KilnState state) =>
        HoldsMetal(state) ? AlloyRules.NextToMelt(state.Contents) : (byte)0;

    /// <summary>The molten metal a faucet on this smeltery pours: the picked one while any of it is molten; with
    /// nothing picked, the metal with the most molten ml; 0 when a picked metal ran out or nothing is molten.</summary>
    public static byte PourMaterial(KilnState state)
    {
        if (state.SelectedMaterial == 0) return state.Contents.MostMoltenMaterial;
        return state.Contents.MoltenOf(state.SelectedMaterial) > 0 ? state.SelectedMaterial : (byte)0;
    }

    /// <summary>Picks the metal a faucet on the smeltery at <paramref name="anchor"/> pours: a metal molten in it, or 0
    /// to clear the pick. Refused for a kiln that is not its own vessel.</summary>
    public bool Select(Vector3 anchor, byte materialId)
    {
        if (!_kilns.TryGetValue(KeyOf(anchor), out var state) || !state.Profile.IsVessel) return false;
        if (materialId != 0 && state.Contents.MoltenOf(materialId) <= 0) return false;
        state.SelectedMaterial = materialId;
        return true;
    }

    /// <summary>Takes up to <paramref name="maxMl"/> of molten <paramref name="materialId"/> out of the smeltery at
    /// <paramref name="anchor"/> (a faucet's pour); returns how much it took, 0 when it holds none or is gone.</summary>
    public int Drain(Vector3 anchor, byte materialId, int maxMl)
    {
        if (maxMl <= 0 || !_kilns.TryGetValue(KeyOf(anchor), out var state) || !state.Profile.IsVessel) return 0;
        var ml = Math.Min(maxMl, state.Contents.MoltenOf(materialId));
        if (ml > 0)
            state.Contents = state.Contents.With(materialId, -ml, 0);
        return ml;
    }

    /// <summary>Pending ml of the metal currently melting; what one melt chunk is taken from.</summary>
    private static int MeltingPendingMl(KilnState state) => state.Contents.PendingOf(MeltingMaterial(state));

    /// <summary>The molten material the drawn pool is tinted as: the metal with the most molten ml,
    /// else the one melting into an empty pool, else 0.</summary>
    public static byte PoolMaterial(KilnState state) =>
        state.Contents.MostMoltenMaterial is var molten and not 0 ? molten : MeltingMaterial(state);

    /// <summary>How much this kiln's vessel holds: its own <see cref="KilnProfile.VesselMl"/> for a smeltery, else its
    /// crucible's capacity; 0 when the crucible slot is empty.</summary>
    public static int CrucibleCapacityOf(KilnState state) =>
        state.Profile.IsVessel ? state.Profile.VesselMl : ItemRegistry.TryGet(state.CrucibleItemId)?.CrucibleCapacityMl ?? 0;

    /// <summary>
    /// How far through the chunk currently melting this kiln is, 0..1 — what makes the rendered
    /// pool rise continuously between the 100 ml bookkeeping steps. Deliberately carries no
    /// <see cref="KilnState.Lit"/> term: the flag flips off the frame the last unit burns out,
    /// and gating on it would drop the drawn surface by a whole chunk at burn-out and snap it
    /// back on relight. A kiln that was never lit still reads 0, because
    /// <see cref="KilnState.MeltLeft"/> sits at a whole <see cref="KilnProfile.MeltSeconds"/> until
    /// the first lit tick.
    /// </summary>
    public static float MeltProgress01(KilnState state) =>
        MeltingMaterial(state) != 0
            ? 1f - MathUtils.Clamp01(state.MeltLeft / state.Profile.MeltSeconds)
            : 0f;

    /// <summary>
    /// Milliliters of molten metal the render pass should draw: the settled pool (every metal)
    /// plus the fraction of the chunk currently melting. Continuous across a melt tick (the 100 ml
    /// the bookkeeping moves is exactly the fraction this was already showing) and across burn-out.
    /// </summary>
    public static float DisplayMoltenMl(KilnState state) =>
        state.Contents.MoltenMl
        + MeltProgress01(state) * Math.Min(MeltChunkMl, MeltingPendingMl(state));

    /// <summary>
    /// Milliliters of solid charge the render pass should still show waiting over the pool: the
    /// exact complement of <see cref="DisplayMoltenMl"/>, so drawn pending plus drawn molten
    /// always equals <see cref="CrucibleComponent.TotalMl"/> and the lump shrinks by precisely
    /// what the pool gains.
    /// </summary>
    public static float DisplayPendingMl(KilnState state) =>
        state.Contents.PendingMl
        - MeltProgress01(state) * Math.Min(MeltChunkMl, MeltingPendingMl(state));

    /// <summary>
    /// The pile of solid charge waiting over the pool, bottom to top, at most <see cref="KilnRenderer.MaxPendingLumps"/>
    /// pieces (the topmost kept): one stack per metal with pending ml, each piece drawn as an input that melts into that
    /// metal (<see cref="CrucibleCharge.PieceOf"/>), so a charge of copper, tin and lead shows all three. The metal melting
    /// now lies on top and its top piece shrinks with <see cref="DisplayPendingMl"/>; every other stack's last piece is
    /// scaled to its leftover share of a unit, so the pile's volume is the pending charge.
    /// </summary>
    public static List<(ushort ItemId, float Scale)> PendingPile(KilnState state)
    {
        var pile = new List<(ushort ItemId, float Scale)>();
        var melting = MeltingMaterial(state);
        var others = 0;
        foreach (var metal in state.Contents.Metals)
        {
            if (metal.PendingMl <= 0 || metal.MaterialId == melting) continue;
            AddStack(pile, state, metal.MaterialId, metal.PendingMl);
            others += metal.PendingMl;
        }
        // The melting metal's share of the drawn charge: all of it but what the other stacks hold
        if (melting != 0) AddStack(pile, state, melting, DisplayPendingMl(state) - others);
        if (pile.Count > KilnRenderer.MaxPendingLumps) pile.RemoveRange(0, pile.Count - KilnRenderer.MaxPendingLumps);
        return pile;
    }

    private static void AddStack(List<(ushort ItemId, float Scale)> pile, KilnState state, byte material, float pendingMl)
    {
        var item = CrucibleCharge.PieceOf(state.Contents, material);
        if (item == 0) return;
        var (count, lastScale) = KilnRenderer.PendingStack(pendingMl,
            ContentRegistry.MeltRecipeForInput(item)?.AmountMl ?? MeltChunkMl);
        for (var i = 0; i < count; i++)
            pile.Add((item, i == count - 1 ? lastScale : 1f));
    }

    /// <summary>
    /// Stands a crucible in the hearth, with whatever the vessel was carrying. Refuses an
    /// untracked kiln and one that already holds a crucible. The melt timer restarts here: the
    /// item's stack carries no timer of its own, so taking a vessel out mid-chunk and putting it
    /// straight back re-melts that partial chunk.
    /// </summary>
    public bool TryPlaceCrucible(Vector3 anchor, ushort itemId, CrucibleComponent contents)
    {
        if (!_kilns.TryGetValue(KeyOf(anchor), out var state)) return false;
        if (state.HasCrucible || state.Profile.IsVessel || !state.Profile.HoldsCrucible) return false;
        // A bucket, or a crucible holding latex, has no business in a fire
        if (!LiquidVessels.MayStandAsCrucible(itemId, contents)) return false;

        state.HasCrucible = true;
        state.CrucibleItemId = itemId;
        state.Contents = contents;
        state.MeltLeft = state.Profile.MeltSeconds;
        return true;
    }

    /// <summary>Lifts the crucible back out, contents and all, and empties the slot.</summary>
    public bool TryTakeCrucible(Vector3 anchor, out ushort itemId, out CrucibleComponent contents)
    {
        itemId = 0;
        contents = default;
        if (!_kilns.TryGetValue(KeyOf(anchor), out var state) || !state.HasCrucible) return false;

        itemId = state.CrucibleItemId;
        contents = state.Contents;
        state.HasCrucible = false;
        state.CrucibleItemId = 0;
        state.Contents = default;
        return true;
    }

    /// <summary>
    /// Charges the vessel (the crucible, or a smeltery itself) with one unit of <paramref name="inputId"/>, as pending
    /// metal a fire still has to melt. Refuses anything with no melt recipe, a kiln holding no vessel, and a vessel
    /// whose metals the charge may not join (<see cref="CanAccept"/>) or with no room.
    /// Needs no fire — loading is cold work, and so is nothing else: alloying waits for the fire.
    /// </summary>
    public bool TryInsertMelt(Vector3 anchor, ushort inputId)
    {
        var recipe = ContentRegistry.MeltRecipeForInput(inputId);
        if (recipe == null) return false;
        if (!_kilns.TryGetValue(KeyOf(anchor), out var state) || !HoldsMetal(state)) return false;
        if (!CanAccept(state.Contents, recipe, CrucibleCapacityOf(state), state.Profile.CanAlloy)) return false;

        state.Contents = state.Contents.With(recipe.MaterialId, 0, recipe.AmountMl) with { PendingInputId = inputId };
        return true;
    }

    /// <summary>Loads one unit of <paramref name="inputId"/> into the kiln's bake chamber (<see cref="KilnBakeChamber.TryLoad"/>
    /// under the profile's <see cref="KilnProfile.BakeCap"/>, or its <see cref="KilnProfile.ReheatCap"/> for a cold metal
    /// piece). Needs no fire.</summary>
    public bool TryLoadBake(Vector3 anchor, ushort inputId) =>
        _kilns.TryGetValue(KeyOf(anchor), out var state) && state.Bake.TryLoad(inputId, ChamberCap(state, inputId));

    // Metal only heats where nothing better is made of it: a vessel standing in the fire melts it, a working carburizer
    // makes steel of it
    private static int ChamberCap(KilnState state, ushort inputId)
    {
        if (!HotMetals.CanHeat(inputId)) return state.Profile.BakeCap;
        var melts = HoldsMetal(state) && ContentRegistry.MeltRecipeForInput(inputId) != null;
        var carburizes = state.Profile.Carburize is { } carburize && carburize.InputId == inputId && state.Carburizer.Works(carburize);
        return melts || carburizes ? 0 : state.Profile.ReheatCap;
    }

    /// <summary>Hands what the bake chamber finished to <paramref name="output"/>; false when nothing waits.</summary>
    public bool TryCollectBake(Vector3 anchor, List<ushort> output) =>
        _kilns.TryGetValue(KeyOf(anchor), out var state) && state.Bake.TryCollect(output);

    /// <summary>Packs one iron bloom or coke into the smeltery's carburizer (<see cref="KilnCarburizer.TryLoad"/>).</summary>
    public bool TryLoadCarburize(Vector3 anchor, ushort itemId) =>
        _kilns.TryGetValue(KeyOf(anchor), out var state) && state.Profile.Carburize is { } profile
        && state.Carburizer.TryLoad(itemId, profile);

    /// <summary>Fits the smeltery's carburizer part (<see cref="KilnCarburizer.TryFit"/>) when <paramref name="itemId"/> is
    /// that part; false when it is not, the smeltery needs none or has it already.</summary>
    public bool TryFitCarburizer(Vector3 anchor, ushort itemId) =>
        _kilns.TryGetValue(KeyOf(anchor), out var state) && state.Profile.Carburize is { Fitting: { } fitting } profile
        && fitting.ItemId == itemId && state.Carburizer.TryFit(profile);

    /// <summary>Hands the finished steel blooms to <paramref name="output"/>; false when none wait.</summary>
    public bool TryCollectCarburized(Vector3 anchor, List<ushort> output) =>
        _kilns.TryGetValue(KeyOf(anchor), out var state) && state.Profile.Carburize is { } profile
        && state.Carburizer.TryCollect(output, profile);

    /// <summary>
    /// A landing on the bellows at <paramref name="bellows"/> after a fall of <paramref name="fallBlocks"/>: every lit
    /// carburizing smeltery with a tuyere there heats up (<see cref="KilnCarburizer.Press"/>), as a bloomery does. True
    /// when one did.
    /// </summary>
    public bool PressBellows((int X, int Y, int Z) bellows, float fallBlocks)
    {
        var pumped = false;
        foreach (var (key, state) in _kilns)
        {
            if (!state.Lit || state.Profile.Carburize is not { } profile) continue;
            var size = BlockType.ById[state.AnchorId]?.Multiblock?.Size.X ?? 2;
            if (!profile.IsTuyere((bellows.X - key.X, bellows.Y - key.Y, bellows.Z - key.Z), state.Facing, size)) continue;
            pumped |= state.Carburizer.Press(fallBlocks);
        }
        return pumped;
    }

    /// <summary>Whether a strike would light this kiln: tracked, unlit and holding fuel.</summary>
    public bool CanIgnite(Vector3 anchor) =>
        _kilns.TryGetValue(KeyOf(anchor), out var state) && !state.Lit && (state.Fuel > 0 || state.LiquidMl > 0);

    /// <summary>Lights the kiln, spending the first unit of its fuel right away.</summary>
    public bool Ignite(Vector3 anchor)
    {
        if (!CanIgnite(anchor)) return false;

        var state = _kilns[KeyOf(anchor)];
        state.Lit = true;
        state.BurnLeft = 0f;
        Stoke(state);
        if (state.Profile.Carburize != null) state.Carburizer.Ignite();
        RefreshCells();
        return true;
    }

    /// <summary>
    /// Drops a broken kiln's unburnt fuel at <paramref name="dropCell"/> (the mined cell — never
    /// a point in front of the opening, which can sit inside a wall) and forgets the structure.
    /// </summary>
    public void NotifyBlockRemoved(Vector3 anchor, Vector3 dropCell, DropManager? drops)
    {
        var key = KeyOf(anchor);
        if (!_kilns.TryGetValue(key, out var state)) return;
        _kilns.Remove(key);
        SpawnFuel(state, dropCell, drops);
        SpawnCrucible(state, dropCell, drops);
        SpawnBake(state, dropCell, drops);
        RefreshCells();
    }

    /// <summary>Every tracked kiln, for the casting run's render pass.</summary>
    public IEnumerable<(Vector3 Anchor, int Facing, KilnState State)> KilnView()
    {
        foreach (var (key, state) in _kilns)
            yield return (new Vector3(key.X, key.Y, key.Z), state.Facing, state);
    }

    /// <summary>
    /// Burns down lit kilns and sweeps broken ones. A structure whose anchor cell no longer holds
    /// its anchor block, or that lost any cell of its volume, is reverted to the block it was
    /// built from, drops its fuel and is forgotten — that is the only cleanup a blast gets, since
    /// <see cref="ExplosionManager"/> clears cells without knowing about structures. A kiln with a cell
    /// in an unloaded chunk freezes instead, so a half-loaded structure is never mangled.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops)
    {
        if (deltaTime <= 0f || _kilns.Count == 0) return;
        _stale.Clear();
        var changed = false;

        foreach (var (key, state) in _kilns)
        {
            var anchor = new Vector3(key.X, key.Y, key.Z);
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;

            var anchorType = BlockType.ById[state.AnchorId];
            if (anchorType == null)
            {
                _stale.Add(key);
                continue;
            }

            // The anchor cell itself is gone or was overwritten: revert whatever parts survive
            var anchorHeld = chunks.TryGetCell(key.X, key.Y, key.Z, out var anchorCellId, out _)
                && anchorCellId == state.AnchorId;
            if (!anchorHeld)
            {
                _stale.Add(key);
                continue;
            }

            // A part was blasted out; an unloaded cell is not a verdict, so freeze on that (a one-cell stove has no parts)
            if (anchorType.Multiblock != null && !Multiblock.IsIntact(chunks, anchor, state.Facing, anchorType, out var anyUnloaded)
                && !anyUnloaded)
            {
                _stale.Add(key);
                continue;
            }

            // An electric furnace runs whenever it has work and power, slower on a short supply
            var heat = deltaTime;
            if (state.Profile.Electric)
            {
                var share = HasWork(state) ? ElectricShare?.Invoke(key) ?? 0f : 0f;
                state.Lit = share > 0f;
                heat *= share;
            }

            if (state.Lit && HoldsMetal(state))
                Melt(state, heat);
            if (state.Lit)
                state.Bake.Tick(heat * state.Profile.BakeSpeed);
            if (state.Profile.Carburize is { } carburize)
                state.Carburizer.Tick(deltaTime, state.Lit, carburize);

            if (!state.Lit || state.Profile.Electric) continue;
            state.BurnLeft -= deltaTime;
            while (state.BurnLeft <= 0f)
            {
                if (Stoke(state)) continue;
                state.Lit = false;
                state.BurnLeft = 0f;
                changed = true;
                break;
            }
        }

        foreach (var key in _stale)
        {
            if (!_kilns.TryGetValue(key, out var state)) continue;
            _kilns.Remove(key);
            changed = true;

            var anchor = new Vector3(key.X, key.Y, key.Z);
            RevertStructure(chunks, state, anchor);
            drops.SpawnFitting(state.AnchorId, anchor);
            SpawnFuel(state, anchor, drops);
            SpawnCrucible(state, anchor, drops);
            SpawnBake(state, anchor, drops);
        }

        if (changed)
            RefreshCells();
    }

    /// <summary>
    /// One lit kiln's melt step. Runs off the pre-burn <see cref="KilnState.Lit"/> flag, so the
    /// frame the fuel runs out still melts. A smeltery then turns the full sets of molten parts into
    /// their alloys (<see cref="AlloyRules.Resolve"/>). The timer carries its overshoot, which is what keeps
    /// <see cref="MeltProgress01"/> continuous across a tick and lets one big dt melt several chunks.
    /// </summary>
    private static void Melt(KilnState state, float deltaTime)
    {
        var melting = MeltingMaterial(state);
        if (melting != 0)
        {
            state.MeltLeft -= deltaTime;
            while (state.MeltLeft <= 0f && melting != 0)
            {
                var melted = Math.Min(MeltChunkMl, state.Contents.PendingOf(melting));
                state.Contents = state.Contents.With(melting, melted, -melted);
                state.MeltLeft += state.Profile.MeltSeconds;
                melting = MeltingMaterial(state);
            }
        }
        // Nothing left to melt: park a full chunk so the next charge starts from scratch
        if (melting == 0)
            state.MeltLeft = state.Profile.MeltSeconds;
        if (state.Profile.CanAlloy)
            state.Contents = AlloyRules.Resolve(state.Contents, ContentRegistry.AlloyRecipes);
    }

    /// <summary>
    /// Puts a broken kiln's cells back to its source block.
    /// The anchor's own block must still resolve; its fuel and crucible are handed back
    /// separately by the caller.
    /// </summary>
    private static void RevertStructure(ChunkManager chunks, KilnState state, Vector3 anchor)
    {
        // A one-cell stove has no parts to put back
        if (BlockType.ById[state.AnchorId] is not { Multiblock: not null } anchorType) return;

        var touchedChunks = new HashSet<Vector3>();
        Multiblock.Revert(chunks, anchor, state.Facing, anchorType, null, touchedChunks);
        foreach (var chunkPos in touchedChunks)
            if (chunks.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(chunks);
    }

    private static (int X, int Y, int Z) KeyOf(Vector3 anchor) => VoxelCoords.BlockCellOf(anchor);

    private static void SpawnFuel(KilnState state, Vector3 cell, DropManager? drops)
    {
        if (drops == null || state.Fuel <= 0 || state.FuelItemId == 0 || !StationFuel.IsSolid(state.FuelItemId)) return;
        drops.Spawn(state.FuelItemId, cell, state.Fuel);
        state.Fuel = 0;
    }

    /// <summary>
    /// Drops a broken kiln's crucible at <paramref name="cell"/> and empties the slot. Its unmelted charge drops
    /// beside it as the pieces it was charged as (<see cref="CrucibleCharge.TakeUnmelted"/>); its molten metal is lost:
    /// the vessel drops as a plain item and the drop carries no component.
    /// </summary>
    private static void SpawnCrucible(KilnState state, Vector3 cell, DropManager? drops)
    {
        if (!state.HasCrucible) return;
        if (state.CrucibleItemId != 0)
            drops?.Spawn(state.CrucibleItemId, cell);
        var unmelted = new List<ushort>();
        CrucibleCharge.TakeUnmelted(state.Contents, unmelted);
        drops?.SpawnAll(unmelted, cell);
        state.HasCrucible = false;
        state.CrucibleItemId = 0;
        state.Contents = default;
    }

    /// <summary>Drops a broken kiln's bake chamber and carburizer, unfinished and finished units alike, at
    /// <paramref name="cell"/>.</summary>
    private static void SpawnBake(KilnState state, Vector3 cell, DropManager? drops)
    {
        if (drops == null) return;
        var spilled = new List<ushort>();
        state.Bake.Spill(spilled);
        if (state.Profile.Carburize is { } carburize)
            state.Carburizer.Spill(spilled, carburize);
        drops.SpawnAll(spilled, cell);
    }

    private void RefreshCells()
    {
        _litCells.Clear();
        _flueCells.Clear();
        foreach (var (key, state) in _kilns)
        {
            // An electric furnace's coils glow in its model: no flame, no smoke
            if (!state.Lit || state.Profile.Electric) continue;
            var anchor = new Vector3(key.X, key.Y, key.Z);
            var layout = state.Profile.Layout;
            _litCells.Add(layout.ToWorld(anchor, state.Facing, layout.FireLocal)
                - FireParticleSystem.SpawnOffset);
            _flueCells.Add(layout.ToWorld(anchor, state.Facing, layout.FlueLocal)
                - FireParticleSystem.SpawnOffset);
        }
    }

    /// <summary>Every tracked kiln by content name, for <c>stations.json</c> (<see cref="KilnSnapshots.Capture"/>).</summary>
    internal List<StationSaveData.KilnData> Capture() => KilnSnapshots.Capture(_kilns);

    /// <summary>Adds the kilns saved by <see cref="Capture"/> to an empty registry
    /// (<see cref="KilnSnapshots.Restore"/>); returns how many things were dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.KilnData>? saved)
    {
        var skipped = KilnSnapshots.Restore(saved, _kilns);
        RefreshCells();
        return skipped;
    }

    /// <summary>Writes every tracked kiln for the station broadcast (<see cref="KilnSnapshots.Write"/>).</summary>
    internal void WriteNet(PacketWriter writer) => KilnSnapshots.Write(writer, _kilns);

    /// <summary>
    /// Replaces the tracked kilns with a snapshot written by <see cref="WriteNet"/>: a multiplayer
    /// client's display-only mirror, which never runs <see cref="Update"/> (its integrity sweep
    /// would revert cells only the server may write).
    /// </summary>
    internal void ReadNet(PacketReader reader)
    {
        KilnSnapshots.Read(reader, _kilns);
        RefreshCells();
    }
}
