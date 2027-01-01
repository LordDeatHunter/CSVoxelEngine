using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.UI.Groups;

/// <summary>
/// The group card's state, one instance shared by the quest book and the map screen (each draws a GROUP button that opens
/// the same card): whether it is open, the invite-code field, the last notice, and the player's group as the server last
/// told it (<see cref="Current"/>, a <see cref="NetMessage.GroupState"/>). Only a connected client has groups
/// (<see cref="Connected"/>); singleplayer shows a hint instead. GL-free.
/// </summary>
public sealed class GroupView
{
    public bool IsOpen { get; private set; }

    /// <summary>The invite code typed to join a group.</summary>
    public TextFieldState Code { get; } = new(PlayerGroups.CodeLength);

    /// <summary>Whether the code field has the keyboard (the screen's own keys then do nothing).</summary>
    public bool CodeFocused { get; set; }

    /// <summary>One line under the card's controls: what the last action came to.</summary>
    public string? Notice { get; set; }

    /// <summary>The player's group as the server last told it; null in no group.</summary>
    public GroupStateData? Current { get; private set; }

    /// <summary>Whether this is a connected client (groups live on a server).</summary>
    public bool Connected { get; set; }

    public bool InGroup => Current?.Code != null;

    public void Open()
    {
        IsOpen = true;
        Notice = null;
        CodeFocused = !InGroup && Connected;
    }

    public void Close()
    {
        IsOpen = false;
        CodeFocused = false;
    }

    /// <summary>Takes the server's word on the player's group, with the notice its answer carries.</summary>
    public void Apply(GroupStateData state)
    {
        Current = state;
        if (state.Code != null) Code.Clear();
        if (NoticeText(state.Notice) is { } text) Notice = text;
        CodeFocused = CodeFocused && state.Code == null;
    }

    /// <summary>Forgets everything (a world closed or a connection ended).</summary>
    public void Reset()
    {
        Close();
        Current = null;
        Notice = null;
        Code.Clear();
        Connected = false;
    }

    /// <summary>The line a notice shows, or null for none.</summary>
    public static string? NoticeText(GroupNotice notice) => notice switch
    {
        GroupNotice.Created => "Group created - share the code to invite others",
        GroupNotice.Joined => "Joined the group",
        GroupNotice.Left => "You left the group",
        GroupNotice.NoSuchGroup => "No group has that code",
        _ => null,
    };
}
