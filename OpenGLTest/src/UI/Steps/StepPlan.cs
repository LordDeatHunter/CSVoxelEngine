using System.Collections.Generic;

namespace VoxelEngine.UI.Steps;

/// <summary>The steps to one item, in the order a player does them (<see cref="StepResolver"/>): what to gather first, then
/// each station, the item's own making last.</summary>
/// <param name="ItemId">The item the steps lead to.</param>
public sealed record StepPlan(ushort ItemId, IReadOnlyList<StepRow> Rows)
{
    /// <summary>The first step still to do.</summary>
    public int Next
    {
        get
        {
            for (var i = 0; i < Rows.Count; i++)
                if (!Rows[i].Done) return i;
            return -1;
        }
    }
}
