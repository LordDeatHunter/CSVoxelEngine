using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Simulation.Leatherwork;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The progress bars of a station under the crosshair (a lit campfire's fuel and cooking slots, a kiln's fuel and
/// melt, a bloomery's fuel, ore and smelt, an anvil's hammering, a mold's pour and cooling): GL-free, so the HUD and
/// the tests read the same numbers. Each builder returns null when the station shows nothing.
/// </summary>
public static class StationBars
{
    /// <summary>The bars of the branch pile at a cell: the sticks it holds while unlit; while it burns, the fuel left across its branches and one bar per
    /// cooking slot.</summary>
    public static List<StationBar>? Campfire(CampfireManager campfires, int x, int y, int z, byte state, int stackMax)
    {
        var max = stackMax >= 2 ? stackMax : 4;
        var branches = BranchPileGenerator.CountWithState(state, max);
        // An unlit pile shows how many sticks it holds toward a full fire
        if (campfires.BurnLeftAt(x, y, z) is not { } left)
            return [new StationBar($"Sticks {branches}/{max}", branches / (float)max, StationBarKind.Fuel)];
        var seconds = (branches - 1) * CampfireManager.BurnSeconds + left;
        var bars = new List<StationBar>
        {
            new($"Fuel {Clock(seconds)}", seconds / (max * CampfireManager.BurnSeconds), StationBarKind.Fuel),
        };
        if (campfires.CookingAt(x, y, z) is not { } slots) return bars;
        foreach (var slot in slots)
        {
            var name = Inventory.DisplayName(slot.IsDone ? slot.OutputId : slot.InputId);
            var progress = slot.TotalTime > 0f ? 1f - Math.Clamp(slot.TimeLeft / slot.TotalTime, 0f, 1f) : 1f;
            bars.Add(slot.IsDone
                ? new StationBar($"{name} ready", 1f, StationBarKind.Done)
                : new StationBar(name, progress, StationBarKind.Progress));
        }
        return bars;
    }

    /// <summary>The bars of a kiln or alloy furnace: fuel, the bake chamber (the unit baking, what waits to be
    /// collected), the melt under way and how full its crucible is.</summary>
    public static List<StationBar>? Kiln(KilnManager.KilnState? kiln)
    {
        if (kiln == null) return null;
        var cap = Math.Max(1, kiln.Profile.FuelCap);
        var burning = kiln.FuelSeconds > 0f && kiln.Lit ? Math.Clamp(kiln.BurnLeft / kiln.FuelSeconds, 0f, 1f) : 0f;
        var bars = kiln.Profile.Electric ? [] : new List<StationBar>
        {
            new(kiln.Lit ? $"Fuel {Clock(KilnManager.BurnSecondsLeft(kiln))}" : $"Fuel {kiln.Fuel}/{cap}",
                (kiln.Fuel + burning) / cap, StationBarKind.Fuel),
        };
        if (kiln.Profile.LiquidCapMl > 0) bars.Add(TankBar(kiln.Profile.LiquidId, kiln.LiquidMl, kiln.Profile.LiquidCapMl));
        AddBake(bars, kiln.Bake);
        if (kiln.Profile.IsVessel)
        {
            AddCarburizer(bars, kiln);
            AddSmeltery(bars, kiln);
            return bars;
        }
        if (!kiln.HasCrucible) return bars;
        if (KilnManager.MeltingMaterial(kiln) != 0)
            bars.Add(new StationBar("Melting", KilnManager.MeltProgress01(kiln), StationBarKind.Progress));
        var capacity = KilnManager.CrucibleCapacityOf(kiln);
        if (capacity > 0 && kiln.Contents.TotalMl > 0)
            bars.Add(new StationBar($"Crucible {(int)MathF.Round(KilnManager.DisplayMoltenMl(kiln))}/{capacity} ml molten",
                KilnManager.DisplayMoltenMl(kiln) / capacity, StationBarKind.Progress));
        return bars;
    }

    // A carburizing smeltery with something packed in: the heat (good or too cold for steel), the pair under way and the
    // steel blooms waiting
    private static void AddCarburizer(List<StationBar> bars, KilnManager.KilnState kiln)
    {
        if (kiln.Profile.Carburize is not { } profile || kiln.Carburizer.IsEmpty) return;
        var carb = kiln.Carburizer;
        if (kiln.Lit && carb.HasPair)
        {
            bars.Add(new StationBar(BloomeryRules.Smelts(carb.Heat) ? "Heat good" : "Heat too cold: pump the bellows",
                carb.Heat, StationBarKind.Fuel));
            bars.Add(new StationBar($"Carburizing, {carb.Blooms} bloom / {carb.Coke} coke", carb.Progress / profile.Seconds,
                StationBarKind.Progress));
        }
        else if (carb.Blooms > 0 || carb.Coke > 0)
            bars.Add(new StationBar($"{carb.Blooms} bloom / {carb.Coke} coke packed", 0f, StationBarKind.Progress));
        if (carb.Done > 0)
            bars.Add(new StationBar($"{Inventory.DisplayName(profile.ResultId)} x{carb.Done} ready", 1f, StationBarKind.Done));
    }

    // A smeltery: the metal its faucets pour, the melt under way and one bar per metal it holds
    private static void AddSmeltery(List<StationBar> bars, KilnManager.KilnState kiln)
    {
        bars.Add(PoursBar(kiln));
        if (KilnManager.MeltingMaterial(kiln) != 0)
            bars.Add(new StationBar("Melting", KilnManager.MeltProgress01(kiln), StationBarKind.Progress));
        var capacity = Math.Max(1, kiln.Profile.VesselMl);
        foreach (var metal in kiln.Contents.Metals)
        {
            var name = MetalName(metal.MaterialId);
            bars.Add(new StationBar(metal.PendingMl > 0 ? $"{name} {metal.MoltenMl} ml + {metal.PendingMl} ml unmelted" : $"{name} {metal.MoltenMl} ml",
                metal.TotalMl / (float)capacity, StationBarKind.Fuel));
        }
    }

    // What a smeltery's faucets pour: the picked metal, or with nothing picked the metal with the most molten ml
    private static StationBar PoursBar(KilnManager.KilnState kiln)
    {
        var pours = KilnManager.PourMaterial(kiln);
        var caption = pours != 0
            ? $"Pours {MetalName(pours)}{(kiln.SelectedMaterial == 0 ? " (most)" : "")}"
            : kiln.SelectedMaterial != 0 ? $"{MetalName(kiln.SelectedMaterial)} picked, none molten" : "Nothing molten to pour";
        return new StationBar(caption, pours != 0 ? 1f : 0f, StationBarKind.Done);
    }

    /// <summary>The bar of a faucet: what the smeltery it is set against pours, or that it is set against none.</summary>
    public static List<StationBar> Faucet(KilnManager.KilnState? smeltery) =>
        smeltery == null ? [new StationBar("Not against a smeltery", 0f, StationBarKind.Done)] : [PoursBar(smeltery)];

    private static void AddBake(List<StationBar> bars, KilnBakeChamber bake)
    {
        if (bake.InputCount > 0)
            bars.Add(new StationBar($"{(bake.Recipe == null ? "Take out" : HotMetals.CanHeat(bake.InputId) ? "Heating" : "Baking")} {Inventory.DisplayName(bake.InputId)} x{bake.InputCount}", bake.Progress01,
                StationBarKind.Progress));
        if (bake.ResultCount > 0)
            bars.Add(new StationBar($"{Inventory.DisplayName(bake.ResultId)} x{bake.ResultCount} ready", 1f, StationBarKind.Done));
    }

    /// <summary>The bars of a bloomery: fuel, ore and, while it burns, the ore being smelted.</summary>
    public static List<StationBar>? Bloomery(BloomeryManager.BloomeryState? state)
    {
        if (state == null) return null;
        var profile = state.Profile;
        var bars = new List<StationBar>
        {
            new($"Fuel {state.Fuel}/{profile.FuelCap}", state.Fuel / (float)Math.Max(1, profile.FuelCap), StationBarKind.Fuel),
            new($"Ore {state.Ore}/{profile.OreCap}", state.Ore / (float)Math.Max(1, profile.OreCap), StationBarKind.Progress),
        };
        if (state.Lit && state.Ore > 0)
            bars.Add(new StationBar("Smelting", state.UnitProgress / BloomeryConfig.SecondsPerOre, StationBarKind.Progress));
        AddBake(bars, state.Heating);
        return bars;
    }

    /// <summary>The bars of a coke oven: its fire, the batch (or what it lacks for one), what waits to be collected and the
    /// liquid in its trough.</summary>
    public static List<StationBar>? CokeOven(CokeOvenState? oven)
    {
        if (oven == null) return null;
        var cap = Math.Max(1, oven.Profile.FuelCap);
        var burning = oven is { Lit: true, FuelSeconds: > 0f } ? Math.Clamp(oven.BurnLeft / oven.FuelSeconds, 0f, 1f) : 0f;
        var bars = new List<StationBar>
        {
            new(oven.Lit ? $"Fuel {Clock(oven.Fuel * oven.FuelSeconds + oven.BurnLeft)}" : $"Fuel {oven.Fuel}/{cap}",
                (oven.Fuel + burning) / cap, StationBarKind.Fuel),
        };
        if (oven.Load > 0)
        {
            var load = $"{Inventory.DisplayName(oven.InputId)} x{oven.Load}";
            bars.Add(new StationBar(oven switch
            {
                { Charges: 0, Recipe: { } recipe } => $"{load}, needs {recipe.InputCount}",
                { Lit: true } => $"{load}, {Clock(oven.BatchSeconds - oven.Progress)} left",
                _ => load,
            }, oven.Progress01, StationBarKind.Progress));
        }
        if (oven.ResultCount > 0)
            bars.Add(new StationBar($"{Inventory.DisplayName(oven.ResultId)} x{oven.ResultCount} ready", 1f, StationBarKind.Done));
        bars.Add(TankBar(oven.Profile.LiquidId, oven.LiquidMl, oven.Profile.TankMl));
        return bars;
    }

    private static StationBar TankBar(byte liquid, int ml, int capMl) =>
        new($"{MetalName(liquid)} {ml}/{capMl} ml", ml / (float)Math.Max(1, capMl), StationBarKind.Progress);

    /// <summary>The bars of a vessel standing on the ground that holds liquid by the ml: how full it is, then one bar per
    /// liquid (its molten ml, and what is still unmelted). Null for a bucket, whose name says what is in it.</summary>
    public static List<StationBar>? StandingCrucible(ItemStack? vessel)
    {
        if (vessel is not { Item.CrucibleCapacityMl: > 0 and var capacity }) return null;
        var contents = vessel.Get<CrucibleComponent>();
        var bars = new List<StationBar>
        {
            new(contents.IsEmpty ? "Empty" : $"Holds {contents.TotalMl}/{capacity} ml", contents.TotalMl / (float)capacity, StationBarKind.Done),
        };
        foreach (var metal in contents.Metals)
        {
            var name = MetalName(metal.MaterialId);
            bars.Add(new StationBar(metal.PendingMl > 0 ? $"{name} {metal.MoltenMl} ml + {metal.PendingMl} ml unmelted" : $"{name} {metal.MoltenMl} ml",
                metal.TotalMl / (float)capacity, StationBarKind.Fuel));
        }
        return bars;
    }

    /// <summary>The bar of a tanning vat whose batch has started: how far it has tanned.</summary>
    public static List<StationBar>? Vat(TanningVatManager.VatState? state) =>
        state is { Progress: > 0f, Bath: { } bath }
            ? [new StationBar("Tanning", TanningRules.Progress01(state, bath), StationBarKind.Progress)]
            : null;

    /// <summary>The bar of an aging block (a salted cheese): how far it has aged, or null when it does not.</summary>
    public static List<StationBar>? Aging(float? progress01) =>
        progress01 is { } progress ? [new StationBar("Aging", progress, StationBarKind.Progress)] : null;

    /// <summary>The bar of a work station with a recipe picked: how far it has been worked.</summary>
    public static List<StationBar>? WorkStation(WorkStationManager.State? state) =>
        state?.Selected is { } recipe
            ? [new StationBar($"Worked {state.Hits}/{recipe.Hits}", state.Hits / (float)Math.Max(1, recipe.Hits), StationBarKind.Progress)]
            : null;

    /// <summary>The bar of a quern whose plate is turning: how far through its rotation it is, null at rest. A spinning
    /// wheel's or a loom's is how far its unit is worked, null until all of its material is in.</summary>
    public static List<StationBar>? Quern(QuernManager.QuernState? state) => state switch
    {
        { Kind: HandStationKind.Grind, Spinning: true } =>
            [new StationBar("Grinding", state.Angle / MathF.Tau, StationBarKind.Progress)],
        { Kind: not HandStationKind.Grind, Loaded01: >= 1f } =>
            [new StationBar(state.Kind == HandStationKind.Spin ? "Spinning" : "Weaving", state.Worked01, StationBarKind.Progress)],
        _ => null,
    };

    /// <summary>The bar of a stamp mill or sawmill holding something: how far the unit being worked is
    /// (<paramref name="seconds"/> a unit at speed 1), captioned with its speed, or why its <paramref name="network"/>
    /// stands still. Null for an empty machine.</summary>
    public static List<StationBar>? Machine(MachineManager.MachineState? state, float seconds, float speed,
        PowerNetwork? network = null) =>
        state is { Count: > 0 }
            ? [new StationBar(Turning(speed, network), seconds > 0f ? Math.Clamp(state.Progress / seconds, 0f, 1f) : 0f,
                StationBarKind.Progress)]
            : null;

    /// <summary>The status line of a machine: what a stamp mill or sawmill holds and how many (every stack of a mix), or
    /// that it is empty, and its speed, and what its picked recipe (or the mix it holds) makes (<paramref name="makes"/>,
    /// null on auto), and a bellows' speed; a stalled or jammed <paramref name="network"/> says so instead of its speed.
    /// A mix short of a part says what it still needs (<paramref name="missing"/>, <see cref="MachineManager.Missing"/>),
    /// and stacks no recipe takes together say so (<paramref name="unworkable"/>).</summary>
    public static string MachineDetail(MachineKind kind, float speed, MachineManager.MachineState? state,
        PowerNetwork? network = null, string? makes = null, IReadOnlyList<(ushort Id, int Count)>? missing = null,
        bool unworkable = false)
    {
        if (kind is MachineKind.Bellows or MachineKind.Drive or MachineKind.Dynamo) return Turning(speed, network);
        if (kind == MachineKind.Assemble)
            return $"{(makes == null ? "No recipe picked" : $"Makes {makes}")}, {Turning(speed, network).ToLowerInvariant()}";
        if (state is not { Held.Count: > 0 })
            return $"Empty{(makes == null ? "" : $", makes {makes}")}, {Turning(speed, network).ToLowerInvariant()}";
        // The first stack's name follows its icon; a mix lists its other stacks after it
        var held = string.Join(", ", state.Held.Select(h => $"{h.Count} {Inventory.DisplayName(h.Id)}"));
        var into = makes == null ? "" : $" into {makes}";
        if (unworkable) return $"{held}: no recipe takes these together";
        return missing is { Count: > 0 }
            ? $"{held}{into}, needs {string.Join(", ", missing.Select(m => $"{m.Count} {Inventory.DisplayName(m.Id)}"))}"
            : $"{held}{into}";
    }

    /// <summary>The status line of a power block that is not a machine (a source, a shaft, a gearbox, a clutch): its speed
    /// and its network's load (draw of capacity), or why it stands still.</summary>
    public static string PowerDetail(PowerNetwork? network, float speed, bool openClutch)
    {
        if (openClutch) return "Disengaged";
        if (network == null) return "Not turning";
        return $"{Turning(speed, network)}, load {network.Draw:0.#} of {network.Capacity:0.#}";
    }

    // A speed as a caption, or why the network stands still: its draw over its capacity, or its gearboxes jammed
    private static string Turning(float speed, PowerNetwork? network = null) => network switch
    {
        { Jammed: true } => "Jammed by its gearboxes",
        { Stalled: true } => "Stalled, overloaded",
        _ => speed > 0f ? $"Speed {speed:0.#}" : "Not turning",
    };

    /// <summary>The status line of a quern, a spinning wheel or a loom that holds something: its name (drawn after its icon),
    /// with how many of the unit's are in where it takes several. Null when empty.</summary>
    public static string? QuernDetail(QuernManager.QuernState? state) =>
        state is not { HasInput: true } ? null
        : state.Needed > 1 ? $"{state.Count}/{state.Needed} {Inventory.DisplayName(state.InputId)}"
        : Inventory.DisplayName(state.InputId);

    /// <summary>The bars of a cast mold: its pour, its cooling or its finished cast, each labeled with the metal and the
    /// milliliters it holds of the milliliters it needs. An empty mold shows one nameless bar at zero, since any metal it
    /// casts may still go in. Null for anything that is not a mold.</summary>
    public static List<StationBar>? Mold(ushort moldId, CastingManager.CastState? cast)
    {
        if (cast != null) return [MoldBar(cast)];
        if (!ContentRegistry.IsCastMold(moldId)) return null;
        // A casting basin takes 100 ml of one liquid and 400 ml of another
        var amounts = new SortedSet<int>();
        foreach (var recipe in ContentRegistry.CastRecipesList)
            if (recipe.MoldId == moldId)
                amounts.Add(recipe.AmountMl);
        return [new StationBar($"0/{string.Join(" or ", amounts)}ml", 0f, StationBarKind.Progress)];
    }

    // One cast cell's bar: filling, then cooling, then done
    private static StationBar MoldBar(CastingManager.CastState cast)
    {
        var label = $"{MetalName(cast.Recipe.MaterialId)} {cast.FilledMl}/{cast.Recipe.AmountMl}ml";
        if (cast.Done) return new StationBar($"{label}, ready", 1f, StationBarKind.Done);
        // A cold liquid (latex, milk) has no heat to lose: it sets
        var hot = ContentRegistry.MoltenMaterialById(cast.Recipe.MaterialId) is not { Hot: false };
        if (cast.Cooling) return new StationBar($"{label}, {(hot ? "cooling" : "setting")}", cast.Cool01, StationBarKind.Progress);
        return new StationBar(label, cast.Fill01, StationBarKind.Progress);
    }

    // A molten material's display name, for a bar's caption
    private static string MetalName(byte materialId) =>
        ContentRegistry.MoltenMaterialById(materialId)?.MetalName ?? $"material {materialId}";

    // Seconds as m:ss
    private static string Clock(float seconds)
    {
        var whole = Math.Max(0, (int)MathF.Ceiling(seconds));
        return $"{whole / 60}:{whole % 60:00}";
    }
}
