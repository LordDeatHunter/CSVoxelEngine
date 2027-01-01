using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.UI.Look;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Quests;

/// <summary>
/// Where the quest book puts everything, shared by its renderer and its input: the grid-to-canvas mapping
/// (the pan is the grid point at the canvas center, one grid step is <see cref="QuestConfig.GridSpacing"/>
/// canvas units at zoom 1), zooming about the pointer, panning by a pointer's travel and how far, framing a page and centering a
/// quest between the page list and the details panel, the node and link hit tests of a page, the page list, the tracked
/// quest under it, the details panel and the toast card. GL-free.
/// </summary>
internal static class QuestBookLayout
{
    private const float Margin = 24f;
    // The details panel's: its frame and bosses reach into it
    private const float PanelMargin = SkinSheet.FrameOutset + SkinSheet.FrameRoom;

    /// <summary>The canvas point a grid position is drawn at.</summary>
    public static Vector2 ToCanvas(Vector2 grid, QuestPageView camera, Vector2 canvas) =>
        canvas * 0.5f + (grid - new Vector2(camera.PanX, camera.PanY)) * (QuestConfig.GridSpacing * camera.Zoom);

    /// <summary>The grid position under a canvas point.</summary>
    public static Vector2 ToGrid(Vector2 point, QuestPageView camera, Vector2 canvas) =>
        new Vector2(camera.PanX, camera.PanY) + (point - canvas * 0.5f) / (QuestConfig.GridSpacing * camera.Zoom);

    /// <summary>The pan that moves the book by a pointer's travel from <paramref name="pan"/> (the content follows the pointer).</summary>
    public static Vector2 PannedBy(Vector2 pan, Vector2 travel, float zoom) =>
        pan - travel / (QuestConfig.GridSpacing * zoom);

    /// <summary>Multiplies the zoom by <paramref name="factor"/> (clamped to the zoom range) about
    /// <paramref name="point"/>: the grid position under the pointer stays under it.</summary>
    public static void ZoomAbout(QuestPageView camera, Vector2 point, Vector2 canvas, float factor)
    {
        var anchor = ToGrid(point, camera, canvas);
        camera.Zoom = Math.Clamp(camera.Zoom * factor, QuestConfig.MinZoom, QuestConfig.MaxZoom);
        var pan = anchor - (point - canvas * 0.5f) / (QuestConfig.GridSpacing * camera.Zoom);
        camera.PanX = pan.X;
        camera.PanY = pan.Y;
    }

    /// <summary>A view that shows every one of <paramref name="points"/> (grid positions) inside <paramref name="room"/>,
    /// the part of the canvas nothing covers, no closer than <paramref name="maxZoom"/>; the default view without any.</summary>
    public static QuestPageView Framed(IReadOnlyCollection<Vector2> points, UiRect room, Vector2 canvas, float maxZoom)
    {
        if (points.Count == 0) return new QuestPageView();
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var point in points)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        // A step of air around the outermost nodes
        var span = (max - min + new Vector2(2f)) * QuestConfig.GridSpacing;
        var view = new QuestPageView
        {
            Zoom = Math.Clamp(MathF.Min(room.Size.X / span.X, room.Size.Y / span.Y), QuestConfig.MinZoom, maxZoom),
        };
        CenterOn(view, (min + max) * 0.5f, room.Center, canvas);
        return view;
    }

    /// <summary>Pans so <paramref name="grid"/> is drawn at the canvas point <paramref name="at"/>, keeping the zoom.</summary>
    public static void CenterOn(QuestPageView camera, Vector2 grid, Vector2 at, Vector2 canvas)
    {
        var pan = grid - (at - canvas * 0.5f) / (QuestConfig.GridSpacing * camera.Zoom);
        camera.PanX = pan.X;
        camera.PanY = pan.Y;
    }

    /// <summary>The box round what page <paramref name="page"/> shows, in grid steps: its shown quests out to their nodes'
    /// rims, or its labels while it shows no quest yet.</summary>
    public static (Vector2 Min, Vector2 Max) PageBox(QuestLog log, int page)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var quest in log.Book.Quests)
        {
            if (quest.PlaceOn(page) is not { } place || !log.IsVisible(quest)) continue;
            var rim = new Vector2(QuestConfig.NodeSize * NodeScale(quest) * 0.5f / QuestConfig.GridSpacing);
            min = Vector2.Min(min, place - rim);
            max = Vector2.Max(max, place + rim);
        }
        if (min.X <= max.X) return (min, max);
        foreach (var label in log.Book.Labels)
        {
            if (label.Page != page) continue;
            min = Vector2.Min(min, label.Position);
            max = Vector2.Max(max, label.Position);
        }
        return min.X <= max.X ? (min, max) : default;
    }

    /// <summary>Pulls the pan back to where <paramref name="box"/> (<see cref="PageBox"/>) just touches the edge of the canvas
    /// it was moved past. The whole canvas counts: the graph shows round the page list and the lines of text.</summary>
    public static void KeepInSight(QuestPageView camera, (Vector2 Min, Vector2 Max) box, Vector2 canvas)
    {
        // A minimized window has no canvas, and says nothing about the view
        if (canvas.X <= 0f || canvas.Y <= 0f) return;
        var reach = canvas * 0.5f / (QuestConfig.GridSpacing * camera.Zoom);
        var pan = Vector2.Clamp(new Vector2(camera.PanX, camera.PanY), box.Min - reach, box.Max + reach);
        camera.PanX = pan.X;
        camera.PanY = pan.Y;
    }

    /// <summary>How much larger than an ordinary node <paramref name="quest"/>'s is drawn: a gateway stands out.</summary>
    public static float NodeScale(QuestType quest) => quest.IsGateway ? QuestConfig.GatewayScale : 1f;

    /// <summary>The diameter of <paramref name="quest"/>'s node at the camera's zoom.</summary>
    public static float NodeSize(QuestPageView camera, QuestType quest) => QuestConfig.NodeSize * NodeScale(quest) * camera.Zoom;

    /// <summary>The visible quest whose node on page <paramref name="page"/> is under <paramref name="point"/>, or null.</summary>
    public static QuestType? NodeAt(QuestLog log, int page, QuestPageView camera, Vector2 canvas, Vector2 point) =>
        NodeAt(log.Book.Quests, page, log.IsVisible, camera, canvas, point);

    /// <summary>The quest of <paramref name="quests"/> that <paramref name="visible"/> accepts whose node on page
    /// <paramref name="page"/> is under <paramref name="point"/>, or null; the DevStudio quest editor hit-tests every
    /// quest through it.</summary>
    public static QuestType? NodeAt(IReadOnlyList<QuestType> quests, int page, Func<QuestType, bool> visible,
        QuestPageView camera, Vector2 canvas, Vector2 point)
    {
        foreach (var quest in quests)
        {
            if (quest.PlaceOn(page) is not { } place || !visible(quest)) continue;
            var radius = NodeSize(camera, quest) * 0.5f;
            if (Vector2.DistanceSquared(ToCanvas(place, camera, canvas), point) <= radius * radius)
                return quest;
        }
        return null;
    }

    /// <summary>The parent link (child, parent) on page <paramref name="page"/> whose drawn line passes within
    /// <paramref name="tolerance"/> canvas units of <paramref name="point"/>, between both quests
    /// <paramref name="visible"/> accepts, or null. Only the stretch of the line outside the two nodes counts, so a press on a node is never a press on its links.</summary>
    public static (QuestType Child, QuestType Parent)? LinkAt(IReadOnlyList<QuestType> quests, int page,
        Func<QuestType, bool> visible, QuestPageView camera, Vector2 canvas, Vector2 point, float tolerance)
    {
        foreach (var child in quests)
        {
            if (child.PlaceOn(page) is not { } childPlace || !visible(child)) continue;
            var to = ToCanvas(childPlace, camera, canvas);
            foreach (var p in child.Parents)
            {
                var parent = quests[p];
                if (parent.PlaceOn(page) is not { } parentPlace || !visible(parent)) continue;
                var from = ToCanvas(parentPlace, camera, canvas);
                if (Vector2.Distance(point, from) <= NodeSize(camera, parent) * 0.5f
                    || Vector2.Distance(point, to) <= NodeSize(camera, child) * 0.5f) continue;
                var segment = to - from;
                var length = segment.LengthSquared();
                if (length <= 0f) continue;
                var t = Math.Clamp(Vector2.Dot(point - from, segment) / length, 0f, 1f);
                if (Vector2.Distance(point, from + segment * t) <= tolerance) return (child, parent);
            }
        }
        return null;
    }

    /// <summary>The page list down the left edge, under the title line.</summary>
    public static QuestPageList Pages(int count) => new(new Vector2(Margin, Header.Y + 34f), QuestConfig.PageListWidth, count);

    /// <summary>The equipped quest's row under the page list; a click on it goes to the quest.</summary>
    public static UiRect Tracked(int pageCount)
    {
        var list = Pages(pageCount).Bounds;
        return UiRect.FromTopLeft(new Vector2(list.Left, list.Bottom + 14f), new Vector2(list.Size.X, 52f));
    }

    /// <summary>The GROUP button, under the page list and the tracked quest's row (empty or not), so it never stands over
    /// a page's title.</summary>
    public static UiRect GroupButton(int pageCount)
    {
        var tracked = Tracked(pageCount);
        return UiRect.FromTopLeft(new Vector2(tracked.Left, tracked.Bottom + 14f), new Vector2(tracked.Size.X, 40f));
    }

    /// <summary>The part of the canvas a page is framed in: right of the page list, between the title and the hint
    /// lines.</summary>
    public static UiRect GraphRoom(Vector2 canvas, int pageCount)
    {
        var left = Pages(pageCount).Bounds.Right + Margin;
        var top = Header.Y + 34f;
        return UiRect.FromTopLeft(new Vector2(left, top), new Vector2(canvas.X - Margin - left, canvas.Y - Margin * 2f - 16f - top));
    }

    /// <summary>Where a quest the book goes to lands: halfway between the page list and the details panel.</summary>
    public static Vector2 Focus(Vector2 canvas, int pageCount) =>
        new((Pages(pageCount).Bounds.Right + Details(canvas).Left) * 0.5f, canvas.Y * 0.5f);

    /// <summary>The parents a locked quest still waits for, in the order its details panel lists them.</summary>
    public static IEnumerable<QuestType> OpenParents(QuestLog log, QuestType quest)
    {
        foreach (var index in quest.Parents)
            if (!log.IsComplete(log.Book.Quests[index]))
                yield return log.Book.Quests[index];
    }

    /// <summary>Row <paramref name="index"/> of the "Finish first" list in a locked quest's details panel; a click on a
    /// parent the book shows goes to it.</summary>
    public static UiRect OpenParentRow(Vector2 canvas, int index)
    {
        var panel = Details(canvas);
        return new UiRect(new Vector2(panel.Center.X, panel.Top + 126f + index * OpenParentRowHeight),
            new Vector2(panel.Size.X - 28f, OpenParentRowHeight));
    }

    private const float OpenParentRowHeight = 34f;

    /// <summary>The quest-complete card at rest: in the bottom-right corner, or, <paramref name="besideDetails"/>, left of
    /// the details panel and above the hint line, so it covers neither the panel's button nor the hint.</summary>
    public static UiRect ToastCard(Vector2 canvas, bool besideDetails)
    {
        var size = new Vector2(QuestConfig.ToastWidth, QuestConfig.ToastHeight);
        var corner = besideDetails
            ? new Vector2(Details(canvas).Left - PanelMargin, canvas.Y - Margin * 2f - 16f)
            : canvas - new Vector2(QuestConfig.ToastMarginRight, QuestConfig.ToastMarginBottom);
        return new UiRect(corner - size * 0.5f, size);
    }

    /// <summary>The details panel along the right edge.</summary>
    public static UiRect Details(Vector2 canvas)
    {
        var width = MathF.Min(QuestConfig.DetailsWidth, canvas.X * 0.45f);
        var height = canvas.Y - PanelMargin * 2f;
        return new UiRect(new Vector2(canvas.X - PanelMargin - width * 0.5f, canvas.Y * 0.5f), new Vector2(width, height));
    }

    /// <summary>The EQUIP / UNEQUIP button at the foot of the details panel.</summary>
    public static UiRect EquipButton(Vector2 canvas)
    {
        var panel = Details(canvas);
        var size = new Vector2(panel.Size.X - 36f, 40f);
        return new UiRect(new Vector2(panel.Center.X, panel.Bottom - 18f - size.Y * 0.5f), size);
    }

    /// <summary>The title line's left edge and center height, top-left of the canvas.</summary>
    public static Vector2 Header => new(Margin, Margin + 14f);

    /// <summary>The controls hint line's left edge and center height, bottom-left of the canvas.</summary>
    public static Vector2 Hint(Vector2 canvas) => new(Margin, canvas.Y - Margin - 8f);
}
