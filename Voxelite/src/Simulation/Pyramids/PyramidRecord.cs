using System.Collections.Generic;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// What a world remembers of one desert pyramid (<see cref="PyramidManager"/>): whether its pharaoh has died (the pyramid
/// is then conquered and mineable), which sarcophagi's mummies have risen and which rooms' one-shot traps went off, all
/// saved; and its living side, never saved: the pharaoh standing in it, the fight for its chamber and that doorway's slab,
/// the treasury seal's cells still to clear, the sarcophagi still to join and the traps at work. Main thread only.
/// </summary>
public sealed class PyramidRecord
{
    internal PyramidRecord(PyramidSite site)
    {
        Site = site;
        Chamber = new BurialChamber(site);
    }

    public PyramidSite Site { get; }

    /// <summary>The record's key: the pyramid's placement cell.</summary>
    public (int CellX, int CellZ) Key => Site.Key;

    /// <summary>Whether its pharaoh has died: every block of it is mineable from then on.</summary>
    public bool Conquered { get; internal set; }

    /// <summary>The sarcophagi (indices into <see cref="PyramidFeatures.Sarcophagi"/>) whose mummy has risen.</summary>
    public HashSet<int> Risen { get; } = [];

    /// <summary>Which of <see cref="Risen"/> a save brought back: which living mummy is whose is not saved, so these have
    /// none in <see cref="Mummies"/>.</summary>
    internal HashSet<int> RisenBeforeLoad { get; } = [];

    /// <summary>The mummies that rose since the world was opened, living or not, by the sarcophagus each rose from.</summary>
    internal Dictionary<Mummy, int> Mummies { get; } = [];

    /// <summary>The rooms (indices) whose one-shot trap has gone off.</summary>
    public HashSet<int> Sprung { get; } = [];

    /// <summary>The pharaoh standing in it now, or null (none raised yet, conquered, or set aside while nobody came).</summary>
    internal Pharaoh? Pharaoh { get; set; }

    /// <summary>The burial chamber as its fight sees it.</summary>
    internal BurialChamber Chamber { get; }

    /// <summary>The slab of the chamber's doorway (authoritative side only).</summary>
    internal ChamberSeal? Seal { get; set; }

    /// <summary>The fight running in the chamber, or null.</summary>
    internal PharaohFight? Fight { get; set; }

    /// <summary>Seconds no player has been near the pyramid while its pharaoh stands.</summary>
    internal float Unvisited { get; set; }

    /// <summary>The seal's cells still to clear after the conquest.</summary>
    internal List<(int X, int Y, int Z)> SealLeft { get; } = [];

    /// <summary>The sarcophagi still to look at for a loose half (<see cref="PyramidManager"/>'s join of a world made
    /// before a sarcophagus was one block); null until a player first comes near.</summary>
    internal List<PyramidCoffin>? CoffinsToJoin { get; set; }

    /// <summary>The traps at work (authoritative side only).</summary>
    internal PyramidTraps? Traps { get; set; }
}
