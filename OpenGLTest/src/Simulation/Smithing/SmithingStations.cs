using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Aging;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Simulation.Leatherwork;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.Weather;

namespace VoxelEngine.Simulation.Smithing;

/// <summary>
/// The works of a world: its bloomeries, its coke ovens, its work stations (anvils, fleshing beams, leather tables), its tanning
/// vats, its drying racks and its aging blocks, owned by <see cref="World"/> as one unit so the frame, the save (<c>stations.json</c>) and the station broadcast
/// (<see cref="StationNetCodec"/>) each plumb a single object (the name predates the leather works). Main thread only; a client's copy is a display-only mirror that never ticks.
/// </summary>
public sealed class SmithingStations
{
    /// <summary>The bloomeries.</summary>
    public BloomeryManager Bloomeries { get; } = new();

    /// <summary>The coke ovens.</summary>
    public CokeOvenManager CokeOvens { get; } = new();

    /// <summary>The work stations: anvils, fleshing beams, leather tables.</summary>
    public WorkStationManager WorkStations { get; } = new();

    /// <summary>The tanning vats.</summary>
    public TanningVatManager Vats { get; } = new();

    /// <summary>The drying racks.</summary>
    public DryingRackManager Racks { get; } = new();

    /// <summary>The timers of the aging blocks (a salted cheese); <see cref="World"/> runs them, since they edit cells.</summary>
    public AgingManager Aging { get; } = new();

    /// <summary>How far each bellows is pressed down, for the draw (display only, never saved or sent).</summary>
    public BellowsSquash Bellows { get; } = new();

    /// <summary>Whether any holds anything, so an empty world sends no snapshot for them.</summary>
    public bool HasAny => Bloomeries.HasAny || WorkStations.HasAny || Vats.HasAny || Racks.HasAny || Aging.HasAny
                          || CokeOvens.HasAny;

    /// <summary>
    /// Picks the recipe making <paramref name="resultId"/> for the stack on the work station at <paramref name="cell"/>, to be
    /// worked next (<see cref="WorkStationManager.TrySelect"/>): singleplayer's pick from the station's recipe list, a
    /// server replaying a client's <see cref="NetIntentKind.Forge"/> intent, and that client's prediction. The caller
    /// judges the tool in hand and the reach.
    /// </summary>
    public bool Select(Vector3 cell, ushort resultId) => WorkStations.TrySelect(cell, resultId);

    /// <summary>Runs them all for one frame under <paramref name="weather"/>, which a drying rack stands in.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, in WeatherState weather = default)
    {
        Bloomeries.Update(deltaTime, chunks, drops);
        WorkStations.Update(deltaTime, chunks, drops);
        Vats.Update(deltaTime, chunks, drops);
        Racks.Update(deltaTime, chunks, drops, weather);
        CokeOvens.Update(deltaTime, chunks, drops);
    }

    /// <summary>Writes them all (bloomeries, work stations, vats, racks, aging blocks, coke ovens).</summary>
    internal void WriteNet(PacketWriter writer)
    {
        Bloomeries.WriteNet(writer);
        WorkStations.WriteNet(writer);
        Vats.WriteNet(writer);
        Racks.WriteNet(writer);
        Aging.WriteNet(writer);
        CokeOvens.WriteNet(writer);
    }

    /// <summary>Replaces them all with a snapshot written by <see cref="WriteNet"/>.</summary>
    internal void ReadNet(PacketReader reader)
    {
        Bloomeries.ReadNet(reader);
        WorkStations.ReadNet(reader);
        Vats.ReadNet(reader);
        Racks.ReadNet(reader);
        Aging.ReadNet(reader);
        CokeOvens.ReadNet(reader);
    }

    /// <summary>Captures them all into <paramref name="data"/>.</summary>
    internal void Capture(StationSaveData data)
    {
        data.Bloomeries = Bloomeries.Capture();
        data.Anvils = WorkStations.Capture();
        data.Vats = Vats.Capture();
        data.Racks = Racks.Capture();
        data.Aging = Aging.Capture();
        data.CokeOvens = CokeOvens.Capture();
    }

    /// <summary>Restores them all from <paramref name="saved"/>; returns how many entries were dropped.</summary>
    internal int Restore(StationSaveData saved) =>
        Bloomeries.Restore(saved.Bloomeries) + WorkStations.Restore(saved.Anvils) + Vats.Restore(saved.Vats)
        + Racks.Restore(saved.Racks) + Aging.Restore(saved.Aging) + CokeOvens.Restore(saved.CokeOvens);
}
