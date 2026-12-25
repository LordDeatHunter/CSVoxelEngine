using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Circle;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The circle screen, opened from a spell table with a staff in hand: the table seen from above
/// (<c>arcana/circle/table.png</c>, at whole canvas units per texel, <see cref="CircleScreenLayout"/>) with the orb
/// pack on the left, the circle being laid out in the middle, the staff's spell slots under it and a page of notes
/// (<see cref="CircleNotes"/>) with BIND and CLEAR on the right. The circle is alive: every orb that counts feeds
/// light down its spoke into the heart, two neighbors that fuse are joined by a glowing arc in the fused aspect's
/// color with its glyph on it, two that cancel sit dulled on either side of a broken arc, orbs of one aspect pulse
/// together, and the ring places the staff cannot open are shuttered. Everything is drawn in whole art texels.
/// </summary>
internal sealed class CircleScreenRenderer : IDisposable
{
    private const string Folder = "assets/textures/arcana/circle/";
    private const float TitlePx = 26f;
    private const float BodyPx = 18f;
    private const float SmallPx = 15f;
    private const int ArcSteps = 44;
    // How much of an arc's either end lies under a ring well
    private const float ArcInset = 0.2f;

    // The spell table's slate and brass and the Codex Arcana's paper and ink (tools/generate-circle-screen-art.py)
    private static readonly Rgba SlateDark = new(34, 36, 49);
    private static readonly Rgba SlateLight = new(115, 122, 146);
    private static readonly Rgba Brass = new(158, 120, 82);
    private static readonly Rgba BrassLight = new(202, 168, 117);
    private static readonly Rgba TealLight = new(141, 190, 180);
    private static readonly Rgba Paper = new(0xE0, 0xD6, 0xBA);
    private static readonly Rgba PaperShade = new(0xC2, 0xBC, 0xAB);
    private static readonly Rgba Ink = new(0x44, 0x29, 0x23);
    private static readonly Rgba Faded = new(0x8A, 0x4E, 0x3A);
    private static readonly Rgba Mark = new(0x90, 0x39, 0xB2);
    private static readonly Rgba Lack = new(0xA8, 0x2E, 0x2A);
    private static readonly Rgba Dull = new(96, 98, 112);
    private static readonly Rgba Broken = new(150, 154, 170);
    private static readonly Rgba LackBright = new(0xE4, 0x4B, 0x3C);
    private static readonly Rgba Dim = new(0, 0, 0, 130);

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint _table;
    // The slot plaques, widest first (CircleScreenLayout.SlotPlaque)
    private readonly uint[] _slots;
    private readonly uint _closed;
    private readonly Dictionary<(string Text, int Width, int Px), string[]> _wrapped = new();
    private readonly List<string> _wrapScratch = [];
    private readonly Dictionary<int, string> _numbers = new();
    private List<CircleNoteLine> _notes = [];
    private (int View, int Study, int Counts, int Tool, bool Creative) _notesFor = (-1, -1, 0, -1, false);
    private bool _bindable;
    private (int Slot, int Study, StaffComponent Spells, StaffCirclesComponent Circles, string Text) _slotLabel = (-1, -1, default, default, "");
    private (object? Key, int Extra, string Text) _tip;
    private float _scale = 1f;
    private Vector2 _canvas;

    internal CircleScreenRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _table = TextureLoader.LoadFromFile(gl, Folder + "table.png");
        _slots =
        [
            TextureLoader.LoadFromFile(gl, Folder + "slot.png"),
            TextureLoader.LoadFromFile(gl, Folder + "slot_medium.png"),
            TextureLoader.LoadFromFile(gl, Folder + "slot_narrow.png"),
        ];
        _closed = TextureLoader.LoadFromFile(gl, Folder + "closed.png");
    }

    /// <summary>Draws the screen for the staff in <paramref name="inventory"/>'s hand.</summary>
    internal void Draw(CircleScreenView view, Inventory inventory, float time)
    {
        if (_ui.Font == null) return;
        _canvas = _ui.ScreenSize;
        _scale = CircleScreenLayout.Scale(_canvas);
        var table = CircleScreenLayout.Table(_canvas);
        _ui.DrawRect(_ui.ScreenCenter, _canvas, Dim);
        _ui.ClearDepthForOverlay();
        DrawCloseTab();
        _ui.DrawTexture(table.Center, table.Size, _table);
        if (!HeldStaff.TryGet(inventory, out var staff, out var stack)) return;

        var limits = staff.Arcana;
        var study = inventory.Arcana;
        var circles = stack.Get<StaffCirclesComponent>();
        var bound = circles.CircleAt(view.Slot);
        // The orbs on the table are out of the pack, unless they are the ones already bound
        var spending = !view.Creative && !view.Circle.Equals(bound);
        RefreshNotes(view, inventory, limits);

        view.Drag.TryGetLifted(out var dragged);
        var lifting = view.Drag.IsLifted;
        DrawPack(view, inventory, study, spending);
        DrawCircle(view, limits, time, lifting ? dragged.From : CirclePlaces.Pack, lifting);
        DrawSlots(view, staff, stack, study);
        _ui.TextShadowed = false;
        DrawNote(view, bound);
        _ui.TextShadowed = true;
        if (lifting && _ui.Pointer is { } pointer)
            DrawOrb(dragged.Orb, pointer, Rgba.White, time);
        else
            DrawTip(view, inventory, study, limits, spending);
    }

    // ---- the pack

    private void DrawPack(CircleScreenView view, Inventory inventory, ArcanaStudy study, bool spending)
    {
        using (_ui.UseFont(UiFont.Display))
            _ui.DrawText("ORBS", CircleScreenLayout.PackHeader(_canvas), Px(BodyPx), BrassLight);
        var pack = view.Pack;
        var baseCount = ArcanaRegistry.Catalog.Base.Count;
        for (var i = 0; i < pack.Count; i++)
        {
            var aspect = pack[i];
            var cell = CircleScreenLayout.PackCellAt(_canvas, i, baseCount);
            if (_ui.IsHovered(cell.Center, cell.Size)) Ring(cell.Center, 17f, 20, BrassLight, 1f);
            if (!view.Creative && BookAspectNotes.Stage(study, aspect) != AspectStage.Learned)
            {
                using var _ = _ui.UseFont(UiFont.Display);
                _ui.DrawTextMiddle("?", cell.Center - new Vector2(0f, _scale), Px(TitlePx), SlateLight.WithAlpha(0.7f));
                continue;
            }
            var count = view.Creative ? 1 : Carried(inventory, view, aspect, spending);
            if (count <= 0)
            {
                // Learned, none carried: only the aspect's mark, faint
                if (_ui.AspectIcons.Of(aspect) is var glyph and not 0)
                    _ui.DrawTexture(cell.Center, new Vector2(16f * _scale), glyph, Rgba.White.WithAlpha(0.4f));
                continue;
            }
            DrawOrb(new ArcanaOrb(aspect), cell.Center, Rgba.White, 0f);
            if (view.Creative) continue;
            using (_ui.UseFont(UiFont.Body))
                _ui.DrawTextMiddle(Number(count), new Vector2(cell.Right - 7f * _scale, cell.Bottom - 7f * _scale), Px(BodyPx), Paper);
        }
    }

    // The orbs of an aspect still in the pack: what is carried, less what lies on the table
    private static int Carried(Inventory inventory, CircleScreenView view, ArcanaAspect aspect, bool spending)
    {
        var count = InventoryOrbLedger.IdOf(OrbItem.Filled(new ArcanaOrb(aspect))) is { } id ? inventory.CountFor(id) : 0;
        if (!spending) return count;
        foreach (var orb in view.Circle.Orbs)
            if (orb.Aspect == aspect && !orb.IsGreater) count--;
        return Math.Max(0, count);
    }

    // ---- the circle

    private void DrawCircle(CircleScreenView view, StaffArcanaLimits? limits, float time, int liftedFrom, bool lifting)
    {
        var center = CircleScreenLayout.CircleCenter(_canvas);
        var radius = CircleScreenLayout.RingRadius(_canvas);
        var circle = view.Circle;
        var compiled = CircleCompiler.TryCompile(circle, out var reading, out _);

        if (compiled)
        {
            DrawReactions(reading, center, radius, time);
            DrawSpokes(reading, center, time);
            var heart = ColorOf(reading.Heart.Aspect);
            Ring(center, 27f, 28, heart.WithAlpha(0.7f), 2f);
            // A run of light turns round the heart
            var turn = (int)(time * 12f) % 28;
            for (var i = 0; i < 4; i++)
                RingDot(center, 27f, 28, turn + i, Pale(heart), 2f);
            if (_bindable) DrawReadyTicks(center, heart, time);
        }

        for (var place = 0; place < ArcanaConfig.RingPlaces; place++)
        {
            var rect = CircleScreenLayout.Place(_canvas, place);
            if (!CircleScreenView.IsOpenPlace(place, limits))
            {
                _ui.DrawTexture(rect.Center, rect.Size, _closed);
                continue;
            }
            DrawWellHover(rect, 23f, lifting);
            if (circle.Ring[place] is not { } orb || (lifting && liftedFrom == place)) continue;
            var state = compiled ? reading.Places[place] : PlaceState.Empty;
            if (compiled && state != PlaceState.Cancelled && IsTwin(reading, orb.Aspect))
                Ring(rect.Center, 20f, 16, ColorOf(orb.Aspect).WithAlpha((int)(time * 3f) % 2 == 0 ? 0.95f : 0.35f), 2f);
            DrawOrb(orb, rect.Center, state == PlaceState.Cancelled || !compiled ? Dull : Rgba.White, time);
        }

        var heartRect = CircleScreenLayout.Heart(_canvas);
        DrawWellHover(heartRect, 25f, lifting);
        if (circle.Heart is { } heartOrb && !(lifting && liftedFrom == CirclePlaces.Heart))
            DrawOrb(heartOrb, heartRect.Center, Rgba.White, time);
    }

    // The arcs between ring neighbors: a fusion glows in the fused color, a cancel is broken and gray
    private void DrawReactions(SpellReading reading, Vector2 center, float radius, float time)
    {
        foreach (var reaction in reading.Reactions)
        {
            var start = (reaction.Second - reaction.First + ArcanaConfig.RingPlaces) % ArcanaConfig.RingPlaces == 1
                ? reaction.First
                : reaction.Second;
            var middle = center + CircleScreenLayout.PlaceDirection(start + 0.5f) * radius;
            if (reaction is { Fuses: true, Result: { } result })
            {
                var color = ColorOf(result);
                var wave = time * 0.8f % 1f;
                for (var step = 0; step <= ArcSteps; step++)
                {
                    if (!OnArc(step, out var along)) continue;
                    var at = center + CircleScreenLayout.PlaceDirection(start + step / (float)ArcSteps) * radius;
                    // Light runs from both orbs toward the middle, where the new aspect forms
                    var toward = 1f - MathF.Abs(2f * along - 1f);
                    var lit = MathF.Abs(toward - wave) < 0.12f;
                    Dot(at, 5f, color.WithAlpha(lit ? 0.55f : 0.25f));
                    Dot(at, 3f, lit ? Pale(color) : color);
                }
                var beat = (int)(time * 4f) % 2;
                _ui.DrawRect(Snap(middle), new Vector2((22f + 2f * beat) * _scale), color);
                _ui.DrawRect(Snap(middle), new Vector2(20f * _scale), SlateDark);
                if (_ui.AspectIcons.Of(result) is var glyph and not 0)
                    _ui.DrawTexture(Snap(middle), new Vector2(16f * _scale), glyph);
                continue;
            }
            for (var step = 0; step <= ArcSteps; step++)
            {
                if (!OnArc(step, out var along) || MathF.Abs(along - 0.5f) < 0.2f || step / 2 % 2 == 1) continue;
                Dot(center + CircleScreenLayout.PlaceDirection(start + step / (float)ArcSteps) * radius, 3f, Broken);
            }
            // The break: a cross where the two met
            for (var i = -2; i <= 2; i++)
            {
                Dot(middle + new Vector2(i, i) * 3f * _scale, 3f, LackBright);
                Dot(middle + new Vector2(i, -i) * 3f * _scale, 3f, LackBright);
            }
        }
    }

    // Whether an arc step is clear of the wells at its ends, and how far along the clear part it is
    private static bool OnArc(int step, out float along)
    {
        var t = step / (float)ArcSteps;
        along = (t - ArcInset) / (1f - 2f * ArcInset);
        return t >= ArcInset && t <= 1f - ArcInset;
    }

    // Every orb that counts feeds the heart: dots along its spoke, one of them a light running inward
    private void DrawSpokes(SpellReading reading, Vector2 center, float time)
    {
        const int dots = 7;
        var running = dots - 1 - (int)(time * 9f) % dots;
        for (var place = 0; place < reading.Places.Count; place++)
        {
            if (reading.Places[place] is not (PlaceState.Active or PlaceState.Fused)) continue;
            if (reading.Circle.Ring[place] is not { } orb) continue;
            var color = ColorOf(FusedInto(reading, place) ?? orb.Aspect);
            var direction = CircleScreenLayout.PlaceDirection(place);
            for (var i = 0; i < dots; i++)
            {
                var at = center + direction * ((28f + i * 4f) * _scale);
                if (i == running)
                {
                    Dot(at, 4f, color.WithAlpha(0.5f));
                    Dot(at, 2f, Pale(color));
                }
                else
                {
                    Dot(at, 2f, color.WithAlpha(0.75f));
                }
            }
        }
    }

    // A circle that would bind turns a ring of lights round its rim
    private void DrawReadyTicks(Vector2 center, Rgba color, float time)
    {
        const int ticks = 48;
        var turn = (int)(time * 6f) % 4;
        for (var i = turn; i < ticks; i += 4)
        {
            var angle = i * MathF.Tau / ticks;
            Dot(center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * (96f * _scale), 2f, color);
        }
    }

    private void DrawWellHover(UiRect rect, float radius, bool lifting)
    {
        if (_ui.IsHovered(rect.Center, rect.Size)) Ring(rect.Center, radius, 28, lifting ? TealLight : BrassLight, 2f);
    }

    private static ArcanaAspect? FusedInto(SpellReading reading, int place)
    {
        foreach (var reaction in reading.Reactions)
            if (reaction.Fuses && (reaction.First == place || reaction.Second == place))
                return reaction.Result;
        return null;
    }

    // Whether more than one orb of the aspect counts in the ring
    private static bool IsTwin(SpellReading reading, ArcanaAspect aspect)
    {
        var seen = 0;
        foreach (var orb in reading.Active)
            if (orb.Aspect == aspect) seen++;
        return seen > 1;
    }

    // ---- the slots

    private void DrawSlots(CircleScreenView view, StaffItem staff, ItemStack stack, ArcanaStudy study)
    {
        var spells = stack.Get<StaffComponent>();
        var circles = stack.Get<StaffCirclesComponent>();
        var plaque = _slots[CircleScreenLayout.SlotPlaque(staff.Slots)];
        for (var slot = 0; slot < staff.Slots; slot++)
        {
            var rect = CircleScreenLayout.Slot(_canvas, slot, staff.Slots);
            var holdsCircles = staff.Arcana?.HasSlot(slot) == true;
            _ui.DrawTexture(rect.Center, rect.Size, plaque, holdsCircles || spells.IsBound(slot) ? Rgba.White : Rgba.Gray(0.55f));
            var well = new Vector2(rect.Center.X, rect.Top + 24f * _scale);
            if (circles.CircleAt(slot) is { Heart: { } heart })
            {
                DrawOrb(heart, well, Rgba.White, 0f);
            }
            else if (spells.IsBound(slot))
            {
                using var _ = _ui.UseFont(UiFont.Body);
                _ui.DrawTextMiddle("rune", well, Px(SmallPx), BrassLight);
            }
            using (_ui.UseFont(UiFont.Display))
                _ui.DrawTextMiddle(Number(slot + 1), new Vector2(rect.Center.X, rect.Bottom - 9f * _scale), Px(BodyPx),
                    slot == view.Slot ? TealLight : BrassLight);
            if (slot == view.Slot)
                _ui.DrawBorder(rect.Center, rect.Size + new Vector2(4f * _scale), 2f * _scale, TealLight);
            else if (_ui.IsHovered(rect.Center, rect.Size))
                _ui.DrawBorder(rect.Center, rect.Size + new Vector2(2f * _scale), _scale, BrassLight);
        }

        if (_slotLabel.Slot != view.Slot || _slotLabel.Study != study.Version || !_slotLabel.Spells.Equals(spells)
            || !_slotLabel.Circles.Equals(circles))
        {
            var holds = StaffSlotText.Of(stack, view.Slot, study);
            var text = circles.CircleAt(view.Slot) == null && spells.IsBound(view.Slot) ? holds + " (a rune spell)"
                : staff.Arcana?.HasSlot(view.Slot) != true && !spells.IsBound(view.Slot) ? "keeps rune spells only"
                : holds;
            _slotLabel = (view.Slot, study.Version, spells, circles, $"Slot {view.Slot + 1}: {text}");
        }
        var label = CircleScreenLayout.SlotLabel(_canvas);
        using (_ui.UseFont(UiFont.Body))
        {
            var line = _ui.FitLine(_slotLabel.Text, Px(BodyPx), label.Size.X);
            _ui.DrawTextMiddle(line.Text, label.Center, line.Scale, Paper);
        }
    }

    // ---- the note

    private void RefreshNotes(CircleScreenView view, Inventory inventory, StaffArcanaLimits? limits)
    {
        // Every orb count the note may name, folded into one number
        var counts = 17;
        foreach (var aspect in view.Pack)
            counts = counts * 31 + (InventoryOrbLedger.IdOf(OrbItem.Filled(new ArcanaOrb(aspect))) is { } id ? inventory.CountFor(id) : 0);
        var key = (view.Version, inventory.Arcana.Version, counts, inventory.SelectedToolInstance, view.Creative);
        if (key == _notesFor) return;
        _notesFor = key;
        var ledger = new InventoryOrbLedger(inventory);
        _notes = CircleNotes.Describe(view.Circle, inventory.Arcana, limits, view.Slot, ledger, view.Creative);
        _bindable = CircleNotes.Missing(view.Circle, inventory.Arcana, limits, view.Slot, ledger, view.Creative).Count == 0;
    }

    private void DrawNote(CircleScreenView view, SpellCircle? bound)
    {
        var page = CircleScreenLayout.Note(_canvas);
        var bind = CircleScreenLayout.Bind(_canvas);
        // The notice sits over the buttons; the note above it gives way when both would not fit
        var floor = page.Bottom;
        if (view.Notice is { } notice)
        {
            var height = MeasureWrapped(notice, page.Size.X, SmallPx);
            floor -= height + 4f * _scale;
            Wrapped(notice, page.Left, floor + 2f * _scale, page.Size.X, SmallPx, view.Confirming ? Lack : Mark);
        }
        // The lesser remarks go first when the page is too short for everything
        var dropFaint = NoteHeight() > floor - page.Top;
        var top = page.Top;
        foreach (var line in _notes)
        {
            if (line.Style == CircleNoteStyle.Faint && dropFaint) continue;
            if (top >= floor) break;
            top = DrawLine(line, page, top);
        }

        var unchanged = view.Circle.Equals(bound);
        DrawButton(bind, view.Confirming ? "REPLACE" : unchanged && bound != null ? "BOUND" : "BIND",
            _bindable && !unchanged, view.Confirming);
        DrawButton(CircleScreenLayout.Clear(_canvas), "CLEAR", true, false);
    }

    private float DrawLine(CircleNoteLine line, UiRect page, float top)
    {
        var k = _scale / 3f;
        switch (line.Style)
        {
            case CircleNoteStyle.Title:
                // A long name takes a second line instead of losing its end
                return Wrapped(line.Text, page.Left, top, page.Size.X, TitlePx, Ink) + 2f * k;
            case CircleNoteStyle.Missing:
                return Wrapped("- " + line.Text, page.Left, top, page.Size.X, BodyPx, Lack) + 4f * k;
            case CircleNoteStyle.Warning:
                return Wrapped(line.Text, page.Left, top, page.Size.X, BodyPx, Mark) + 6f * k;
            case CircleNoteStyle.Faint:
                return Wrapped(line.Text, page.Left, top, page.Size.X, SmallPx, Faded) + 5f * k;
            case CircleNoteStyle.Stat:
                return Wrapped(line.Text, page.Left, top, page.Size.X, BodyPx, Ink) + 2f * k;
            default:
                return Wrapped(line.Text, page.Left, top, page.Size.X, BodyPx, Ink) + 6f * k;
        }
    }

    // The note's height as DrawLine lays it out
    private float NoteHeight()
    {
        var k = _scale / 3f;
        var width = CircleScreenLayout.Note(_canvas).Size.X;
        var height = 0f;
        foreach (var line in _notes)
        {
            height += line.Style switch
            {
                CircleNoteStyle.Title => MeasureWrapped(line.Text, width, TitlePx) + 2f * k,
                CircleNoteStyle.Missing => MeasureWrapped("- " + line.Text, width, BodyPx) + 4f * k,
                CircleNoteStyle.Warning => MeasureWrapped(line.Text, width, BodyPx) + 6f * k,
                CircleNoteStyle.Faint => MeasureWrapped(line.Text, width, SmallPx) + 5f * k,
                CircleNoteStyle.Stat => MeasureWrapped(line.Text, width, BodyPx) + 2f * k,
                _ => MeasureWrapped(line.Text, width, BodyPx) + 6f * k,
            };
        }
        return height;
    }

    private void DrawButton(UiRect rect, string label, bool enabled, bool urgent)
    {
        var hovered = enabled && _ui.IsHovered(rect.Center, rect.Size);
        _ui.DrawRect(rect.Center, rect.Size, urgent ? Lack : hovered ? Mark : enabled ? Ink : Faded);
        _ui.DrawRect(rect.Center, rect.Size - new Vector2(4f * _scale), enabled ? Paper : PaperShade);
        using var _ = _ui.UseFont(UiFont.Display);
        var line = _ui.FitLine(label, Px(BodyPx), rect.Size.X - 8f * _scale);
        _ui.DrawTextMiddle(line.Text, rect.Center - new Vector2(0f, _scale * 0.5f), line.Scale, enabled ? Ink : Faded);
    }

    private void DrawCloseTab()
    {
        var rect = CircleScreenLayout.Close(_canvas);
        _ui.DrawRect(rect.Center, rect.Size, SlateDark);
        _ui.DrawRect(rect.Center + new Vector2(0f, _scale), rect.Size - new Vector2(4f * _scale, 2f * _scale),
            _ui.IsHovered(rect.Center, rect.Size) ? BrassLight : Brass);
        using var _ = _ui.UseFont(UiFont.Display);
        _ui.DrawTextMiddle("CLOSE", rect.Center, Px(BodyPx), SlateDark);
    }

    // ---- the line under the pointer

    private void DrawTip(CircleScreenView view, Inventory inventory, ArcanaStudy study, StaffArcanaLimits? limits, bool spending)
    {
        if (_ui.Pointer is not { } pointer) return;
        var hit = CircleScreenLayout.HitAt(pointer, _canvas, view.Pack.Count, ArcanaRegistry.Catalog.Base.Count, 0);
        string? text = null;
        if (hit.Kind == CircleScreenHitKind.Orb)
        {
            var aspect = view.Pack[hit.Index];
            var stage = view.Creative ? AspectStage.Learned : BookAspectNotes.Stage(study, aspect);
            var count = stage == AspectStage.Learned && !view.Creative ? Carried(inventory, view, aspect, spending) : 0;
            var extra = (int)stage * 4096 + count * 4 + (view.Creative ? 1 : 0) + study.Progress(aspect, 1) * 65536;
            if (!ReferenceEquals(_tip.Key, aspect) || _tip.Extra != extra)
                _tip = (aspect, extra, stage switch
                {
                    AspectStage.Unknown => "An aspect you have not met yet",
                    AspectStage.InProgress => $"{aspect.Name}: not learned yet ({study.Progress(aspect, 1)} of {aspect.Studies} studies)",
                    _ when view.Creative => $"Orb of {aspect.Name}",
                    _ when count == 0 => $"{aspect.Name}: learned, but you carry no orb of it",
                    _ => $"Orb of {aspect.Name} x{count}",
                });
            text = _tip.Text;
        }
        else if (hit.Kind == CircleScreenHitKind.Place && limits != null && !CircleScreenView.IsOpenPlace(hit.Index, limits))
        {
            if (!ReferenceEquals(_tip.Key, limits))
                _tip = (limits, 0, $"Closed: this staff's ring holds {limits.RingPlaces}. A stronger staff opens the rest.");
            text = _tip.Text;
        }
        if (text == null) return;

        using var _ = _ui.UseFont(UiFont.Body);
        var scale = Px(BodyPx);
        var size = new Vector2(_ui.MeasureTextWidth(text, scale) + 8f * _scale, 10f * _scale);
        var center = pointer + new Vector2(size.X * 0.5f + 6f * _scale, -8f * _scale);
        center.X = MathF.Min(center.X, _canvas.X - size.X * 0.5f - 2f * _scale);
        _ui.DrawRect(center, size + new Vector2(2f * _scale), Brass);
        _ui.DrawRect(center, size, SlateDark);
        _ui.DrawTextMiddle(text, center, scale, Paper);
    }

    // ---- primitives

    // An orb as its item's own sprite, one texel to an art texel
    private void DrawOrb(ArcanaOrb orb, Vector2 center, Rgba tint, float time)
    {
        var size = CircleScreenLayout.Orb * _scale;
        if (InventoryOrbLedger.IdOf(OrbItem.Filled(orb)) is { } id)
            _ui.DrawIdIcon(Snap(center), size, id, 0f, time, tint);
        else if (_ui.AspectIcons.Of(orb.Aspect) is var glyph and not 0)
            _ui.DrawTexture(Snap(center), new Vector2(16f * _scale), glyph, tint);
    }

    private void Dot(Vector2 at, float texels, Rgba color) => _ui.DrawRect(Snap(at), new Vector2(texels * _scale), color);

    private void Ring(Vector2 center, float radiusTexels, int dots, Rgba color, float texels)
    {
        for (var i = 0; i < dots; i++) RingDot(center, radiusTexels, dots, i, color, texels);
    }

    private void RingDot(Vector2 center, float radiusTexels, int dots, int index, Rgba color, float texels)
    {
        var angle = index * MathF.Tau / dots;
        Dot(center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * (radiusTexels * _scale), texels, color);
    }

    private Vector2 Snap(Vector2 point) => new(MathF.Round(point.X / _scale) * _scale, MathF.Round(point.Y / _scale) * _scale);

    private static Rgba ColorOf(ArcanaAspect aspect) => Rgba.FromFloat(aspect.ColorSrgb.X, aspect.ColorSrgb.Y, aspect.ColorSrgb.Z);

    // A color's light: halfway to white, never white itself
    private static Rgba Pale(Rgba color) => Rgba.Lerp(color, Rgba.White, 0.55f);

    // Text sizes are given for the reference three canvas units per texel and grow with the art
    private float Px(float px) => _ui.CountScale * px / TextSize.Body * (_scale / 3f);

    private string Number(int value)
    {
        if (!_numbers.TryGetValue(value, out var text)) _numbers[value] = text = value.ToString();
        return text;
    }

    private string[] Lines(string text, float width, float px)
    {
        var key = (text, (int)width, (int)px);
        if (_wrapped.TryGetValue(key, out var lines)) return lines;
        if (_wrapped.Count > 256) _wrapped.Clear();
        _wrapScratch.Clear();
        using (_ui.UseFont(FontFor(px)))
        {
            var scale = Px(px);
            TextWrap.Wrap(text, width, line => _ui.MeasureTextWidth(line.ToString(), scale), _wrapScratch);
        }
        return _wrapped[key] = [.. _wrapScratch];
    }

    private float MeasureWrapped(string text, float width, float px) => Lines(text, width, px).Length * LineHeight(px);

    // One wrapped line's height; the display font's tall letters need more air between lines
    private float LineHeight(float px) => (px + (px >= TitlePx ? 13f : 6f)) * (_scale / 3f);

    // The title size is set in the display font, everything smaller in the body font
    private static UiFont FontFor(float px) => px >= TitlePx ? UiFont.Display : UiFont.Body;

    // Text wrapped to a width; returns the y below its last line
    private float Wrapped(string text, float left, float top, float width, float px, Rgba color)
    {
        var lines = Lines(text, width, px);
        using var _ = _ui.UseFont(FontFor(px));
        var scale = Px(px);
        foreach (var line in lines)
        {
            _ui.DrawText(line, new Vector2(left, top), scale, color);
            top += LineHeight(px);
        }
        return top;
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_table);
        foreach (var slot in _slots) _gl.DeleteTexture(slot);
        _gl.DeleteTexture(_closed);
    }
}
