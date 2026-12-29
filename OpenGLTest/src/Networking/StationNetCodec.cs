using System.Collections.Generic;
using System.IO;
using VoxelEngine.Electricity;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Building;
using VoxelEngine.Simulation.Charcoal;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Ingots;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.Crucibles;
using VoxelEngine.Simulation.Stumps;
using VoxelEngine.Simulation.Tapping;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Shrines;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of a <see cref="NetMessage.StationState"/>: every campfire, quern, kiln and cast
/// mold block entity the server runs, in that order, each manager writing and reading its own part
/// (<c>WriteNet</c>/<c>ReadNet</c>). A client replaces its mirrors with what arrives, so the stations
/// it draws are the server's; they never tick there. Reads are bounds-checked: a count past
/// <see cref="MaxEntries"/> or a field outside its range is a malformed frame
/// (<see cref="InvalidDataException"/>). GL-free.
/// </summary>
public static class StationNetCodec
{
    /// <summary>Most block entities of one kind a snapshot may carry.</summary>
    public const int MaxEntries = 4096;

    /// <summary>Writes the four managers' state.</summary>
    public static void Write(PacketWriter writer, CampfireManager campfires, QuernManager querns,
        KilnManager kilns, CastingManager casting)
    {
        campfires.WriteNet(writer);
        querns.WriteNet(writer);
        kilns.WriteNet(writer);
        casting.WriteNet(writer);
    }

    /// <summary>Replaces the four managers' state with a snapshot written by <see cref="Write"/>.</summary>
    public static void Read(PacketReader reader, CampfireManager campfires, QuernManager querns,
        KilnManager kilns, CastingManager casting)
    {
        campfires.ReadNet(reader);
        querns.ReadNet(reader);
        kilns.ReadNet(reader);
        casting.ReadNet(reader);
    }

    /// <summary>Writes every station manager in the protocol's one fixed order.</summary>
    public static void WriteWorld(PacketWriter writer, CampfireManager campfires, QuernManager querns, KilnManager kilns,
        CastingManager casting, SmithingStations smithing, TowerManager towers, ChestLids lids, StumpManager stumps,
        StandingCrucibleManager crucibles, IngotPileManager ingots, PowerManager power,
        MachineManager machines, SideRoles pipeRoles, SideRoles fluidPipeRoles, ArcanaWorks works, PyramidManager pyramids,
        GardenManager gardens, JungleShrineManager shrines, CharcoalPileManager charcoal, TapManager taps, StationToolManager tools,
        ElectricManager electricity, BuildingSiteManager sites)
    {
        Write(writer, campfires, querns, kilns, casting);
        smithing.WriteNet(writer); towers.WriteNet(writer); lids.WriteNet(writer);
        stumps.WriteNet(writer); crucibles.WriteNet(writer); ingots.WriteNet(writer); power.WriteNet(writer);
        machines.WriteNet(writer); pipeRoles.WriteNet(writer); fluidPipeRoles.WriteNet(writer); works.WriteNet(writer);
        pyramids.WriteNet(writer); gardens.WriteNet(writer); shrines.WriteNet(writer); charcoal.WriteNet(writer); taps.WriteNet(writer);
        tools.WriteNet(writer); electricity.WriteNet(writer); sites.WriteNet(writer);
    }

    /// <summary>Replaces every client station mirror in the same order as WriteWorld.</summary>
    public static void ReadWorld(PacketReader reader, CampfireManager campfires, QuernManager querns, KilnManager kilns,
        CastingManager casting, SmithingStations smithing, TowerManager towers, ChestLids lids, StumpManager stumps,
        StandingCrucibleManager crucibles, IngotPileManager ingots, PowerManager power,
        MachineManager machines, SideRoles pipeRoles, SideRoles fluidPipeRoles, ArcanaWorks works, PyramidManager pyramids,
        GardenManager gardens, JungleShrineManager shrines, CharcoalPileManager charcoal, TapManager taps, StationToolManager tools,
        ElectricManager electricity, BuildingSiteManager sites)
    {
        Read(reader, campfires, querns, kilns, casting);
        smithing.ReadNet(reader); towers.ReadNet(reader); lids.ReadNet(reader);
        stumps.ReadNet(reader); crucibles.ReadNet(reader); ingots.ReadNet(reader); power.ReadNet(reader);
        machines.ReadNet(reader); pipeRoles.ReadNet(reader); fluidPipeRoles.ReadNet(reader); works.ReadNet(reader);
        pyramids.ReadNet(reader); gardens.ReadNet(reader); shrines.ReadNet(reader); charcoal.ReadNet(reader); taps.ReadNet(reader);
        tools.ReadNet(reader); electricity.ReadNet(reader); sites.ReadNet(reader);
    }

    /// <summary>Reads an entry count, refusing one outside 0..<see cref="MaxEntries"/>.</summary>
    internal static int ReadCount(PacketReader reader)
    {
        var count = reader.ReadInt();
        if (count is < 0 or > MaxEntries)
            throw new InvalidDataException($"station snapshot with {count} entries");
        return count;
    }

    /// <summary>Reads a cell written as three ints.</summary>
    internal static (int X, int Y, int Z) ReadCell(PacketReader reader) =>
        (reader.ReadInt(), reader.ReadInt(), reader.ReadInt());

    /// <summary>Writes a cell as three ints.</summary>
    internal static void WriteCell(PacketWriter writer, int x, int y, int z)
    {
        writer.Write(x);
        writer.Write(y);
        writer.Write(z);
    }

    /// <summary>Writes a crucible's contents: the metal count, then each metal's material id, molten
    /// and pending ml, then the last charged input.</summary>
    internal static void WriteCrucible(PacketWriter writer, CrucibleComponent contents)
    {
        writer.Write((byte)contents.Metals.Count);
        foreach (var metal in contents.Metals)
        {
            writer.WriteMaterial(metal.MaterialId);
            writer.Write(metal.MoltenMl);
            writer.Write(metal.PendingMl);
        }
        writer.WriteId(contents.PendingInputId);
    }

    /// <summary>Reads what <see cref="WriteCrucible"/> wrote, refusing more than
    /// <see cref="CrucibleComponent.MaxMetals"/> metals, a material id 0, a repeated material and a
    /// negative amount. The last input's id is read as it came; the caller checks it against its content.</summary>
    internal static CrucibleComponent ReadCrucible(PacketReader reader)
    {
        var count = reader.ReadByte();
        if (count > CrucibleComponent.MaxMetals)
            throw new InvalidDataException($"crucible with {count} metals");
        var metals = new List<CrucibleMetal>(count);
        for (var i = 0; i < count; i++)
        {
            var metal = new CrucibleMetal(reader.ReadMaterial(), reader.ReadInt(), reader.ReadInt());
            if (metal.MaterialId == 0 || metal.MoltenMl < 0 || metal.PendingMl < 0
                || metals.Exists(m => m.MaterialId == metal.MaterialId))
                throw new InvalidDataException("crucible metal out of range");
            metals.Add(metal);
        }
        return new CrucibleComponent(metals, reader.ReadId());
    }

    /// <summary>Reads a float that must be finite.</summary>
    internal static float ReadFinite(PacketReader reader)
    {
        var value = reader.ReadFloat();
        if (!float.IsFinite(value))
            throw new InvalidDataException("station snapshot with a non-finite value");
        return value;
    }
}
