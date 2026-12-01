using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.SpellBuilder;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The spell workbench the spell table opens: the rune shelves (a known rune a tinted tile, an undiscovered
/// one a "?"), the spell circle of the active stage with its sockets (element in the middle, form above,
/// on-hit below, modifiers at the sides, reagents on the outer ring), the stage chips once the spell nests,
/// the held reagents, and on the side the staff's slots, the spell read out as a sentence, its numbers, what
/// a bind will spend and the CLEAR and BIND buttons; a dragged rune or reagent rides the pointer and its
/// sockets light up. Every rectangle comes from <see cref="SpellBuilderLayout"/>, which the pointer handling
/// reads too. The strings are cached on the view's <see cref="SpellBuilderView.Version"/>, the staff and its
/// bound slot, so a steady frame formats nothing. Draws through the <see cref="UIRenderer"/> primitives.
/// Render thread only.
/// </summary>
internal sealed class SpellBuilderRenderer
{
    private const float LineHeight = 24f;
    private const float LabelCap = 10f;
    private const int RingSegments = 48;

    private static readonly Rgba RingColor = Rgba.Gray(0.6f, 0.35f);
    private static readonly Rgba EmptySocketColor = Rgba.Gray(0.16f, 0.95f);

    // "1".."StaffMaxSlots", built once: the slot buttons never format a label.
    private static readonly string[] SlotLabels = BuildSlotLabels(SpellConfig.StaffMaxSlots);

    private readonly UIRenderer _ui;
    private readonly List<string> _wrapScratch = [];

    // The strings of the last (view version, staff, bound slot) drawn.
    private int _textVersion = -1;
    private StaffItem? _textStaff;
    private StaffComponent _textComponent;
    private string[] _description = [];
    private string _verdictText = "";
    private string _costText = "";
    private string _factorText = "";
    private string _reachText = "";
    private string[] _spend = [];
    private Dictionary<ushort, int> _owed = new();

    // What each rune does, wrapped to the side once per rune
    private readonly Dictionary<SpellPart, string[]> _hints = new();

    internal SpellBuilderRenderer(UIRenderer ui)
    {
        _ui = ui;
    }

    /// <summary>
    /// The whole panel for <paramref name="view"/>'s spell and the staff <paramref name="inventory"/> holds,
    /// or, without a staff in hand, the panel with <see cref="SpellBuilderText.HoldStaffHint"/>.
    /// </summary>
    internal void DrawSpellBuilder(Inventory inventory, SpellBuilderView view, float time)
    {
        var canvas = _ui.ScreenSize;
        var panel = SpellBuilderLayout.PanelRect(canvas);
        _ui.DrawPanelFrame(panel);
        _ui.Bevel.Title(SpellBuilderText.Title, SpellBuilderLayout.TitleOrigin(canvas), HeaderIcons.SpellWorkbench);
        using var _ = _ui.UseFont(UiFont.Body);

        if (!HeldStaff.TryGet(inventory, out var staff, out var stack))
        {
            _ui.DrawTextMiddle(SpellBuilderText.HoldStaffHint, panel.Center, _ui.CountScale, TextDim);
            return;
        }

        var component = stack.Get<StaffComponent>();
        var stats = view.StatsFor(staff);
        RefreshTexts(view, staff, component, stats);
        var canPay = view.Creative || ReagentCost.CanPay(inventory, _owed);
        var small = _ui.CapHeightScale(LabelCap);
        view.Drag.TryGetLifted(out var dragged);

        DrawShelves(view, staff, small, canvas);
        DrawCircle(view, staff, dragged, small, canvas, time);
        DrawStageChips(view, canvas);
        DrawReagents(view, staff, dragged, canvas, time);
        DrawSide(view, staff, component, stats, canPay, canvas);
        if (dragged == null && _ui.Pointer is { } hover && view.PartAt(view.HitAt(hover, canvas, staff)) is { } hovered)
            DrawHint(hovered, canvas);

        if (dragged != null && _ui.Pointer is { } pointer)
            DrawRune(dragged, pointer, SpellBuilderLayout.RuneSocket, small, time, overlay: true);
    }

    private void DrawShelves(SpellBuilderView view, StaffItem staff, float small, Vector2 canvas)
    {
        var circle = _ui.Quests.CircleTexture;
        for (var shelf = 0; shelf < SpellBuilderCatalog.Shelves.Length; shelf++)
        {
            var kind = SpellBuilderCatalog.Shelves[shelf];
            using (_ui.UseFont(UiFont.Display))
                _ui.DrawText(SpellBuilderText.ShelfHeaders[shelf], SpellBuilderLayout.ShelfHeaderOrigin(shelf, canvas),
                    _ui.CountScale, AccentAmber);

            // The known parts, then what is still to be discovered in the codex as blanks, from the shelf's scroll on
            var parts = view.Shelf(kind);
            var tiles = view.ShelfTiles(shelf);
            var firstRow = view.ShelfFirstRow(shelf);
            var first = SpellBuilderLayout.FirstShelfTile(firstRow);
            for (var index = 0; index < SpellBuilderLayout.TilesPerShelf && first + index < tiles; index++)
            {
                var rect = SpellBuilderLayout.ShelfTileRect(shelf, index, canvas);
                if (first + index >= parts.Count)
                {
                    _ui.Bevel.Tile(rect);
                    _ui.DrawTextMiddle("?", rect.Center, small, TextDim);
                    continue;
                }
                var part = parts[first + index];
                var used = view.Active.Contains(part);
                var allowed = part.IsAllowedBy(staff.AllowedTags);
                _ui.Bevel.Tile(rect, used ? ColorOf(part) : null, _ui.IsHovered(rect.Center, rect.Size));
                _ui.DrawTexture(SpellBuilderLayout.TileDotCenter(rect), new Vector2(SpellBuilderLayout.TileDot), circle,
                    allowed ? ColorOf(part) : TextDim);
                var name = _ui.FitLine(part.DisplayName, small, SpellBuilderLayout.TileNameWidth(rect));
                _ui.DrawTextCenteredY(name.Text, SpellBuilderLayout.TileNameLeft(rect), rect.Center.Y, name.Scale,
                    !allowed ? DangerRed : used ? Rgba.White : TextDim);
            }

            // A shelf with more rows than it shows wears a scrollbar (and nothing otherwise)
            var rows = (tiles + SpellBuilderLayout.TilesPerRow - 1) / SpellBuilderLayout.TilesPerRow;
            _ui.Bevel.Scroll(SpellBuilderLayout.ShelfBody(shelf, canvas), SpellBuilderLayout.ShelfTrack(shelf, canvas),
                rows * SpellBuilderLayout.ShelfRowHeight, SpellBuilderLayout.ShelfRows * SpellBuilderLayout.ShelfRowHeight,
                firstRow * SpellBuilderLayout.ShelfRowHeight, Bevels.Panel.FillTop);
        }
    }

    private void DrawCircle(SpellBuilderView view, StaffItem staff, SpellPart? dragged, float small, Vector2 canvas,
        float time)
    {
        var center = SpellBuilderLayout.CircleCenter(canvas);
        var stage = view.Active;
        var glow = stage.Element != null ? UIRenderer.Faded(ColorOf(stage.Element), 0.8f) : RingColor;
        DrawRing(center, SpellBuilderLayout.OuterRadius, glow);
        DrawRing(center, SpellBuilderLayout.InnerRadius, RingColor);
        foreach (var kind in Enum.GetValues<SpellSocketKind>())
        {
            if (kind is SpellSocketKind.Element or SpellSocketKind.Reagent) continue;
            for (var index = 0; index < SpellBuilderLayout.SocketCount(kind, staff.ReagentSockets); index++)
                _ui.Quests.DrawLine(center, SpellBuilderLayout.SocketCenter(kind, index, staff.ReagentSockets, canvas), 2f, RingColor);
        }

        var circle = _ui.Quests.CircleTexture;
        var target = dragged != null ? SpellBuilderStage.SocketOf(dragged.Kind) : (SpellSocketKind?)null;
        foreach (var kind in Enum.GetValues<SpellSocketKind>())
        {
            var size = SpellBuilderLayout.SocketSize(kind);
            for (var index = 0; index < SpellBuilderLayout.SocketCount(kind, staff.ReagentSockets); index++)
            {
                var at = SpellBuilderLayout.SocketCenter(kind, index, staff.ReagentSockets, canvas);
                var part = stage.At(kind, index);
                // Where the dragged rune can go, and the socket under the pointer
                if (kind == target)
                    _ui.DrawTexture(at, new Vector2(size + 10f), circle, AccentAmber);
                else if (_ui.Pointer is { } p && Vector2.Distance(p, at) <= size * 0.5f)
                    _ui.DrawTexture(at, new Vector2(size + 6f), circle, SelectedBorderColor);

                if (part == null || ReferenceEquals(part, dragged))
                    _ui.DrawTexture(at, new Vector2(size), circle, EmptySocketColor);
                else
                    DrawRune(part, at, size, small, time, overlay: false);
            }
        }

        // The item icons wrote depth; every caption goes over them
        _ui.ClearDepthForOverlay();
        foreach (var kind in Enum.GetValues<SpellSocketKind>())
        {
            for (var index = 0; index < SpellBuilderLayout.SocketCount(kind, staff.ReagentSockets); index++)
            {
                var at = SpellBuilderLayout.SocketCenter(kind, index, staff.ReagentSockets, canvas);
                var part = stage.At(kind, index);
                if (part == null || ReferenceEquals(part, dragged))
                    _ui.DrawTextMiddle(SpellBuilderText.EmptySocket[(int)kind], at, small, TextDim);
                else if (kind != SpellSocketKind.Reagent)
                    _ui.DrawTextMiddle(part.DisplayName, at, small, Rgba.White);
            }
        }
    }

    // One rune as a tinted disc (a reagent as its item), with its name when it rides the pointer
    private void DrawRune(SpellPart part, Vector2 at, float size, float small, float time, bool overlay)
    {
        if (overlay) _ui.ClearDepthForOverlay();
        if (part.Kind == SpellPartKind.Reagent)
        {
            if (!overlay) _ui.DrawTexture(at, new Vector2(size), _ui.Quests.CircleTexture, EmptySocketColor);
            _ui.DrawIdIcon(at, size - 14f, part.ItemId, 0f, time);
            return;
        }
        _ui.DrawTexture(at, new Vector2(size), _ui.Quests.CircleTexture, UIRenderer.Faded(ColorOf(part), 0.6f));
        if (overlay) _ui.DrawTextMiddle(part.DisplayName, at, small, Rgba.White);
    }

    private void DrawRing(Vector2 center, float radius, Rgba color)
    {
        var previous = center + new Vector2(radius, 0f);
        for (var i = 1; i <= RingSegments; i++)
        {
            var angle = MathF.Tau * i / RingSegments;
            var next = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            _ui.Quests.DrawLine(previous, next, 2f, color);
            previous = next;
        }
    }

    private void DrawStageChips(SpellBuilderView view, Vector2 canvas)
    {
        var count = view.Stages.Count;
        if (count <= 1) return;
        for (var i = 0; i < count; i++)
        {
            var rect = SpellBuilderLayout.StageChipRect(i, count, canvas);
            _ui.Bevel.Toggle(rect, SpellBuilderText.StageNames[Math.Min(i, SpellBuilderText.StageNames.Length - 1)],
                i == view.Stage, AccentAmber);
        }
    }

    private void DrawReagents(SpellBuilderView view, StaffItem staff, SpellPart? dragged, Vector2 canvas, float time)
    {
        var reagents = view.Reagents;
        var label = staff.ReagentSockets == 0 ? SpellBuilderText.NoSockets
            : reagents.Count == 0 ? SpellBuilderText.NoReagents
            : SpellBuilderText.ReagentsLabel;
        _ui.DrawText(label, SpellBuilderLayout.ReagentsLabelOrigin(canvas), _ui.CountScale,
            ReferenceEquals(label, SpellBuilderText.ReagentsLabel) ? AccentAmber : TextDim);
        if (staff.ReagentSockets == 0) return;

        var hovered = -1;
        for (var i = 0; i < Math.Min(reagents.Count, SpellBuilderLayout.MaxReagentTiles); i++)
        {
            var rect = SpellBuilderLayout.ReagentTileRect(i, canvas);
            var over = _ui.IsHovered(rect.Center, rect.Size);
            if (over) hovered = i;
            _ui.Bevel.Tile(rect, view.Active.Contains(reagents[i]) ? ReadyGreen : null, over);
            if (!ReferenceEquals(reagents[i], dragged))
                _ui.DrawIdIcon(rect.Center, rect.Size.X - 14f, reagents[i].ItemId, 0f, time);
        }
        if (hovered < 0) return;
        _ui.ClearDepthForOverlay();
        var last = SpellBuilderLayout.ReagentTileRect(SpellBuilderLayout.MaxReagentTiles - 1, canvas);
        _ui.DrawTextCenteredY(reagents[hovered].DisplayName, last.Right + 12f, last.Center.Y, _ui.CountScale, Rgba.White);
    }

    private void DrawSide(SpellBuilderView view, StaffItem staff, in StaffComponent component, in SpellStats stats,
        bool canPay, Vector2 canvas)
    {
        var count = Math.Min(staff.Slots, SlotLabels.Length);
        for (var slot = 0; slot < count; slot++)
        {
            var rect = SpellBuilderLayout.SlotRect(slot, count, canvas);
            var chosen = slot == view.Slot;
            var bound = component.IsBound(slot);
            _ui.Bevel.Toggle(rect, SlotLabels[slot], chosen, bound ? AccentAmber : SlotBorderColor);
        }

        var origin = SpellBuilderLayout.DescriptionOrigin(canvas);
        for (var i = 0; i < Math.Min(_description.Length, SpellBuilderLayout.DescriptionLines); i++)
            _ui.DrawText(_description[i], origin + new Vector2(0f, i * LineHeight), _ui.CountScale, Rgba.White);

        var numbers = SpellBuilderLayout.StatsOrigin(canvas);
        _ui.DrawText(_costText, numbers, _ui.CountScale, Rgba.White);
        _ui.DrawText(_factorText, numbers + new Vector2(0f, LineHeight), _ui.CountScale, TextDim);
        _ui.DrawText(_reachText, numbers + new Vector2(0f, LineHeight * 2f), _ui.CountScale, TextDim);
        _ui.DrawText(_verdictText, numbers + new Vector2(0f, LineHeight * 3.4f), _ui.CountScale,
            stats.IsValid ? ReadyGreen : DangerRed);
        for (var i = 0; i < Math.Min(_spend.Length, 3); i++)
            _ui.DrawText(_spend[i], numbers + new Vector2(0f, LineHeight * (4.4f + i)), _ui.CountScale,
                canPay ? TextDim : DangerRed);

        _ui.DrawButton(SpellBuilderLayout.ClearRect(canvas), "CLEAR", component.IsBound(view.Slot), DangerRed);
        _ui.DrawButton(SpellBuilderLayout.BindRect(canvas), "BIND", stats.IsValid && canPay, ReadyGreen);
    }

    // What the rune under the pointer does, over the buttons
    private void DrawHint(SpellPart part, Vector2 canvas)
    {
        if (!_hints.TryGetValue(part, out var lines))
            _hints[part] = lines = Wrapped(SpellBuilderText.Explain(part));
        var origin = SpellBuilderLayout.HintOrigin(canvas);
        for (var i = 0; i < Math.Min(lines.Length, SpellBuilderLayout.HintLines); i++)
            _ui.DrawText(lines[i], origin + new Vector2(0f, i * LineHeight), _ui.CountScale, AccentAmber);
    }

    private string[] Wrapped(string text)
    {
        _wrapScratch.Clear();
        TextWrap.Wrap(text, SpellBuilderLayout.SideWidth, span => _ui.MeasureTextWidth(span.ToString(), _ui.CountScale),
            _wrapScratch);
        return _wrapScratch.ToArray();
    }

    private void RefreshTexts(SpellBuilderView view, StaffItem staff, in StaffComponent component, in SpellStats stats)
    {
        if (_textVersion == view.Version && ReferenceEquals(_textStaff, staff) && _textComponent.Equals(component)) return;
        _textVersion = view.Version;
        _textStaff = staff;
        _textComponent = component;

        var design = view.Design();
        _description = Wrapped(SpellBuilderText.Describe(design));

        _verdictText = SpellBuilderText.Verdict(stats.Verdict);
        _costText = string.Create(CultureInfo.InvariantCulture,
            $"Mana {(int)MathF.Round(stats.Cost)}{(stats.Channeled ? "/s" : "")}   Fizzle {(int)MathF.Round(stats.FizzleChance * 100f)}%");
        // The numbers of the stage on the circle; the cost and the fizzle chance are the whole spell's
        var stage = design.Stages[Math.Min(view.Stage, design.Stages.Count - 1)].Compile();
        _factorText = string.Create(CultureInfo.InvariantCulture,
            $"Dmg x{stage.DamageFactor:0.0#}   Rng x{stage.RangeFactor:0.0#}");
        _reachText = string.Create(CultureInfo.InvariantCulture,
            $"Rad x{stage.RadiusFactor:0.0#}   Spd x{stage.SpeedFactor:0.0#}");

        var bound = component.IsBound(view.Slot)
                    && SpellDesign.TryParse(component.PartsAt(view.Slot), out var current, out _) ? current : null;
        _owed = ReagentCost.Owed(design, bound);
        _spend = _owed.Count == 0 ? [] : Wrapped(SpellBuilderText.Items("Bind spends", _owed));
    }

    private static Rgba ColorOf(SpellPart part)
    {
        switch (part.Kind)
        {
            case SpellPartKind.Element:
                var color = SpellSparks.ColorOf(part);
                return Rgba.FromFloat(color.X, color.Y, color.Z);
            case SpellPartKind.Shape: return AccentAmber;
            case SpellPartKind.Trigger: return LinkBlue;
            case SpellPartKind.Modifier: return ReadyGreen;
            default: return Rgba.White;
        }
    }

    private static string[] BuildSlotLabels(int count)
    {
        var labels = new string[count];
        for (var i = 0; i < count; i++)
            labels[i] = (i + 1).ToString(CultureInfo.InvariantCulture);
        return labels;
    }
}
