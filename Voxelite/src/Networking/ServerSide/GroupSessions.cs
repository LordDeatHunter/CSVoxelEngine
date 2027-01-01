using System.Linq;
using VoxelEngine.Saves;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's side of the player groups (<see cref="PlayerGroups"/>, loaded from and saved to the world folder's
/// <see cref="PlayerGroups.FileName"/>): answers a client's <see cref="NetMessage.GroupAction"/> (create, join by code,
/// leave) with a <see cref="NetMessage.GroupState"/> to that player, tells every member when their group's members or who
/// of them is online changed, shares the members' quests, towers and dungeon marks each tick (<see cref="PlayerGroups.Sync"/>, before the
/// changed quests and inventories go out) and queues the file when the groups changed. Main thread only.
/// </summary>
internal sealed class GroupSessions(ServerState state)
{
    /// <summary>The groups, read from the world's save store (none without one).</summary>
    internal PlayerGroups Groups { get; } =
        PlayerGroups.FromBytes(state.World.SaveStore?.ReadFile(PlayerGroups.FileName));

    /// <summary>A client's group action: the player's group changes and they are told the result; the members of a group
    /// that gained or lost someone hear of it with the next <see cref="Tick"/>.</summary>
    internal void OnAction(ClientConnection client, PacketReader reader)
    {
        var (action, code) = GroupNetCodec.ReadAction(reader);
        if (!state.Players.TryGetValue(client.Id, out var player)) return;
        var notice = GroupNotice.None;
        switch (action)
        {
            case NetGroupAction.Create:
                Groups.Create(player.Name);
                notice = GroupNotice.Created;
                break;
            case NetGroupAction.Join:
                notice = Groups.TryJoin(code, player.Name, out _) ? GroupNotice.Joined : GroupNotice.NoSuchGroup;
                break;
            case NetGroupAction.Leave:
                if (Groups.Leave(player.Name) != null) notice = GroupNotice.Left;
                player.Quests.SetPartners([]);
                break;
        }
        Send(client, player.Name, notice);
    }

    /// <summary>A player joined the server: their group (or none) goes to them, and their group's members see them online.</summary>
    internal void OnJoined(ClientConnection client, ServerPlayer player)
    {
        Send(client, player.Name, GroupNotice.None);
        if (Groups.GroupOf(player.Name) is { } group) TellMembers(group);
    }

    /// <summary>A player left the server: the rest of their group sees them offline.</summary>
    internal void OnLeft(string name)
    {
        if (Groups.GroupOf(name) is { } group) TellMembers(group);
    }

    /// <summary>The frame's sharing among the players online, then the news of every changed membership.</summary>
    internal void Tick()
    {
        Groups.Sync(state.PlayerList, state.World.Landmarks.Towers);
        foreach (var group in Groups.TakeMembershipChanges())
            TellMembers(group);
    }

    /// <summary>Queues the groups file when the groups changed since the last save; nothing without a store.</summary>
    internal void Save()
    {
        if (!Groups.Dirty || state.World.SaveStore is not { } store) return;
        store.EnqueueFile(PlayerGroups.FileName, Groups.ToBytes());
        Groups.Dirty = false;
    }

    // Every member online of the group gets its current state
    private void TellMembers(PlayerGroups.PlayerGroup group)
    {
        foreach (var player in state.PlayerList)
            if (ReferenceEquals(Groups.GroupOf(player.Name), group) && state.Clients.TryGetValue(player.Id, out var client))
                Send(client, player.Name, GroupNotice.None);
    }

    // The group of the player called name as that player sees it: the code and the members, each flagged online or not
    private void Send(ClientConnection client, string name, GroupNotice notice)
    {
        var group = Groups.GroupOf(name);
        var data = group == null
            ? GroupStateData.None(notice)
            : new GroupStateData(group.Code,
                group.Members.Select(m => new GroupMemberInfo(m,
                    state.PlayerList.Any(p => WorldNames.Slug(p.Name) == WorldNames.Slug(m)))).ToList(),
                notice);
        using var writer = new PacketWriter(NetMessage.GroupState);
        GroupNetCodec.WriteState(writer, data);
        client.Send(writer.ToArray());
    }
}
