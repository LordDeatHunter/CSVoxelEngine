using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>One orb table's state (<see cref="OrbTableManager"/>).</summary>
public sealed class OrbTableState(ushort blockId)
{
    /// <summary>The table's block id.</summary>
    public ushort BlockId { get; } = blockId;

    /// <summary>The highest orb tier it fills (its block's <c>arcanaWork.tier</c>).</summary>
    public int Tier => BlockType.ById[BlockId]?.ArcanaWork?.Tier ?? 1;

    /// <summary>The one aspect whose gas it takes, or null while nobody set it.</summary>
    public ArcanaAspect? Aspect { get; internal set; }

    /// <summary>The empty orb item waiting to be filled, or 0.</summary>
    public ushort EmptyId { get; internal set; }

    /// <summary>How many of <see cref="EmptyId"/> wait.</summary>
    public int EmptyCount { get; internal set; }

    /// <summary>The tier of the orb being filled, or 0 while none is.</summary>
    public int FillingTier { get; internal set; }

    /// <summary>The gas in the orb being filled.</summary>
    public OrbFillComponent Filling { get; internal set; }

    /// <summary>The filled orbs waiting to be taken, by item id.</summary>
    public List<ushort> Filled { get; } = [];

    /// <summary>Whether it holds nothing worth keeping (no orbs and no aspect set).</summary>
    public bool IsEmpty => Aspect == null && EmptyCount == 0 && FillingTier == 0 && Filled.Count == 0;

    /// <summary>The orb shown on top: the one being filled, else the newest filled one, else an empty one; its tier and
    /// gas (none for an empty orb), or tier 0 for nothing to show.</summary>
    public (int Tier, OrbFillComponent Fill) Shown
    {
        get
        {
            if (FillingTier > 0) return (FillingTier, Filling);
            if (Filled.Count > 0 && OrbTableManager.FilledOrbOf(Filled[^1]) is { } orb)
                return (orb.Tier, new OrbFillComponent(orb.Aspect, OrbItem.Capacity(orb.Tier)));
            return EmptyCount > 0 ? (OrbTableManager.EmptyTierOf(EmptyId), default) : (0, default);
        }
    }
}
