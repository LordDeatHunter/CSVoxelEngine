using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.DevStudio;

/// <summary>
/// Where the edited quests stand: on their own page (<see cref="QuestDefinition.Page"/> and
/// <see cref="QuestDefinition.Pos"/>) and, as gateways, on others (<see cref="QuestDefinition.Gateways"/>). Its edits keep
/// the loader's rule that every parent stands on its child's own page: a parent that does not is given a gateway there, on
/// a free spot beside the child. Reads the live quests afresh on every call; <see cref="QuestEditorState"/> recompiles
/// after an edit. A book without page files is one page whose id is null.
/// </summary>
internal sealed class QuestPlacement(IReadOnlyList<string> pageIds, Func<IEnumerable<QuestDefinition>> live)
{
    // The least distance between a freshly placed node and any other, and how far out a free spot is looked for
    private const float Clearance = 1.5f;
    private const int SearchSteps = 40;

    /// <summary>The page the quest belongs to: the one it names, or the first when it names none that exists.</summary>
    public string? HomeOf(QuestDefinition quest) => Known(quest.Page);

    /// <summary><paramref name="page"/>, or the first page when there is none by that id.</summary>
    public string? Known(string? page) =>
        page != null && pageIds.Contains(page) ? page : pageIds.Count > 0 ? pageIds[0] : null;

    /// <summary>The quest's position on <paramref name="page"/>, or null when it does not stand there.</summary>
    public Vector2? On(QuestDefinition quest, string? page)
    {
        if (page == HomeOf(quest)) return Point(quest.Pos);
        return page != null && quest.Gateways?.TryGetValue(page, out var pos) == true ? Point(pos) : null;
    }

    /// <summary>Puts the quest at <paramref name="at"/> on <paramref name="page"/>: moves it there, or makes it a gateway
    /// to that page.</summary>
    public void Put(QuestDefinition quest, string? page, Vector2 at)
    {
        if (page == null || page == HomeOf(quest)) quest.Pos = [at.X, at.Y];
        else (quest.Gateways ??= [])[page] = [at.X, at.Y];
    }

    /// <summary>Makes the quest a gateway to <paramref name="page"/>, on a free spot beside a quest there it is linked
    /// to.</summary>
    public void Visit(QuestDefinition quest, string page)
    {
        if (On(quest, page) != null) return;
        var linked = live().FirstOrDefault(other => On(other, page) != null
            && (other.Parents?.Contains(quest.Id!) == true || quest.Parents?.Contains(other.Id!) == true));
        Put(quest, page, FreeSpot(page, linked != null ? On(linked, page)!.Value - new Vector2(2f, 0f) : Point(quest.Pos)));
    }

    /// <summary>Takes the quest off a page it is a gateway to.</summary>
    public static void Leave(QuestDefinition quest, string page)
    {
        quest.Gateways?.Remove(page);
        if (quest.Gateways?.Count == 0) quest.Gateways = null;
    }

    /// <summary>The id of a quest of <paramref name="page"/> that depends on <paramref name="quest"/>, whose line needs it to
    /// stand there, or null.</summary>
    public string? DependentOn(QuestDefinition quest, string? page) =>
        live().FirstOrDefault(other => HomeOf(other) == page && other.Parents?.Contains(quest.Id!) == true)?.Id;

    /// <summary>Makes every parent of the quest stand on the quest's own page.</summary>
    public void BringParents(QuestDefinition quest)
    {
        if (HomeOf(quest) is not { } home || quest.Parents is not { } parents) return;
        foreach (var parent in live().Where(q => parents.Contains(q.Id!)).ToList())
        {
            if (On(parent, home) == null)
                Put(parent, home, FreeSpot(home, Point(quest.Pos) - new Vector2(2f, 0f)));
        }
    }

    /// <summary>
    /// Moves the quests to <paramref name="page"/>. One that already stands there takes its place there; the others keep
    /// their layout, clear of everything already on the page. A quest the old page still depends on stays there as a
    /// gateway, and the moved quests' parents come along as gateways.
    /// </summary>
    public void Move(IReadOnlyList<QuestDefinition> moved, string page)
    {
        var leaving = moved.Where(q => HomeOf(q) != page).ToList();
        var shift = ShiftClear([.. leaving.Where(q => On(q, page) == null).Select(q => Point(q.Pos))], page);
        var left = new List<(QuestDefinition Quest, string? Home, Vector2 At)>();
        foreach (var quest in leaving)
        {
            var from = Point(quest.Pos);
            left.Add((quest, HomeOf(quest), from));
            var at = On(quest, page) ?? from + shift;
            Leave(quest, page);
            quest.Page = page;
            quest.Pos = [at.X, at.Y];
        }
        // Only once all of them moved: a dependent that came along no longer needs its parent on the old page
        foreach (var (quest, home, at) in left)
        {
            if (home != null && DependentOn(quest, home) != null) Put(quest, home, at);
            BringParents(quest);
        }
    }

    /// <summary>The two numbers of a position, or the origin for a missing or malformed one.</summary>
    public static Vector2 Point(float[]? pos) => pos is { Length: 2 } ? new Vector2(pos[0], pos[1]) : Vector2.Zero;

    private List<Vector2> TakenOn(string page) => [.. live().Select(q => On(q, page)).OfType<Vector2>()];

    // How far a group has to move to stand to the right of everything on the page, level with its top; nothing on an empty page
    private Vector2 ShiftClear(IReadOnlyList<Vector2> group, string page)
    {
        var taken = TakenOn(page);
        if (group.Count == 0 || taken.Count == 0) return Vector2.Zero;
        return QuestEditorState.Snap(new Vector2(taken.Max(p => p.X) + 2f - group.Min(p => p.X),
            taken.Min(p => p.Y) - group.Min(p => p.Y)));
    }

    // The snapped position nearest to a point that is clear of every node on the page
    private Vector2 FreeSpot(string page, Vector2 near)
    {
        var taken = TakenOn(page);
        var start = QuestEditorState.Snap(near);
        var best = start;
        var bestDistance = float.MaxValue;
        for (var y = -SearchSteps; y <= SearchSteps; y++)
        for (var x = -SearchSteps; x <= SearchSteps; x++)
        {
            var offset = new Vector2(x, y) * QuestEditorState.SnapStep;
            var distance = offset.LengthSquared();
            if (distance >= bestDistance || taken.Exists(p => Vector2.Distance(p, start + offset) < Clearance)) continue;
            best = start + offset;
            bestDistance = distance;
        }
        return best;
    }
}
