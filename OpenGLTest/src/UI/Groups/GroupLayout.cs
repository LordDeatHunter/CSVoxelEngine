using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Groups;

/// <summary>
/// Where the group button and card go on the quest book and the map screen, shared by the renderer and the input so what
/// is drawn is what is clicked: the GROUP button, which each screen places where nothing of its own is (the map's at the
/// top center, <see cref="Button"/>; the book's under its page list), and the card centered on the canvas with its controls (CREATE GROUP, the code field and JOIN out of a group; the code, the members and LEAVE GROUP in
/// one; CLOSE always). GL-free.
/// </summary>
public static class GroupLayout
{
    private const float Margin = 24f;
    private const float Pad = 40f;
    private const float ControlHeight = 44f;
    private const float FieldWidth = 420f;
    private const float Gap = 12f;

    /// <summary>The height of one member row.</summary>
    public const float MemberRowHeight = 26f;

    /// <summary>The top of the member list, below the code.</summary>
    private const float MembersTop = 170f;

    /// <summary>The map screen's GROUP button, top center of the canvas.</summary>
    public static UiRect Button(Vector2 canvas) =>
        new(new Vector2(canvas.X * 0.5f, Margin + 20f), new Vector2(160f, 40f));

    /// <summary>The card, centered under the button.</summary>
    public static UiRect Card(Vector2 canvas) => new(canvas * 0.5f, new Vector2(760f, 440f));

    /// <summary>The center height of a line of text <paramref name="offset"/> below the card's top.</summary>
    public static float Line(Vector2 canvas, float offset) => Card(canvas).Top + offset;

    // A full-width control centered <paramref name="offset"/> below the card's top
    private static UiRect Wide(Vector2 canvas, float offset)
    {
        var card = Card(canvas);
        return new UiRect(new Vector2(card.Center.X, card.Top + offset), new Vector2(card.Size.X - Pad * 2f, ControlHeight));
    }

    /// <summary>CREATE GROUP, out of a group.</summary>
    public static UiRect CreateButton(Vector2 canvas) => Wide(canvas, 140f);

    /// <summary>The invite-code field, out of a group.</summary>
    public static UiRect CodeField(Vector2 canvas)
    {
        var card = Card(canvas);
        return new UiRect(new Vector2(card.Left + Pad + FieldWidth * 0.5f, card.Top + 250f), new Vector2(FieldWidth, ControlHeight));
    }

    /// <summary>JOIN, right of the code field.</summary>
    public static UiRect JoinButton(Vector2 canvas)
    {
        var card = Card(canvas);
        var field = CodeField(canvas);
        var width = card.Size.X - Pad * 2f - FieldWidth - Gap;
        return new UiRect(new Vector2(field.Right + Gap + width * 0.5f, field.Center.Y), new Vector2(width, ControlHeight));
    }

    /// <summary>LEAVE GROUP, in a group.</summary>
    public static UiRect LeaveButton(Vector2 canvas) => Wide(canvas, Card(canvas).Size.Y - 90f);

    /// <summary>CLOSE, at the foot of the card.</summary>
    public static UiRect CloseButton(Vector2 canvas) => Wide(canvas, Card(canvas).Size.Y - 34f);

    /// <summary>The center height of the notice line, above LEAVE GROUP.</summary>
    public static float NoticeY(Vector2 canvas) => Line(canvas, 310f);

    /// <summary>The center height of member row <paramref name="row"/>.</summary>
    public static float MemberY(Vector2 canvas, int row) => Line(canvas, MembersTop + MemberRowHeight * (row + 0.5f));

    /// <summary>How many member rows fit between the code and the notice (one more member than that shows as "+N more").</summary>
    public static int MemberRows => (int)MathF.Floor((295f - MembersTop) / MemberRowHeight);

    /// <summary>The left edge of the member names.</summary>
    public static float MemberLeft(Vector2 canvas) => Card(canvas).Left + Pad;

    /// <summary>Whether a press at <paramref name="point"/> belongs to the group controls (the button, or the open card),
    /// so the screen under them neither pans nor picks.</summary>
    public static bool Claims(Vector2 point, Vector2 canvas, UiRect button, bool cardOpen) =>
        button.Contains(point) || (cardOpen && Card(canvas).Contains(point));
}
