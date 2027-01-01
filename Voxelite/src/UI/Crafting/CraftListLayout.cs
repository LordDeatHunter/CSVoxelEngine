using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Crafting;

/// <summary>What a stretch of the crafting list holds.</summary>
public enum CraftSlotKind
{
    ReadyHeader,
    MissingHeader,
    Row,

    /// <summary>What an opened row shows under itself.</summary>
    Ways,
}

/// <summary>One stretch of the crafting list, from the list's top: a heading, a row or an opened row's ways.
/// <paramref name="Row"/> indexes the rows, -1 for a heading.</summary>
public readonly record struct CraftSlot(CraftSlotKind Kind, int Row, float Top, float Height);

/// <summary>
/// GL-free geometry of the whole crafting list in canvas units: the CAN MAKE NOW rows, then the MISSING PARTS ones, each
/// under its heading, with the opened row's ways under it. Built once a frame (<see cref="CraftList.Refresh"/>) and read
/// by the draw and the clicks alike.
/// </summary>
public sealed class CraftListLayout
{
    private const float HeaderHeight = 30f;

    public static readonly CraftListLayout Empty = new([], [], 0f, null);

    public IReadOnlyList<CraftRow> Rows { get; }

    public IReadOnlyList<CraftSlot> Slots { get; }

    public float Height { get; }

    /// <summary>The opened row's ways, or null while none is open.</summary>
    public CraftWaysLayout? Ways { get; }

    private CraftListLayout(IReadOnlyList<CraftRow> rows, IReadOnlyList<CraftSlot> slots, float height, CraftWaysLayout? ways)
    {
        Rows = rows;
        Slots = slots;
        Height = height;
        Ways = ways;
    }

    /// <summary>Stacks <paramref name="rows"/>, the ready ones first, with <paramref name="ways"/> under the row that makes
    /// <paramref name="openId"/>.</summary>
    public static CraftListLayout Build(IReadOnlyList<CraftRow> rows, ushort openId, CraftWaysLayout? ways)
    {
        var slots = new List<CraftSlot>(rows.Count + 3);
        var top = 0f;
        for (var i = 0; i < rows.Count; i++)
        {
            if (i == 0 || rows[i].Ready != rows[i - 1].Ready)
                Add(rows[i].Ready ? CraftSlotKind.ReadyHeader : CraftSlotKind.MissingHeader, -1, HeaderHeight);
            Add(CraftSlotKind.Row, i, CraftRowLayout.Height);
            if (ways != null && rows[i].ResultId == openId) Add(CraftSlotKind.Ways, i, ways.Height);
        }
        return new CraftListLayout(rows, slots, top, ways);

        void Add(CraftSlotKind kind, int row, float height)
        {
            slots.Add(new CraftSlot(kind, row, top, height));
            top += height;
        }
    }

    public float Clamp(float offset, UiRect list) => ScrollList.Clamp(offset, Height, list.Size.Y);

    /// <summary>Where <paramref name="slot"/> is with the list scrolled by <paramref name="offset"/>.</summary>
    public static UiRect RectOf(in CraftSlot slot, float offset, UiRect list) =>
        UiRect.FromTopLeft(new Vector2(list.Left, list.Top + slot.Top - offset), new Vector2(list.Size.X, slot.Height));

    /// <summary>The slot under <paramref name="point"/>, if it is in <paramref name="list"/>.</summary>
    public CraftSlot? SlotAt(Vector2 point, float offset, UiRect list)
    {
        if (!list.Contains(point)) return null;
        var y = point.Y - list.Top + offset;
        foreach (var slot in Slots)
            if (y >= slot.Top && y < slot.Top + slot.Height)
                return slot;
        return null;
    }

    /// <summary>The offset nearest <paramref name="offset"/> that shows row <paramref name="row"/> with its ways; its own
    /// top wins when they do not fit together.</summary>
    public float Reveal(int row, float offset, UiRect list)
    {
        var (top, bottom) = (float.MaxValue, 0f);
        foreach (var slot in Slots)
        {
            if (slot.Row != row) continue;
            top = MathF.Min(top, slot.Top);
            bottom = slot.Top + slot.Height;
        }
        return top == float.MaxValue ? offset
            : Clamp(MathF.Min(top, MathF.Max(offset, bottom - list.Size.Y)), list);
    }
}
