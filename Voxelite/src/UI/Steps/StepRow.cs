using System.Collections.Generic;

namespace VoxelEngine.UI.Steps;

/// <summary>One step of a <see cref="StepPlan"/>.</summary>
/// <param name="Node">What the step gives (<see cref="StepWay"/>'s nodes).</param>
/// <param name="Way">How; null for something the player simply holds and nothing else leads to.</param>
/// <param name="Amount">How many of it the step gives, for one of the item.</param>
/// <param name="Need">How many of it the later steps take.</param>
/// <param name="Have">How many of those are taken care of: held, or already part of something further on that is.</param>
/// <param name="Parts">What goes in.</param>
/// <param name="AnyKind">Whether another kind of the thing would do as well.</param>
/// <param name="Title">What to do.</param>
/// <param name="Line">Where and with what.</param>
public sealed record StepRow(int Node, StepWay? Way, int Amount, int Need, int Have, IReadOnlyList<StepPart> Parts, bool AnyKind,
    string Title, string Line)
{
    /// <summary>Whether the player is past this step.</summary>
    public bool Done => Have >= Need;

    /// <summary>The other ways to this thing that lead to the item too, in their fixed order with this one among them; empty
    /// while there is no other.</summary>
    public IReadOnlyList<StepWay> Ways { get; init; } = [];

    /// <summary>The station the step is done at, or 0.</summary>
    public ushort StationId { get; init; }

    /// <summary>What the row's icon shows: the station, or the thing itself (0 for a liquid with neither).</summary>
    public ushort IconId => StationId != 0 ? StationId : StepWay.IsMolten(Node) ? (ushort)0 : (ushort)Node;
}
