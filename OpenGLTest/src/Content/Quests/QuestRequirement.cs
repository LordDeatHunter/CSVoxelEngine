using System.Collections.Generic;

namespace VoxelEngine.Content.Quests;

/// <summary>
/// One compiled quest requirement: its kind, the block or item id it names (<see cref="Id"/>, for every
/// kind but <see cref="QuestRequirementKind.Kill"/>) or the entity file name (<see cref="Entity"/>, for a
/// kill), and how many (<see cref="Count"/>, at least 1). <see cref="TargetName"/> is the display name the
/// details panel lists. A tag requirement names a whole tag: <see cref="Members"/> is its set, any member counts
/// (an obtain requirement sums what is held across them), and <see cref="Id"/> is just one member, for the icon.
/// A <see cref="QuestRequirementKind.Study"/> requirement names an aspect the same way: <see cref="Members"/> is
/// the aspect's items and its progress is how many of them the player has studied. <see cref="Unlock"/> marks one
/// written as an <c>unlock</c>: its <see cref="Count"/> is the aspect's mastery threshold and the book names the aspect,
/// not a number of items.
/// </summary>
public sealed record QuestRequirement(QuestRequirementKind Kind, ushort Id, string? Entity, int Count, string TargetName,
    IReadOnlySet<ushort>? Members = null, bool Unlock = false)
{
    /// <summary>Whether a counted event of <paramref name="kind"/> on that block or item id advances this requirement.</summary>
    public bool Counts(QuestRequirementKind kind, ushort id) =>
        Kind == kind && Entity == null && (Members?.Contains(id) ?? Id == id);

    /// <summary>Whether a kill of the entity named <paramref name="entity"/> advances this requirement.</summary>
    public bool CountsKill(string entity) => Kind == QuestRequirementKind.Kill && Entity == entity;
}
