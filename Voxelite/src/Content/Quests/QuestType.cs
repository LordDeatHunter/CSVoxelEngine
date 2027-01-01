using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Content.Quests;

/// <summary>
/// One compiled quest: its index in <see cref="QuestBook.Quests"/>, its id, text and icon, the pages it stands on and
/// where on each (<see cref="Places"/>), the indices of its parents (all
/// of which must be complete before it unlocks) and children, and its requirements (all of which complete it, or any one of them when <see cref="AnyOf"/>).
/// </summary>
public sealed class QuestType
{
    /// <summary>The quest's position in <see cref="QuestBook.Quests"/>.</summary>
    public required int Index { get; init; }

    /// <summary>The quest's id, unique across every graph; saves and the wire name a quest by it.</summary>
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required string Description { get; init; }

    /// <summary>The block or item id drawn in the node; 0 when the icon is an entity.</summary>
    public required ushort IconId { get; init; }

    /// <summary>The file name of the entity drawn in the node instead of a block or item, or null.</summary>
    public string? IconEntity { get; init; }

    /// <summary>Every page the quest stands on and where, its own page first, then its gateways in page order.</summary>
    public required IReadOnlyList<QuestPlace> Places { get; init; }

    /// <summary>The index of the quest's own page, the one it is counted on.</summary>
    public int Page => Places[0].Page;

    /// <summary>Its position on its own page, in grid steps.</summary>
    public Vector2 Position => Places[0].Position;

    /// <summary>Whether the quest stands on more than one page, so its node (drawn larger) leads from one to the
    /// next.</summary>
    public bool IsGateway => Places.Count > 1;

    /// <summary>Its position on page <paramref name="page"/>, in grid steps, or null when it is not on that page.</summary>
    public Vector2? PlaceOn(int page)
    {
        foreach (var place in Places)
            if (place.Page == page)
                return place.Position;
        return null;
    }

    /// <summary>The page its node on page <paramref name="page"/> leads to: the next of its pages, around to the first;
    /// its own page from one it is not on.</summary>
    public int LeadsTo(int page)
    {
        for (var i = 0; i < Places.Count; i++)
            if (Places[i].Page == page)
                return Places[(i + 1) % Places.Count].Page;
        return Page;
    }

    public required QuestShape Shape { get; init; }

    /// <summary>When the quest shows as a locked preview before it unlocks.</summary>
    public QuestReveal Reveal { get; init; }

    /// <summary>When the quest unlocks: shows its details and makes progress.</summary>
    public QuestUnlock Unlock { get; init; }

    /// <summary>Whether the details panel lists the requirements before the quest is complete.</summary>
    public required bool Readable { get; init; }

    /// <summary>Whether its locked preview hides its title and icon until it unlocks (<c>QuestLog.IsMystery</c>).</summary>
    public bool Mystery { get; init; }

    public required IReadOnlyList<int> Parents { get; init; }

    public required IReadOnlyList<int> Children { get; init; }

    public required IReadOnlyList<QuestRequirement> Requirements { get; init; }

    /// <summary>Whether meeting any one requirement completes the quest, instead of all of them.</summary>
    public required bool AnyOf { get; init; }
}
