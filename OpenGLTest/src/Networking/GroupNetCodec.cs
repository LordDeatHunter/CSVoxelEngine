using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Saves;

namespace VoxelEngine.Networking;

/// <summary>What a client asks of its group (<see cref="NetMessage.GroupAction"/>).</summary>
public enum NetGroupAction : byte
{
    /// <summary>Start a new group (leaving the current one).</summary>
    Create = 1,

    /// <summary>Join the group with the code the frame carries (leaving the current one).</summary>
    Join = 2,

    /// <summary>Leave the current group.</summary>
    Leave = 3,
}

/// <summary>What a <see cref="NetMessage.GroupState"/> answers besides the state itself, for the group screen's notice.</summary>
public enum GroupNotice : byte
{
    None = 0,
    Created = 1,
    Joined = 2,
    Left = 3,
    /// <summary>A join named a code no group has.</summary>
    NoSuchGroup = 4,
}

/// <summary>One member as a <see cref="NetMessage.GroupState"/> lists them.</summary>
public readonly record struct GroupMemberInfo(string Name, bool Online);

/// <summary>A player's group as the server tells them: its invite code and members, or no group (a null code).</summary>
public sealed record GroupStateData(string? Code, IReadOnlyList<GroupMemberInfo> Members, GroupNotice Notice = GroupNotice.None)
{
    /// <summary>No group.</summary>
    public static GroupStateData None(GroupNotice notice = GroupNotice.None) => new(null, [], notice);

    /// <summary>Whether the player called <paramref name="name"/> is a member, by the slug of the name as the server's
    /// own groups judge it.</summary>
    public bool Includes(string name)
    {
        if (name.Length == 0) return false;
        var slug = WorldNames.Slug(name);
        foreach (var member in Members)
            if (WorldNames.Slug(member.Name) == slug)
                return true;
        return false;
    }
}

/// <summary>
/// The group frames, their only writer and reader. <see cref="NetMessage.GroupAction"/>: <c>(byte action, string code)</c>,
/// the code empty but for a join. <see cref="NetMessage.GroupState"/>: <c>(byte notice, bool inGroup)</c>, then for a group
/// <c>(string code, int count)</c> and per member <c>(string name, bool online)</c>. A reader refuses an unknown action or
/// notice, a code longer than <see cref="MaxCodeLength"/> and a member count past <see cref="MaxMembers"/> as
/// <see cref="InvalidDataException"/>.
/// </summary>
public static class GroupNetCodec
{
    /// <summary>The longest code a frame may carry (a typed one is checked against the groups, not here).</summary>
    public const int MaxCodeLength = 16;

    /// <summary>The most members one state frame may list.</summary>
    public const int MaxMembers = 256;

    public static void WriteAction(PacketWriter writer, NetGroupAction action, string code = "")
    {
        writer.Write((byte)action);
        writer.Write(code.Length > MaxCodeLength ? code[..MaxCodeLength] : code);
    }

    public static (NetGroupAction Action, string Code) ReadAction(PacketReader reader)
    {
        var action = (NetGroupAction)reader.ReadByte();
        if (action is < NetGroupAction.Create or > NetGroupAction.Leave)
            throw new InvalidDataException($"unknown group action {(byte)action}");
        var code = reader.ReadString();
        if (code.Length > MaxCodeLength)
            throw new InvalidDataException("group code too long");
        return (action, code);
    }

    public static void WriteState(PacketWriter writer, GroupStateData state)
    {
        writer.Write((byte)state.Notice);
        writer.Write(state.Code != null);
        if (state.Code == null) return;
        writer.Write(state.Code);
        var count = Math.Min(state.Members.Count, MaxMembers);
        writer.Write(count);
        for (var i = 0; i < count; i++)
        {
            writer.Write(state.Members[i].Name);
            writer.Write(state.Members[i].Online);
        }
    }

    public static GroupStateData ReadState(PacketReader reader)
    {
        var notice = (GroupNotice)reader.ReadByte();
        if (notice > GroupNotice.NoSuchGroup)
            throw new InvalidDataException($"unknown group notice {(byte)notice}");
        if (!reader.ReadBool()) return GroupStateData.None(notice);
        var code = reader.ReadString();
        if (code.Length > MaxCodeLength)
            throw new InvalidDataException("group code too long");
        var count = reader.ReadInt();
        if (count < 0 || count > MaxMembers)
            throw new InvalidDataException($"group of {count} members");
        var members = new List<GroupMemberInfo>(count);
        for (var i = 0; i < count; i++)
            members.Add(new GroupMemberInfo(reader.ReadString(), reader.ReadBool()));
        return new GroupStateData(code, members, notice);
    }
}
