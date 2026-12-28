using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// A server's player groups: any player may start one (<see cref="Create"/>), which gets a short invite code
/// (<see cref="CodeLength"/> characters from <see cref="CodeAlphabet"/>), and any player who knows the code joins it
/// (<see cref="TryJoin"/>); a player is in at most one group and a group whose last member leaves is gone. A group shares
/// its members' quest progress and their map waypoints (the battle towers and volcanoes marked with maps, and the
/// discovered dungeons); their waystone discoveries and the
/// waystone pins stay each player's own. <see cref="Sync"/> keeps the members online equal each tick: their counted quest
/// events already advance one another (<see cref="QuestLog.SetPartners"/>), and every quest one of them (or the group's
/// saved share, for members offline) has done, or got further in, is merged into the rest
/// (<see cref="QuestLog.MergeFrom"/>), as is every tower or volcano one of them marked and every dungeon one of them
/// discovered. Members are kept by the slug of their name,
/// the key of their save file. The whole registry is one file, <see cref="FileName"/>, in the world folder. GL-free; main
/// thread only.
/// </summary>
public sealed class PlayerGroups(Func<int>? random = null)
{
    /// <summary>The world-folder file the groups are saved in.</summary>
    public const string FileName = "groups.json";

    /// <summary>How many characters an invite code has.</summary>
    public const int CodeLength = 6;

    /// <summary>The characters an invite code is made of: capitals and digits, never ones that read alike (0/O, 1/I/L).</summary>
    public const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly Func<int> _random = random ?? (() => Random.Shared.Next());
    private readonly Dictionary<string, PlayerGroup> _byCode = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PlayerGroup> _bySlug = new(StringComparer.Ordinal);

    /// <summary>Set by every change worth saving; the server clears it once it has queued the file.</summary>
    public bool Dirty { get; set; }

    /// <summary>One group: its invite code, its members (in joining order) and what it shares while they are away.</summary>
    public sealed class PlayerGroup(string code)
    {
        public string Code { get; } = code;

        /// <summary>The members' display names, in joining order.</summary>
        public List<string> Members { get; } = [];

        /// <summary>The quest progress the group has reached together, kept for members offline.</summary>
        public QuestLog Quests { get; } = new(QuestRegistry.Book);

        /// <summary>Every tower a member marked, kept for members offline.</summary>
        public PlaceMarks Towers { get; } = new();

        /// <summary>Every volcano a member marked, kept for members offline.</summary>
        public PlaceMarks Volcanoes { get; } = new();

        /// <summary>Every pyramid a member marked, kept for members offline.</summary>
        public PlaceMarks Pyramids { get; } = new();

        /// <summary>Every Lost Garden a member marked, kept for members offline.</summary>
        public PlaceMarks Gardens { get; } = new();

        /// <summary>Every spider den a member marked, kept for members offline.</summary>
        public PlaceMarks Dens { get; } = new();

        /// <summary>The group's share of one kind of place (<see cref="Towers"/>, <see cref="Volcanoes"/>,
        /// <see cref="Pyramids"/>, <see cref="Gardens"/>, <see cref="Dens"/>).</summary>
        public PlaceMarks MarksOf(MapPlace place) => place switch
        {
            MapPlace.Tower => Towers,
            MapPlace.Pyramid => Pyramids,
            MapPlace.LostGarden => Gardens,
            MapPlace.Den => Dens,
            _ => Volcanoes,
        };

        /// <summary>Every dungeon a member discovered, kept for members offline.</summary>
        public DungeonMarks Dungeons { get; } = new();

        /// <summary>Whether a membership changed since the members were last told.</summary>
        internal bool MembershipChanged { get; set; }

        /// <summary>Who of the members was online at the last sync (their slugs, sorted and joined), so a member coming
        /// back brings their progress in and takes the group's.</summary>
        internal string LastOnline { get; set; } = "";
    }

    /// <summary>Every group.</summary>
    public IEnumerable<PlayerGroup> Groups => _byCode.Values;

    /// <summary>The group the player called <paramref name="name"/> is in, or null.</summary>
    public PlayerGroup? GroupOf(string name) => _bySlug.GetValueOrDefault(WorldNames.Slug(name));

    /// <summary>Whether the players called <paramref name="a"/> and <paramref name="b"/> are in one group, online or not:
    /// what lets one ride the other's tamed mounts.</summary>
    public bool AreTogether(string a, string b) => GroupOf(a) is { } group && ReferenceEquals(group, GroupOf(b));

    /// <summary>A code in its canonical shape (trimmed, upper case), as a player may have typed it.</summary>
    public static string Normalize(string code) => code.Trim().ToUpperInvariant();

    /// <summary>Starts a new group with the player called <paramref name="name"/> as its only member (leaving the group
    /// they were in), under a fresh code.</summary>
    public PlayerGroup Create(string name)
    {
        Leave(name);
        string code;
        do code = NewCode();
        while (_byCode.ContainsKey(code));
        var group = new PlayerGroup(code);
        _byCode[code] = group;
        AddMember(group, name);
        return group;
    }

    /// <summary>Puts the player called <paramref name="name"/> into the group with invite code <paramref name="code"/>
    /// (leaving the group they were in); false, and nothing changed, when no group has that code.</summary>
    public bool TryJoin(string code, string name, out PlayerGroup group)
    {
        if (!_byCode.TryGetValue(Normalize(code), out group!)) return false;
        if (ReferenceEquals(GroupOf(name), group)) return true;
        Leave(name);
        AddMember(group, name);
        return true;
    }

    /// <summary>Takes the player called <paramref name="name"/> out of their group, which is dropped once empty. Returns
    /// the group they left (null when they were in none).</summary>
    public PlayerGroup? Leave(string name)
    {
        var slug = WorldNames.Slug(name);
        if (!_bySlug.Remove(slug, out var group)) return null;
        group.Members.RemoveAll(m => WorldNames.Slug(m) == slug);
        group.MembershipChanged = true;
        if (group.Members.Count == 0) _byCode.Remove(group.Code);
        Dirty = true;
        return group;
    }

    private void AddMember(PlayerGroup group, string name)
    {
        group.Members.Add(name);
        _bySlug[WorldNames.Slug(name)] = group;
        group.MembershipChanged = true;
        Dirty = true;
    }

    private string NewCode()
    {
        Span<char> code = stackalloc char[CodeLength];
        for (var i = 0; i < CodeLength; i++)
            code[i] = CodeAlphabet[(int)((uint)_random() % (uint)CodeAlphabet.Length)];
        return new string(code);
    }

    /// <summary>
    /// One tick of sharing among the players online (<paramref name="online"/>): each member's counted quest events are
    /// relayed to the other members online, and wherever one member (or the group's saved share) is further, the others
    /// catch up, quests, marked towers and volcanoes and discovered dungeons alike. A member's tower forgotten because its
    /// king fell (<paramref name="towers"/>, <see cref="PlaceMarking.ForgetConquered"/>) leaves the share too. Players in no group
    /// relay to nobody.
    /// </summary>
    public void Sync(IReadOnlyList<ServerPlayer> online, TowerManager? towers)
    {
        foreach (var player in online)
            if (GroupOf(player.Name) == null) player.Quests.SetPartners([]);

        foreach (var group in _byCode.Values)
        {
            var members = online.Where(p => ReferenceEquals(GroupOf(p.Name), group)).ToList();
            var logs = members.Select(p => p.Quests).ToList();
            foreach (var member in members)
                member.Quests.SetPartners(logs);
            if (members.Count == 0) continue;
            SyncQuests(group, members);
            foreach (var place in MapPlaces.All)
                SyncPlaces(group, members, place, towers);
            SyncDungeons(group, members);
        }
    }

    // Everyone online brings their progress into the share, then takes the share back: only a member who changed, or a
    // change of who is online (a newcomer, a member back from away), makes it run
    private void SyncQuests(PlayerGroup group, List<ServerPlayer> members)
    {
        var online = string.Join('/', members.Select(m => WorldNames.Slug(m.Name)).Order(StringComparer.Ordinal));
        var arrived = online != group.LastOnline;
        group.LastOnline = online;
        if (!arrived && !members.Any(m => m.Quests.Changed)) return;
        var shareMoved = false;
        foreach (var member in members)
            shareMoved |= group.Quests.MergeFrom(member.Quests.Export());
        var share = group.Quests.Export();
        foreach (var member in members)
            member.Quests.MergeFrom(share);
        if (shareMoved) Dirty = true;
    }

    // The same for the places marked with maps, kind by kind: the share takes every member's, a fallen king's tower
    // leaves it, then every member takes the share (a changed inventory goes out to its client with the next snapshot)
    private void SyncPlaces(PlayerGroup group, List<ServerPlayer> members, MapPlace place, TowerManager? towers)
    {
        var share = group.MarksOf(place);
        var before = share.Version;
        foreach (var member in members)
        foreach (var (x, z) in member.Inventory.MarksOf(place).Places)
            share.Add(x, z);
        if (place == MapPlace.Tower && towers != null) PlaceMarking.ForgetConquered(share, towers);
        if (share.Version != before) Dirty = true;
        foreach (var member in members)
        {
            var marks = member.Inventory.MarksOf(place);
            var changed = false;
            foreach (var (x, z) in share.Places)
                changed |= marks.Add(x, z);
            if (changed) member.InventoryChanged = true;
        }
    }

    // The same for the discovered dungeons: the share takes every member's, then every member takes the share
    private void SyncDungeons(PlayerGroup group, List<ServerPlayer> members)
    {
        var before = group.Dungeons.Version;
        foreach (var member in members)
        foreach (var mark in member.Inventory.DungeonMarks.Items)
            group.Dungeons.Add(mark);
        if (group.Dungeons.Version != before) Dirty = true;
        foreach (var member in members)
        {
            var marks = member.Inventory.DungeonMarks;
            var changed = false;
            foreach (var mark in group.Dungeons.Items)
                changed |= marks.Add(mark);
            if (changed) member.InventoryChanged = true;
        }
    }

    /// <summary>Takes and clears every group whose membership changed since the last call, so the server can tell their
    /// members.</summary>
    public List<PlayerGroup> TakeMembershipChanges()
    {
        var changed = _byCode.Values.Where(g => g.MembershipChanged).ToList();
        foreach (var group in changed) group.MembershipChanged = false;
        return changed;
    }

    // ---- Persistence ----

    private sealed class GroupsFile
    {
        public List<GroupEntry>? Groups { get; set; }
    }

    private sealed class GroupEntry
    {
        public string? Code { get; set; }
        public List<string>? Members { get; set; }
        public QuestSaveData? Quests { get; set; }
        public List<int[]>? Towers { get; set; }
        public List<int[]>? Volcanoes { get; set; }
        public List<int[]>? Pyramids { get; set; }
        public List<int[]>? Gardens { get; set; }
        public List<int[]>? Dens { get; set; }
        public List<PlayerSaveData.DungeonMarkData>? Dungeons { get; set; }
    }

    /// <summary>The registry as <see cref="FileName"/>'s bytes.</summary>
    public byte[] ToBytes()
    {
        var file = new GroupsFile
        {
            Groups = _byCode.Values.Select(g => new GroupEntry
            {
                Code = g.Code,
                Members = [.. g.Members],
                Quests = g.Quests.Export(),
                Towers = g.Towers.ToColumns(),
                Volcanoes = g.Volcanoes.ToColumns(),
                Pyramids = g.Pyramids.ToColumns(),
                Gardens = g.Gardens.ToColumns(),
                Dens = g.Dens.ToColumns(),
                Dungeons = InventorySaveCodec.ExportDungeonMarks(g.Dungeons),
            }).ToList(),
        };
        return JsonSerializer.SerializeToUtf8Bytes(file);
    }

    /// <summary>The registry saved in <paramref name="bytes"/> (empty for none); a damaged file is warned and read as no
    /// groups, an entry without a legal code or members is dropped, and a player listed twice stays in the first group.</summary>
    public static PlayerGroups FromBytes(byte[]? bytes, Func<int>? random = null)
    {
        var groups = new PlayerGroups(random);
        if (bytes == null) return groups;
        GroupsFile? file;
        try
        {
            file = JsonSerializer.Deserialize<GroupsFile>(bytes);
        }
        catch (JsonException e)
        {
            Log.Warn($"Groups: ignoring a damaged {FileName} ({e.Message})");
            return groups;
        }
        foreach (var entry in file?.Groups ?? [])
        {
            var code = entry.Code is { } c ? Normalize(c) : "";
            if (code.Length != CodeLength || code.Any(ch => !CodeAlphabet.Contains(ch)) || groups._byCode.ContainsKey(code))
                continue;
            var group = new PlayerGroup(code);
            foreach (var member in entry.Members ?? [])
            {
                if (!PlayerNames.IsValid(member) || groups._bySlug.ContainsKey(WorldNames.Slug(member))) continue;
                group.Members.Add(member);
                groups._bySlug[WorldNames.Slug(member)] = group;
            }
            if (group.Members.Count == 0) continue;
            if (entry.Quests != null) group.Quests.Import(entry.Quests);
            group.Quests.Changed = false;
            group.Towers.ReplaceColumns(entry.Towers);
            group.Volcanoes.ReplaceColumns(entry.Volcanoes);
            group.Pyramids.ReplaceColumns(entry.Pyramids);
            group.Gardens.ReplaceColumns(entry.Gardens);
            group.Dens.ReplaceColumns(entry.Dens);
            group.Dungeons.Replace(InventorySaveCodec.ImportDungeonMarks(entry.Dungeons));
            groups._byCode[code] = group;
        }
        return groups;
    }
}
