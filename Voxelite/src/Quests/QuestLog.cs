using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Quests;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Quests;

/// <summary>
/// One player's quest progress against a <see cref="QuestBook"/>: which quests are complete and how far
/// each requirement of the rest has come. The rules:
/// <list type="bullet">
/// <item>a quest is unlocked by its <see cref="QuestType.Unlock"/> mode (every parent complete by default, any one,
/// or always; a root always is), and only an unlocked quest makes progress or completes;</item>
/// <item>a quest shows in the book once complete or unlocked, or earlier as a locked preview when its
/// <see cref="QuestType.Reveal"/> mode says so (worked out from what its parents show and have done);</item>
/// <item>an <c>obtain</c> requirement reads the inventory only when an item is gained
/// (<see cref="Inventory.Gained"/>, through <see cref="Bind"/>) and once when its quest unlocks, never per tick;</item>
/// <item>a quest completes when every requirement has reached its count, raising <see cref="Completed"/>
/// exactly once, and its newly unlocked children check their <c>obtain</c> requirements at once (which can
/// cascade).</item>
/// </list>
/// The authoritative world (singleplayer, or the server per player) feeds the events; a client's log is a
/// mirror that only <see cref="Import"/> writes. A player in a group (<see cref="Networking.ServerSide.PlayerGroups"/>)
/// shares progress: every counted event (a craft, break, placement, build, kill, tame or ride) also advances the logs of the other
/// members online (<see cref="SetPartners"/>), and <see cref="MergeFrom"/> brings in what the others have done (held
/// and studied items, offline members). GL-free; main thread only.
/// </summary>
public sealed class QuestLog
{
    private readonly bool[] _complete;
    private readonly int[][] _progress;
    // Whether each quest shows (1), does not (-1) or is not worked out yet (0); dropped whenever a completion changes
    private sbyte[]? _shown;
    private Func<ushort, int>? _held;
    private Action<ushort>? _made;
    private ArcanaStudy? _arcana;
    private DiscoveredWaystones? _waystones;
    // The logs of the other group members online, which every counted event here advances too
    private IReadOnlyList<QuestLog> _partners = [];

    public QuestLog(QuestBook book)
    {
        Book = book;
        _complete = new bool[book.Quests.Count];
        _progress = book.Quests.Select(q => new int[q.Requirements.Count]).ToArray();
    }

    public QuestBook Book { get; }

    /// <summary>Raised once per quest, when it completes.</summary>
    public event Action<QuestType>? Completed;

    /// <summary>Set by every change (progress or completion); a server clears it once it has sent the player's state.</summary>
    public bool Changed { get; set; }

    public bool IsComplete(QuestType quest) => _complete[quest.Index];

    /// <summary>Whether the quest is unlocked, so it shows its details and makes progress: by its
    /// <see cref="QuestType.Unlock"/> mode, once every parent is done (the default), once any one is, or always; a root
    /// always is.</summary>
    public bool IsUnlocked(QuestType quest) => quest.Unlock switch
    {
        _ when quest.Parents.Count == 0 => true,
        QuestUnlock.Always => true,
        QuestUnlock.AnyParentDone => quest.Parents.Any(p => _complete[p]),
        _ => quest.Parents.All(p => _complete[p]),
    };

    /// <summary>Whether the quest book draws the quest: complete, unlocked, or revealed early as a locked preview.</summary>
    public bool IsVisible(QuestType quest) => Shown(quest.Index);

    /// <summary>Whether the quest shows only as a locked preview: visible, but not unlocked yet.</summary>
    public bool IsPreview(QuestType quest) => !_complete[quest.Index] && !IsUnlocked(quest) && IsVisible(quest);

    /// <summary>Whether the quest shows as a nameless mystery: a locked preview of a <see cref="QuestType.Mystery"/>
    /// quest, drawn with no title or icon until it unlocks.</summary>
    public bool IsMystery(QuestType quest) => quest.Mystery && IsPreview(quest);

    private bool Shown(int index)
    {
        _shown ??= new sbyte[_complete.Length];
        if (_shown[index] != 0) return _shown[index] > 0;
        var quest = Book.Quests[index];
        var shown = _complete[index] || IsUnlocked(quest) || Revealed(quest);
        _shown[index] = shown ? (sbyte)1 : (sbyte)-1;
        return shown;
    }

    // The parent graph is acyclic (the loader refuses cycles), so asking the parents always ends
    private bool Revealed(QuestType quest) => quest.Reveal switch
    {
        QuestReveal.Always => true,
        QuestReveal.AnyParentShown => quest.Parents.Any(Shown),
        QuestReveal.AllParentsShown => quest.Parents.All(Shown),
        QuestReveal.AnyParentDone => quest.Parents.Any(p => _complete[p]),
        QuestReveal.AnyParentDoneAllShown => quest.Parents.Any(p => _complete[p]) && quest.Parents.All(Shown),
        _ => false,
    };

    /// <summary>How far requirement <paramref name="requirement"/> of the quest has come, capped at its count
    /// (the full count once the quest is complete).</summary>
    public int ProgressOf(QuestType quest, int requirement) =>
        _complete[quest.Index] ? quest.Requirements[requirement].Count : _progress[quest.Index][requirement];

    /// <summary>
    /// Makes <paramref name="inventory"/> this log's source of held counts and of the arcana study, and listens
    /// to its gains, crafts, learned aspects, discovered spells and discovered waystones.
    /// </summary>
    public void Bind(Inventory inventory)
    {
        _held = inventory.CountFor;
        _made = inventory.NoteMade;
        inventory.Gained += OnGained;
        inventory.Crafted += OnCrafted;
        _arcana = inventory.Arcana;
        _arcana.Learned += _ => Advance(r => r.Kind == QuestRequirementKind.Learn, (_, _) => LearnedAspects());
        _arcana.SpellDiscovered += _ => Advance(r => r.Kind == QuestRequirementKind.Discover, (_, _) => _arcana.Spells.Count);
        _waystones = inventory.Waystones;
        _waystones.Added += () => Advance(r => r.Kind == QuestRequirementKind.Waystone, (_, _) => _waystones.Count);
    }

    /// <summary>A spell circle was cast on its caster (the authoritative side calls it for an accepted self cast).</summary>
    public void OnSelfCast() => Advance(r => r.Kind == QuestRequirementKind.SelfCast, (_, have) => have + 1);

    /// <summary>A spell circle was bound to a staff (the authoritative side calls it for an accepted bind).</summary>
    public void OnCircleBound() => Advance(r => r.Kind == QuestRequirementKind.Bind, (_, have) => have + 1);

    /// <summary>An item entered the bound inventory: every open <c>obtain</c> requirement on it rereads the held count.</summary>
    public void OnGained(ushort id)
    {
        if (_held == null) return;
        Advance(r => r.Counts(QuestRequirementKind.Obtain, HotMetals.ColdOf(id)), (r, _) => HeldOf(r));
    }

    /// <summary>Something was made; a piece hammered hot counts as the piece it cools into. The one place every craft and forge of a
    /// player passes, so it also tells the bound inventory, whose age may rise (<see cref="Inventory.NoteMade"/>); a
    /// partner's does not.</summary>
    public void OnCrafted(ushort id, int count)
    {
        var cold = HotMetals.ColdOf(id);
        if (count > 0) _made?.Invoke(cold);
        Add(QuestRequirementKind.Craft, cold, count);
    }

    /// <summary>Hot metal this player threw cooled in water into <paramref name="count"/> of
    /// <paramref name="coldId"/>.</summary>
    public void OnQuenched(ushort coldId, int count) => Add(QuestRequirementKind.Quench, coldId, count);

    public void OnBroke(ushort blockId) => Add(QuestRequirementKind.Break, blockId, 1);

    public void OnPlaced(ushort blockId) => Add(QuestRequirementKind.Place, blockId, 1);

    /// <summary>A multiblock pressed into its structure by hand; <paramref name="anchorId"/> is the structure's anchor block.</summary>
    public void OnBuilt(ushort anchorId) => Add(QuestRequirementKind.Build, anchorId, 1);

    public void OnKilled(string entity) => AddEntity(QuestRequirementKind.Kill, entity);

    /// <summary>A wild animal became this player's (the authoritative side calls it for the feeding that tamed it).</summary>
    public void OnTamed(string entity) => AddEntity(QuestRequirementKind.Tame, entity);

    /// <summary>This player got on a mount (the authoritative side calls it for a ride it granted).</summary>
    public void OnRode(string entity) => AddEntity(QuestRequirementKind.Ride, entity);

    private void AddEntity(QuestRequirementKind kind, string entity) =>
        AdvanceShared(r => r.CountsEntity(kind, entity), (_, have) => have + 1);

    private void Add(QuestRequirementKind kind, ushort id, int count)
    {
        if (count <= 0) return;
        AdvanceShared(r => r.Counts(kind, id), (_, have) => have + count);
    }

    /// <summary>The logs of the other members of this player's group who are online (empty out of a group): each counted
    /// event advances them as well, so a group's counts add up instead of each member counting alone.</summary>
    public void SetPartners(IReadOnlyList<QuestLog> partners) => _partners = partners;

    // A counted event: this log, then every partner's, each by its own open quests
    private void AdvanceShared(Func<QuestRequirement, bool> matches, Func<QuestRequirement, int, int> next)
    {
        Advance(matches, next);
        foreach (var partner in _partners)
            if (!ReferenceEquals(partner, this)) partner.Advance(matches, next);
    }

    /// <summary>
    /// Brings in another log's progress (a group member's, or the group's saved share): every quest complete there
    /// completes here (raising <see cref="Completed"/>, its unlocked children checking what is held), and every
    /// requirement takes the higher of the two counts. Never lowers anything. Returns whether anything changed.
    /// </summary>
    public bool MergeFrom(QuestSaveData data)
    {
        var changed = false;
        foreach (var (id, counts) in data.Progress ?? [])
        {
            if (!TryFind(id, out var quest) || _complete[quest.Index] || counts == null) continue;
            var progress = _progress[quest.Index];
            for (var r = 0; r < Math.Min(progress.Length, counts.Length); r++)
            {
                var value = Math.Clamp(counts[r], 0, quest.Requirements[r].Count);
                if (value <= progress[r]) continue;
                progress[r] = value;
                changed = true;
            }
        }

        var completed = new List<QuestType>();
        foreach (var id in data.Completed ?? [])
        {
            if (!TryFind(id, out var quest) || _complete[quest.Index]) continue;
            _complete[quest.Index] = true;
            for (var r = 0; r < quest.Requirements.Count; r++)
                _progress[quest.Index][r] = quest.Requirements[r].Count;
            completed.Add(quest);
        }
        if (!changed && completed.Count == 0) return false;

        _shown = null;
        Changed = true;
        foreach (var quest in completed)
            Completed?.Invoke(quest);
        // What the merge unlocked counts what this player holds, like a completion of their own would
        foreach (var quest in completed)
        foreach (var child in quest.Children)
        {
            var unlocked = Book.Quests[child];
            if (!_complete[child] && IsUnlocked(unlocked)) CheckHeld(unlocked);
        }
        return true;
    }

    // Moves every matching requirement of the quests open and unlocked before the event to next(have)
    // (never down, never past its count), then completes the quests that are done. The open set is taken
    // first, so a quest the event itself unlocks only counts what is held (CheckHeld), not the event again.
    private void Advance(Func<QuestRequirement, bool> matches, Func<QuestRequirement, int, int> next)
    {
        var open = Book.Quests.Where(q => !_complete[q.Index] && IsUnlocked(q)).ToList();
        foreach (var quest in open)
        {
            var progress = _progress[quest.Index];
            var moved = false;
            for (var r = 0; r < quest.Requirements.Count; r++)
            {
                var requirement = quest.Requirements[r];
                if (!matches(requirement)) continue;
                var value = Math.Max(progress[r], Math.Min(requirement.Count, next(requirement, progress[r])));
                if (value == progress[r]) continue;
                progress[r] = value;
                moved = true;
            }
            if (!moved) continue;
            Changed = true;
            if (!_complete[quest.Index]) TryComplete(quest);
        }
    }

    private void TryComplete(QuestType quest)
    {
        var progress = _progress[quest.Index];
        var met = 0;
        for (var r = 0; r < quest.Requirements.Count; r++)
            if (progress[r] >= quest.Requirements[r].Count) met++;
        if (met == 0 || (!quest.AnyOf && met < quest.Requirements.Count)) return;

        _complete[quest.Index] = true;
        _shown = null;
        Changed = true;
        Completed?.Invoke(quest);
        foreach (var child in quest.Children)
        {
            var unlocked = Book.Quests[child];
            if (!_complete[child] && IsUnlocked(unlocked)) CheckHeld(unlocked);
        }
    }

    // A quest that just unlocked counts what the player already holds toward its obtain requirements and what
    // they have already learned and discovered toward its spell circle and waystone ones
    private void CheckHeld(QuestType quest)
    {
        if (_held == null) return;
        var progress = _progress[quest.Index];
        for (var r = 0; r < quest.Requirements.Count; r++)
        {
            var requirement = quest.Requirements[r];
            var have = requirement.Kind switch
            {
                QuestRequirementKind.Obtain => HeldOf(requirement),
                QuestRequirementKind.Learn => LearnedAspects(),
                QuestRequirementKind.Discover => _arcana?.Spells.Count ?? 0,
                QuestRequirementKind.Waystone => _waystones?.Count ?? 0,
                _ => 0,
            };
            progress[r] = Math.Max(progress[r], Math.Min(requirement.Count, have));
        }
        TryComplete(quest);
    }

    // The quest a saved id names, today's or a former one
    private bool TryFind(string id, out QuestType quest) =>
        Book.TryGet(id, out quest) || (SaveNames.RenamedQuest(id) is { } renamed && Book.TryGet(renamed, out quest));

    // How many base aspects of the new magic the player has learned
    private int LearnedAspects() =>
        _arcana is { } study ? ArcanaRegistry.Catalog.Base.Count(aspect => study.Knows(aspect, 1)) : 0;

    // What the player holds toward an obtain requirement: the one item, or the sum across a tag's members
    private int HeldOf(QuestRequirement requirement)
    {
        if (requirement.Members == null) return HeldOf(requirement.Id);
        var held = 0;
        foreach (var member in requirement.Members) held += HeldOf(member);
        return held;
    }

    // A metal piece counts hot as well as cold
    private int HeldOf(ushort id) => _held!(id) + (HotMetals.CanHeat(id) ? _held!(HotMetals.HotOf(id)) : 0);

    /// <summary>Completes a quest and its unlock cascade as if its requirements were met (the scenario seam);
    /// false when it is already complete or still locked.</summary>
    public bool ForceComplete(QuestType quest)
    {
        if (_complete[quest.Index] || !IsUnlocked(quest)) return false;
        for (var r = 0; r < quest.Requirements.Count; r++)
            _progress[quest.Index][r] = quest.Requirements[r].Count;
        TryComplete(quest);
        return true;
    }

    /// <summary>
    /// The creative earn: completes the quest and every incomplete quest it depends on (parents before children, each
    /// raising <see cref="Completed"/> and its unlock cascade as a real completion would), so nothing complete sits under
    /// an open parent. Returns how many it completed (0 when the quest already was).
    /// </summary>
    public int ForceEarn(QuestType quest)
    {
        var order = new List<int>();
        var seen = new HashSet<int>();
        AncestorsFirst(quest.Index);
        var earned = 0;
        foreach (var index in order)
        {
            if (_complete[index]) continue;
            var ancestor = Book.Quests[index];
            for (var r = 0; r < ancestor.Requirements.Count; r++)
                _progress[index][r] = ancestor.Requirements[r].Count;
            TryComplete(ancestor);
            earned++;
        }
        return earned;

        void AncestorsFirst(int index)
        {
            if (!seen.Add(index)) return;
            foreach (var parent in Book.Quests[index].Parents) AncestorsFirst(parent);
            order.Add(index);
        }
    }

    /// <summary>
    /// The creative unearn: clears the quest and every quest that depends on it, however far down, back to no progress
    /// at all. Returns how many quests it changed (0 when none was complete or had progress).
    /// </summary>
    public int ForceUnearn(QuestType quest)
    {
        var changed = 0;
        var seen = new HashSet<int> { quest.Index };
        var queue = new Queue<int>([quest.Index]);
        while (queue.TryDequeue(out var index))
        {
            if (_complete[index] || _progress[index].Any(v => v > 0)) changed++;
            _complete[index] = false;
            Array.Clear(_progress[index]);
            foreach (var child in Book.Quests[index].Children)
                if (seen.Add(child)) queue.Enqueue(child);
        }
        if (changed == 0) return 0;
        _shown = null;
        Changed = true;
        return changed;
    }

    /// <summary>The progress by quest id (completed ids, and the counts of every open quest that has any).</summary>
    public QuestSaveData Export()
    {
        var data = new QuestSaveData { Completed = [], Progress = [] };
        foreach (var quest in Book.Quests)
        {
            if (_complete[quest.Index]) data.Completed.Add(quest.Id);
            else if (_progress[quest.Index].Any(v => v > 0)) data.Progress[quest.Id] = [.. _progress[quest.Index]];
        }
        return data;
    }

    /// <summary>
    /// Replaces the progress with <paramref name="data"/> (a save, or a server's snapshot on a client). An id
    /// this book does not know is dropped with a warning; counts are clamped to the requirement counts. Raises
    /// no <see cref="Completed"/>.
    /// </summary>
    public void Import(QuestSaveData data)
    {
        Array.Clear(_complete);
        _shown = null;
        foreach (var progress in _progress) Array.Clear(progress);

        foreach (var id in data.Completed ?? [])
        {
            if (TryFind(id, out var quest)) _complete[quest.Index] = true;
            else Log.Warn($"[Quests] Dropped unknown completed quest '{id}'.");
        }
        foreach (var (id, counts) in data.Progress ?? [])
        {
            if (!TryFind(id, out var quest))
            {
                Log.Warn($"[Quests] Dropped progress of unknown quest '{id}'.");
                continue;
            }
            var progress = _progress[quest.Index];
            for (var r = 0; r < Math.Min(progress.Length, counts?.Length ?? 0); r++)
                progress[r] = Math.Clamp(counts![r], 0, quest.Requirements[r].Count);
        }
        Changed = true;
    }

    /// <summary>The quests in <paramref name="data"/>'s completed list this log has not completed yet (a
    /// client's toast for a server snapshot).</summary>
    public List<QuestType> NewlyCompletedIn(QuestSaveData data)
    {
        var fresh = new List<QuestType>();
        foreach (var id in data.Completed ?? [])
            if (TryFind(id, out var quest) && !_complete[quest.Index])
                fresh.Add(quest);
        return fresh;
    }
}
