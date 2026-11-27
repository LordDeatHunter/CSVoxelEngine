using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Quests;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The player groups (<see cref="PlayerGroups"/>): codes, joining and leaving, the file, and the sharing — a group's counted
/// quest events add up across its members, what one member has done or holds reaches the rest, an offline member gets
/// the group's progress back on return, marked towers are shared, and a player out of every group shares nothing.
/// </summary>
public sealed class PlayerGroupsTests
{
    public PlayerGroupsTests() => TestContent.EnsureLoaded();

    private static ServerPlayer Player(int id, string name) => new(id, name, new Vector3(0.5f, 70f, 0.5f));

    private static QuestType KillQuest()
    {
        // A root quest (unlocked from the start) counting kills of one entity more than once
        return QuestRegistry.Book.Quests.First(q => q.Parents.Count == 0 && q.Requirements.Count == 1
                                                    && q.Requirements[0].Kind == QuestRequirementKind.Kill
                                                    && q.Requirements[0].Count >= 2);
    }

    [Fact]
    public void ACodeLetsAnyoneJoinAndAGroupEndsWithItsLastMember()
    {
        var groups = new PlayerGroups();
        var group = groups.Create("Alice");
        Assert.Equal(PlayerGroups.CodeLength, group.Code.Length);
        Assert.All(group.Code, c => Assert.Contains(c, PlayerGroups.CodeAlphabet));

        // A typed code is forgiving about case and spaces; a wrong one changes nothing
        Assert.True(groups.TryJoin($" {group.Code.ToLowerInvariant()} ", "Bob", out var joined));
        Assert.Same(group, joined);
        Assert.False(groups.TryJoin("ZZZZZZ" == group.Code ? "YYYYYY" : "ZZZZZZ", "Carol", out _));
        Assert.Null(groups.GroupOf("Carol"));
        Assert.Same(group, groups.GroupOf("bob"));

        // Starting or joining another group leaves the old one; the last one out ends it
        var other = groups.Create("Bob");
        Assert.NotEqual(group.Code, other.Code);
        Assert.Equal(["Alice"], group.Members);
        groups.Leave("Alice");
        Assert.DoesNotContain(group, groups.Groups);
        Assert.False(groups.TryJoin(group.Code, "Carol", out _));
    }

    [Fact]
    public void TheGroupsSurviveTheirFileAndADamagedOneReadsAsNone()
    {
        var groups = new PlayerGroups();
        var group = groups.Create("Alice");
        groups.TryJoin(group.Code, "Bob", out _);
        group.Towers.Add(100, -200);
        group.Quests.OnKilled(KillQuest().Requirements[0].Entity!);

        var back = PlayerGroups.FromBytes(groups.ToBytes());
        var restored = back.GroupOf("Bob");
        Assert.NotNull(restored);
        Assert.Equal(group.Code, restored!.Code);
        Assert.Equal(["Alice", "Bob"], restored.Members);
        Assert.True(restored.Towers.Contains(100, -200));
        Assert.Equal(1, restored.Quests.ProgressOf(KillQuest(), 0));

        Assert.Empty(PlayerGroups.FromBytes("{ not json"u8.ToArray()).Groups);
        Assert.Empty(PlayerGroups.FromBytes(null).Groups);
    }

    [Fact]
    public void AGroupsKillsAddUpAndEveryoneSeesTheResult()
    {
        var quest = KillQuest();
        var entity = quest.Requirements[0].Entity!;
        var need = quest.Requirements[0].Count;
        var groups = new PlayerGroups();
        var alice = Player(1, "Alice");
        var bob = Player(2, "Bob");
        var loner = Player(3, "Loner");
        groups.TryJoin(groups.Create("Alice").Code, "Bob", out _);
        ServerPlayer[] online = [alice, bob, loner];
        groups.Sync(online, null);

        // Each member kills fewer than the quest needs, together enough: both finish it
        for (var i = 0; i < need - 1; i++) alice.Quests.OnKilled(entity);
        bob.Quests.OnKilled(entity);
        groups.Sync(online, null);
        Assert.True(alice.Quests.IsComplete(quest));
        Assert.True(bob.Quests.IsComplete(quest));

        // Someone out of the group shares nothing
        Assert.False(loner.Quests.IsComplete(quest));
        Assert.Equal(0, loner.Quests.ProgressOf(quest, 0));
    }

    [Fact]
    public void AMemberWhoWasAwayCatchesUpAndBringsTheirOwnProgress()
    {
        var quest = KillQuest();
        var entity = quest.Requirements[0].Entity!;
        var groups = new PlayerGroups();
        var code = groups.Create("Alice").Code;
        groups.TryJoin(code, "Bob", out _);
        var alice = Player(1, "Alice");

        // Alice plays alone while Bob is away
        groups.Sync([alice], null);
        for (var i = 0; i < quest.Requirements[0].Count; i++) alice.Quests.OnKilled(entity);
        groups.Sync([alice], null);

        // Bob comes back with a tower of his own marked: he gets the quest, Alice gets the tower
        var bob = Player(2, "Bob");
        bob.Inventory.TowerMarks.Add(64, 128);
        groups.Sync([alice, bob], null);
        Assert.True(bob.Quests.IsComplete(quest));
        Assert.True(alice.Inventory.TowerMarks.Contains(64, 128));
        Assert.True(alice.InventoryChanged);
        Assert.True(groups.Dirty);
    }

    [Fact]
    public void MergingNeverLowersProgressAndCompletesWhatTheOtherCompleted()
    {
        var quest = KillQuest();
        var entity = quest.Requirements[0].Entity!;
        var ahead = new QuestLog(QuestRegistry.Book);
        var behind = new QuestLog(QuestRegistry.Book);
        ahead.OnKilled(entity);

        Assert.True(behind.MergeFrom(ahead.Export()));
        Assert.Equal(1, behind.ProgressOf(quest, 0));
        // Merging an older state back takes nothing away, and an equal one changes nothing
        Assert.False(ahead.MergeFrom(new QuestLog(QuestRegistry.Book).Export()));
        Assert.False(behind.MergeFrom(ahead.Export()));

        QuestType? completed = null;
        behind.Completed += q => completed = q;
        for (var i = 0; i < quest.Requirements[0].Count; i++) ahead.OnKilled(entity);
        Assert.True(behind.MergeFrom(ahead.Export()));
        Assert.True(behind.IsComplete(quest));
        Assert.Same(quest, completed);
    }

    [Fact]
    public void GroupFramesRoundTrip()
    {
        using (var writer = new PacketWriter(NetMessage.GroupAction))
        {
            GroupNetCodec.WriteAction(writer, NetGroupAction.Join, "ABC234");
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.GroupAction, reader.Message);
            Assert.Equal((NetGroupAction.Join, "ABC234"), GroupNetCodec.ReadAction(reader));
        }

        var state = new GroupStateData("ABC234", [new GroupMemberInfo("Alice", true), new GroupMemberInfo("Bob", false)],
            GroupNotice.Joined);
        using (var writer = new PacketWriter(NetMessage.GroupState))
        {
            GroupNetCodec.WriteState(writer, state);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.GroupState, reader.Message);
            var back = GroupNetCodec.ReadState(reader);
            Assert.Equal(state.Code, back.Code);
            Assert.Equal(state.Members, back.Members);
            Assert.Equal(state.Notice, back.Notice);
        }

        using (var writer = new PacketWriter(NetMessage.GroupState))
        {
            GroupNetCodec.WriteState(writer, GroupStateData.None(GroupNotice.NoSuchGroup));
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.GroupState, reader.Message);
            var back = GroupNetCodec.ReadState(reader);
            Assert.Null(back.Code);
            Assert.Equal(GroupNotice.NoSuchGroup, back.Notice);
        }
    }
}
