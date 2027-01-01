using System.Collections.Generic;

namespace VoxelEngine.Saves;

/// <summary>
/// The arcana works in <c>stations.json</c> (<see cref="StationSaveData.ArcanaWorks"/>): the alembics with what they hold
/// and the gas in their glass, the orb tables with their orbs, and the gas pipes whose side roles were set. Items and
/// blocks go by <see cref="SaveNames"/> name, a gas by its aspect key (<c>fire</c>, <c>fire+</c>). Every field is
/// optional; whoever restores it drops what no longer resolves.
/// </summary>
public sealed class ArcanaWorksSaveData
{
    public List<AlembicData>? Alembics { get; set; }
    public List<OrbTableData>? OrbTables { get; set; }

    /// <summary>The gas pipes whose side roles were set away from the default.</summary>
    public List<StationSaveData.SideRoleData>? GasPipeRoles { get; set; }

    /// <summary>One alembic, keyed by its lower (cauldron) cell.</summary>
    public sealed class AlembicData
    {
        public int[]? Cell { get; set; }
        public string? Block { get; set; }
        public string? Input { get; set; }
        public int InputCount { get; set; }
        public float Progress { get; set; }

        /// <summary>The gas layers, bottom first.</summary>
        public List<GasLayerData>? Gas { get; set; }
    }

    /// <summary>One layer of gas: its aspect key and units.</summary>
    public sealed class GasLayerData
    {
        public string? Aspect { get; set; }
        public int Amount { get; set; }
    }

    /// <summary>One orb table.</summary>
    public sealed class OrbTableData
    {
        public int[]? Cell { get; set; }
        public string? Block { get; set; }

        /// <summary>The aspect it is set to, or null.</summary>
        public string? Aspect { get; set; }

        /// <summary>The empty orb item waiting to be filled, and how many.</summary>
        public string? Empty { get; set; }
        public int EmptyCount { get; set; }

        /// <summary>The orb being filled: its tier (0 for none), its gas's aspect and units.</summary>
        public int FillingTier { get; set; }
        public string? FillingAspect { get; set; }
        public int FillingAmount { get; set; }

        /// <summary>Whether it was infusing.</summary>
        public bool Infusing { get; set; }

        /// <summary>The filled orbs waiting to be taken, by item name.</summary>
        public List<string>? Filled { get; set; }
    }
}
