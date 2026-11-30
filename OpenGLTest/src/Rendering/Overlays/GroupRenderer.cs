using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Groups;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The GROUP button and, while open, the group card (<see cref="GroupView"/>, laid out by <see cref="GroupLayout"/>), drawn
/// over the quest book and the map screen alike: out of a group, CREATE GROUP and the invite-code field with JOIN; in
/// one, its invite code, its members (online ones bright) and LEAVE GROUP; singleplayer, a hint that groups need a
/// server. Main thread only, inside a UI pass.
/// </summary>
internal sealed class GroupRenderer(UIRenderer ui)
{
    internal void Draw(GroupView view, float time)
    {
        var canvas = ui.ScreenSize;
        ui.DrawButton(GroupLayout.Button(canvas), view.InGroup ? "GROUP *" : "GROUP", true, view.IsOpen ? AccentAmber : SlotBorderColor);
        if (!view.IsOpen) return;

        // Opaque: the UI pass is composited over the world, so a translucent card would let the world show through the
        // screen's own opaque backdrop
        var card = GroupLayout.Card(canvas);
        ui.DrawPanelFrame(card, opaque: true);
        ui.DrawTextMiddle("GROUP", new Vector2(card.Center.X, GroupLayout.Line(canvas, 34f)), ui.HeadScale, Rgba.White);

        using var _ = ui.UseFont(UiFont.Body);
        if (!view.Connected)
            ui.DrawTextMiddle("Groups need a server: host or join one",
                new Vector2(card.Center.X, GroupLayout.Line(canvas, 160f)), ui.CountScale, TextDim);
        else if (view.Current is { Code: { } code } group)
            DrawGroup(canvas, card.Center.X, code, group);
        else
            DrawNoGroup(view, canvas, card.Center.X, time);

        if (!string.IsNullOrEmpty(view.Notice))
            ui.TextBlocks.Draw(view.Notice, new UiRect(new Vector2(card.Center.X, GroupLayout.NoticeY(canvas)),
                new Vector2(card.Size.X - 40f, 44f)), ui.CountScale, AccentAmber, TextAlign.Center, middle: true);
        ui.DrawButton(GroupLayout.CloseButton(canvas), "CLOSE", true, SlotBorderColor);
    }

    // Out of a group: what a group shares, CREATE GROUP, then the invite code and JOIN
    private void DrawNoGroup(GroupView view, Vector2 canvas, float centerX, float time)
    {
        ui.DrawTextMiddle("Share quest progress and tower waypoints", new Vector2(centerX, GroupLayout.Line(canvas, 84f)),
            ui.CountScale, TextDim);
        ui.DrawButton(GroupLayout.CreateButton(canvas), "CREATE GROUP", true, ReadyGreen);
        ui.DrawTextMiddle("OR JOIN WITH AN INVITE CODE", new Vector2(centerX, GroupLayout.Line(canvas, 204f)),
            ui.CountScale, TextDim);
        var field = GroupLayout.CodeField(canvas);
        ui.DrawInputField(field.Center, field.Size, view.Code, view.CodeFocused, "CODE", time);
        ui.DrawButton(GroupLayout.JoinButton(canvas), "JOIN", true, AccentAmber);
    }

    // In a group: its invite code large, the members (online ones bright, "+N more" past the rows), LEAVE GROUP
    private void DrawGroup(Vector2 canvas, float centerX, string code, Networking.GroupStateData group)
    {
        ui.DrawTextMiddle("INVITE CODE", new Vector2(centerX, GroupLayout.Line(canvas, 84f)), ui.CountScale, TextDim);
        using (ui.UseFont(UiFont.Display))
            ui.DrawTextMiddle(code, new Vector2(centerX, GroupLayout.Line(canvas, 124f)), ui.HeadScale, AccentAmber);

        var left = GroupLayout.MemberLeft(canvas);
        var rows = GroupLayout.MemberRows;
        var shown = group.Members.Count > rows ? rows - 1 : group.Members.Count;
        for (var i = 0; i < shown; i++)
        {
            var member = group.Members[i];
            ui.DrawTextCenteredY(member.Online ? member.Name : $"{member.Name} (offline)", left,
                GroupLayout.MemberY(canvas, i), ui.CountScale, member.Online ? Rgba.White : TextDim);
        }
        if (shown < group.Members.Count)
            ui.DrawTextCenteredY($"+{group.Members.Count - shown} more", left, GroupLayout.MemberY(canvas, shown),
                ui.CountScale, TextDim);
        ui.DrawButton(GroupLayout.LeaveButton(canvas), "LEAVE GROUP", true, DangerRed);
    }
}
