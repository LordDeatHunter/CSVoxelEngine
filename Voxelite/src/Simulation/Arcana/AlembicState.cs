using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>One alembic's state (<see cref="AlembicManager"/>), keyed by its lower (cauldron) cell.</summary>
public sealed class AlembicState(ushort blockId)
{
    /// <summary>The lower half's block id.</summary>
    public ushort BlockId { get; } = blockId;

    /// <summary>The highest gas tier it releases (its block's <see cref="ArcanaWorkProfile.Tier"/>).</summary>
    public int Tier => BlockType.ById[BlockId]?.ArcanaWork?.Tier ?? 1;

    /// <summary>The one kind of item or block waiting to smelt, or 0.</summary>
    public ushort InputId { get; internal set; }

    /// <summary>How many of <see cref="InputId"/> wait.</summary>
    public int InputCount { get; internal set; }

    /// <summary>Seconds of steam the unit being smelted has had.</summary>
    public float Progress { get; internal set; }

    /// <summary>How near steam it was on its last update (the authoritative side's word, mirrored).</summary>
    public SteamReach Steam { get; internal set; }

    /// <summary>Whether steam reached it on its last update.</summary>
    public bool Steamed => Steam == SteamReach.Steams;

    /// <summary>Whether its glass has no room for the next unit's gas, which pauses the smelting.</summary>
    public bool Full { get; internal set; }

    /// <summary>How many times it was stirred; a mirror starts its swirl when this moves on.</summary>
    public int Stirs { get; internal set; }

    /// <summary>The gas in its glass.</summary>
    public GasColumn Gas { get; } = new(Config.ArcanaWorksConfig.GlassCapacity);

    /// <summary>Whether it holds nothing worth keeping (no input and no gas).</summary>
    public bool IsEmpty => InputCount == 0 && Gas.Total == 0;
}
