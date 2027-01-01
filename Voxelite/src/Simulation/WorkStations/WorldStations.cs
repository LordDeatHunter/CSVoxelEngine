using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Museum;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Simulation.Smithing;

namespace VoxelEngine.Simulation.WorkStations;

/// <summary>
/// Every station and block entity players work at (fires, mills, chests, metalworks, machines and the pipes and power between
/// them): owns their managers, wires them to each other and runs their part of the frame. On a client they are mirrors of the
/// server's. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class WorldStations
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly FluidManager _fluids;
    private readonly DropManager _drops;
    private readonly Simulation.Ingots.GeneratedIngotPiles _generatedIngots = new();

    /// <summary>The chests that hold state (a block entity registry; authoritative worlds only, a client keeps
    /// only what the server sends the chest it has open).</summary>
    public ChestManager Chests { get; } = new();

    /// <summary>The logs standing on tree stumps (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Stumps.StumpManager Stumps { get; } = new();

    /// <summary>The big machines being built (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Building.BuildingSiteManager Sites { get; } = new();

    /// <summary>The tap holes' latex and the taps draining them (authoritative on a server and in singleplayer, a mirror
    /// of the holes on a client).</summary>
    public Simulation.Tapping.TapManager Taps { get; } = new();

    /// <summary>The milkings under way (authoritative on a server and in singleplayer, empty on a client).</summary>
    public Simulation.Milking.MilkingManager Milkings { get; } = new();

    /// <summary>The ingots resting in ingot piles (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Ingots.IngotPileManager IngotPiles { get; } = new();

    /// <summary>The tools lying on the crafting stations (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public StationToolManager StationTools { get; } = new();

    /// <summary>What is written on the signs (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Signs.SignManager Signs { get; } = new();

    /// <summary>The burning life of the lanterns, placed and in hand.</summary>
    public Simulation.Lanterns.LanternManager Lanterns { get; } = new();

    /// <summary>The crucibles standing on the ground (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Crucibles.StandingCrucibleManager StandingCrucibles { get; } = new();

    /// <summary>The lit campfires, for a body that stands in one (<see cref="Player.PlayerBodyProbe.OnLitCampfire"/>).</summary>
    public CampfireManager Campfires { get; } = new();

    /// <summary>The kilns and alloy furnaces, for the look-at label's progress bars.</summary>
    public KilnManager Kilns { get; } = new();

    /// <summary>The mold cells, for the look-at label's progress bars.</summary>
    public CastingManager Casting { get; } = new();

    /// <summary>The querns, for the look-at label's progress bar.</summary>
    public QuernManager Querns { get; } = new();

    /// <summary>The bloomeries and anvils (iron works); authoritative worlds tick them, a client's are mirrors.</summary>
    public SmithingStations Smithing { get; } = new();

    /// <summary>The lit log piles smoldering into charcoal.</summary>
    public Simulation.Charcoal.CharcoalPileManager CharcoalPiles { get; } = new();

    /// <summary>The alembics, orb tables and gas pipes of the arcana.</summary>
    public ArcanaWorks Works { get; } = new();

    /// <summary>The power networks (plans/TODO.md P-19): hand cranks, water wheels and their shafts.</summary>
    public PowerManager Power { get; }

    /// <summary>The integrity sweep of the machine structures (a stamp mill): a blasted one reverts to its source block.</summary>
    public MachineStructures MachineStructureSweep { get; } = new();

    /// <summary>The museum pedestals and the skeletons on them; a client reads its server's from the cells.</summary>
    public MuseumPedestals Pedestals { get; }

    /// <summary>The powered machines (plans/TODO.md P-21): stamp mills, sawmills and mechanical bellows.</summary>
    public MachineManager Machines { get; }

    /// <summary>The item pipes (plans/TODO.md P-20) that carry items between chests and machines.</summary>
    public PipeManager Pipes { get; }

    /// <summary>Where a station that throws its product out as it finishes sends it: its pipes first, then the ground.</summary>
    public StationOutput StationOutput { get; }

    /// <summary>The fluid pipes (plans/TODO.md P-20) that carry fluid sources to outlets and barrels.</summary>
    public FluidPipeManager FluidPipes { get; }

    internal WorldStations(World world, ChunkManager chunks, FluidManager fluids, DropManager drops, BlockDebrisSystem debris)
    {
        _world = world;
        _chunks = chunks;
        _fluids = fluids;
        _drops = drops;
        FluidPipes = new FluidPipeManager(Kilns, Casting, Smithing.CokeOvens);
        Pedestals = new MuseumPedestals(_chunks, _fluids);
        if (!world.IsServerMode) Pedestals.BoneSet = (pedestal, part) => PedestalDust.Shake(debris, pedestal, part);
        Power = new PowerManager(cell => SteamSupply.Steams(_chunks, Kilns, cell,
            at => FluidPipes.SuppliesWater(_chunks, at)), motor: cell => _world.Electricity?.Networks.ShareAt(cell) ?? 0f);
        Kilns.ElectricShare = cell => _world.Electricity?.Networks.ShareAt(cell) ?? 0f;
        // A trip hammer's stroke is a hand's hammer hit on the work station under it, its gap the stroke's own length;
        // with nothing picked it works the station's last result again, so a piped station keeps making it
        Machines = new MachineManager(cell => FluidPipes.SuppliesWater(_chunks, cell),
            (cell, gap) => _world.Interactions?.WorkStationHit(new Vector3(cell.X, cell.Y - 1, cell.Z), gap, gap, null,
                machine: true),
            cell => Smithing.WorkStations.StateAt(cell.X, cell.Y - 1, cell.Z)?.MachineWorkable != null);
        // A pipe tracks a station nobody touched yet as its first right-click would (the world builds its Interactions later)
        Pipes = new PipeManager(new StationPorts(Kilns, Smithing, Campfires, Querns, Casting,
            cell => _world.Interactions?.TrackStationAt(cell), Works));
        // What a quern, a work station or a stump throws out as it finishes goes into the pipes against it first
        StationOutput = new StationOutput(_chunks, Chests, Pipes, Machines);
        if (!world.IsClientMode) Querns.Output = StationOutput;
    }

    /// <summary>The authoritative frame of the fires, the power and everything it drives, and the block entities that hold
    /// items.</summary>
    internal void Update(float deltaTime)
    {
        Campfires.Update(deltaTime, _chunks, _drops);
        Power.Update(deltaTime, _chunks, authoritative: true);
        _world.Electricity.Update(deltaTime);
        MachineStructureSweep.Update(deltaTime, _chunks);
        Pedestals.Update(deltaTime, _drops);
        _world.Wheels.Update(deltaTime);
        Querns.Update(deltaTime, _chunks, _drops, Power);
        Machines.Update(deltaTime, _chunks, Power, _drops, Chests, Pipes, PumpBellowsAt);
        Pipes.Update(deltaTime, _chunks, Chests, Machines, _drops);
        FluidPipes.Update(deltaTime, _chunks, Smithing.Barrels, ((IItemUseWorld)_world.ItemUse).ScoopFluidCell,
            ((IItemUseWorld)_world.ItemUse).PourFluidCell);
        Works.Update(deltaTime, _chunks, SteamAtAlembic, _world.Interactions.Arcana.Outlet);
        Stumps.Update(deltaTime, _chunks, _drops);
        Sites.Update(_chunks, _drops);
        IngotPiles.Update(_chunks, _drops);
        Signs.Update(_chunks);
        StationTools.Update(_chunks);
        _generatedIngots.Update(deltaTime, _chunks, IngotPiles, _world.Director.RefreshTargets());
        StandingCrucibles.Update(_chunks, _drops);
        Chests.Update(_chunks, _drops);
        Lanterns.Update(deltaTime, _chunks, _drops);
        Lanterns.UpdateHeld(deltaTime, _world, _world.IsServerMode);
    }

    /// <summary>The authoritative frame of the kilns, the smithing stations, the molds, the taps and the milkings, after the
    /// doors moved the bodies.</summary>
    internal void UpdateMetalworks(float deltaTime)
    {
        Kilns.Update(deltaTime, _chunks, _drops);
        Smithing.Update(deltaTime, _chunks, _drops, _world.WeatherNow);
        // A mob landing on a bellows works it like a player does (see PressBellows), and one that fell far is heard
        foreach (var mob in _world.Mobs)
        {
            if (!mob.TryTakeDryLanding(out var fall)) continue;
            var mobFeet = mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f);
            PressBellows(mobFeet, mob.BodyHalfExtent, fall);
            if (mob.LandsAudibly) LandingSfx.Sound(_world.Sounds, _chunks, _world.Mobs, mobFeet, mob.BodyHalfExtent, fall);
        }
        // A pour bound to a connected player (its PlayerContext) drains that player's crucible; the
        // local player's context stands for the rest
        Casting.Update(deltaTime, _chunks, _drops, _world.LocalPlayer.LocalContext(), World.InteractionReach, Kilns);
        Taps.Update(deltaTime, _chunks, _world.LocalPlayer.LocalContext(), World.InteractionReach);
        Milkings.Update(deltaTime, _world.Mobs, _chunks, _world.LocalPlayer.LocalContext());
    }

    /// <summary>A client's frame of the mirrored stations: they only animate between the server's snapshots.</summary>
    internal void AnimateMirrors(float deltaTime)
    {
        Campfires.Animate(deltaTime);
        Querns.Animate(deltaTime);
        // A mirrored pour fills on between station snapshots
        Casting.AnimateMirrors(deltaTime);
        Stumps.Animate(deltaTime);
        Pedestals.Update(deltaTime, null);
        Taps.Animate(deltaTime, _chunks);
    }

    /// <summary>How near steam the alembic whose cauldron is at <paramref name="lower"/> is.</summary>
    internal SteamReach SteamAtAlembic((int X, int Y, int Z) lower) => SteamSupply.AtAlembic(_chunks, Kilns, lower,
        at => FluidPipes.SuppliesWater(_chunks, at), Works.Steam);

    /// <summary>A body whose feet are at <paramref name="feet"/> (footprint <paramref name="halfWidth"/> to each side)
    /// landed after a fall of <paramref name="fallBlocks"/>: when it came down on a bellows
    /// (<see cref="BellowsProbe"/>), the lit bloomeries and carburizing smelteries with a tuyere against it heat up. The local player's landings
    /// come from <see cref="Player.LocalPlayer"/>, the mobs' from <see cref="UpdateMetalworks"/> and a server's players' from their
    /// accepted states. A client never presses.</summary>
    public bool PressBellows(Vector3 feet, float halfWidth, float fallBlocks) =>
        !_world.IsClientMode && BellowsProbe.TryFind(_chunks, feet, halfWidth, out var cell) && PumpBellowsAt(cell, fallBlocks);

    // A press on the bellows at the cell, by a landing body or a mechanical bellows' stroke: every lit bloomery and
    // carburizing smeltery with a tuyere against it heats up
    private bool PumpBellowsAt((int X, int Y, int Z) cell, float fallBlocks)
    {
        _world.Sounds.PlayAt(SfxLibrary.BellowsGroup, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f));
        return Smithing.Bloomeries.PressBellows(cell, fallBlocks) | Kilns.PressBellows(cell, fallBlocks);
    }

    /// <summary>Writes the server-owned stations. A placed lantern is not one: its cell's block says whether it burns.</summary>
    public void WriteTo(PacketWriter writer) => StationNetCodec.WriteWorld(writer,
        Campfires, Querns, Kilns, Casting, Smithing, _world.Landmarks.Towers, _world.Openables.ChestLids, Stumps, StandingCrucibles, IngotPiles,
        Power, Machines, Pipes.Ports, FluidPipes.Ports, Works, _world.Landmarks.Pyramids, _world.Landmarks.Gardens, _world.Landmarks.Shrines, CharcoalPiles, Taps, StationTools,
        _world.Electricity.Networks, Sites);
}
