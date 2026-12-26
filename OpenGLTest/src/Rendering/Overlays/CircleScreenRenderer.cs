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
using static VoxelEngine.Rendering.Overlays.ArcaneScreenKit;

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
    private const int ArcSteps = 44;
    // How much of an arc's either end lies under a ring well
    private const float ArcInset = 0.2f;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly ArcaneScreenKit _kit;
    private readonly uint _table;
    // The slot plaques, widest first (CircleScreenLayout.SlotPlaque)
    private readonly uint[] _slots;
    private readonly uint _closed;
    private List<CircleNoteLine> _notes = [];
    private (int View, int Study, int Counts, int Tool, bool Creative) _notesFor = (-1, -1, 0, -1, false);
    private bool _bindable;
    private (int Slot, int Study, StaffComponent Spells, StaffCirclesComponent Circles, string Text) _slotLabel = (-1, -1, default, default, "");
    private (object? Key, int Extra, string Text) _tip;

    private Vector2 Canvas => _ui.ScreenSize;

    private float Scale => _kit.Scale;

    internal CircleScreenRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _kit = new ArcaneScreenKit(ui);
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
        _kit.Begin(CircleScreenLayout.Scale(_ui.ScreenSize), CircleScreenLayout.Table(_ui.ScreenSize), _table,
            CircleScreenLayout.Close(_ui.ScreenSize));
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
            _kit.DrawOrb(dragged.Orb, pointer, Rgba.White, time);
        else
            DrawTip(view, inventory, study, limits, spending);
    }

    // ---- the pack

    private void DrawPack(CircleScreenView view, Inventory inventory, ArcanaStudy study, bool spending)
    {
        using (_ui.UseFont(UiFont.Display))
            _ui.DrawText("ORBS", CircleScreenLayout.PackHeader(Canvas), _kit.Px(BodyPx), BrassLight);
        var pack = view.Pack;
        var baseCount = ArcanaRegistry.Catalog.Base.Count;
        for (var i = 0; i < pack.Count; i++)
        {
            var aspect = pack[i];
            var cell = CircleScreenLayout.PackCellAt(Canvas, i, baseCount);
            if (_ui.IsHovered(cell.Center, cell.Size)) _kit.Ring(cell.Center, 17f, 20, BrassLight, 1f);
            if (!view.Creative && BookAspectNotes.Stage(study, aspect) != AspectStage.Learned)
            {
                using var _ = _ui.UseFont(UiFont.Display);
                _ui.DrawTextMiddle("?", cell.Center - new Vector2(0f, Scale), _kit.Px(TitlePx), SlateLight.WithAlpha(0.7f));
                continue;
            }
            var count = view.Creative ? 1 : Carried(inventory, view, aspect, spending);
            if (count <= 0)
            {
                // Learned, none carried: only the aspect's mark, faint
                if (_ui.AspectIcons.Of(aspect) is var glyph and not 0)
                    _ui.DrawTexture(cell.Center, new Vector2(16f * Scale), glyph, Rgba.White.WithAlpha(0.4f));
                continue;
            }
            _kit.DrawOrb(new ArcanaOrb(aspect), cell.Center, Rgba.White, 0f);
            if (view.Creative) continue;
            using (_ui.UseFont(UiFont.Body))
                _ui.DrawTextMiddle(_kit.Number(count), new Vector2(cell.Right - 7f * Scale, cell.Bottom - 7f * Scale), _kit.Px(BodyPx), Paper);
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
        var center = CircleScreenLayout.CircleCenter(Canvas);
        var radius = CircleScreenLayout.RingRadius(Canvas);
        var circle = view.Circle;
        var compiled = CircleCompiler.TryCompile(circle, out var reading, out _);

        if (compiled)
        {
            DrawReactions(reading, center, radius, time);
            DrawSpokes(reading, center, time);
            var heart = ColorOf(reading.Heart.Aspect);
            _kit.Ring(center, 27f, 28, heart.WithAlpha(0.7f), 2f);
            // A run of light turns round the heart
            var turn = (int)(time * 12f) % 28;
            for (var i = 0; i < 4; i++)
                _kit.RingDot(center, 27f, 28, turn + i, Pale(heart), 2f);
            if (_bindable) DrawReadyTicks(center, heart, time);
        }

        for (var place = 0; place < ArcanaConfig.RingPlaces; place++)
        {
            var rect = CircleScreenLayout.Place(Canvas, place);
            if (!CircleScreenView.IsOpenPlace(place, limits))
            {
                _ui.DrawTexture(rect.Center, rect.Size, _closed);
                continue;
            }
            DrawWellHover(rect, 23f, lifting);
            if (circle.Ring[place] is not { } orb || (lifting && liftedFrom == place)) continue;
            var state = compiled ? reading.Places[place] : PlaceState.Empty;
            if (compiled && state != PlaceState.Cancelled && IsTwin(reading, orb.Aspect))
                _kit.Ring(rect.Center, 20f, 16, ColorOf(orb.Aspect).WithAlpha((int)(time * 3f) % 2 == 0 ? 0.95f : 0.35f), 2f);
            _kit.DrawOrb(orb, rect.Center, state == PlaceState.Cancelled || !compiled ? Dull : Rgba.White, time);
        }

        var heartRect = CircleScreenLayout.Heart(Canvas);
        DrawWellHover(heartRect, 25f, lifting);
        if (circle.Heart is { } heartOrb && !(lifting && liftedFrom == CirclePlaces.Heart))
            _kit.DrawOrb(heartOrb, heartRect.Center, Rgba.White, time);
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
                    _kit.Dot(at, 5f, color.WithAlpha(lit ? 0.55f : 0.25f));
                    _kit.Dot(at, 3f, lit ? Pale(color) : color);
                }
                var beat = (int)(time * 4f) % 2;
                _ui.DrawRect(_kit.Snap(middle), new Vector2((22f + 2f * beat) * Scale), color);
                _ui.DrawRect(_kit.Snap(middle), new Vector2(20f * Scale), SlateDark);
                if (_ui.AspectIcons.Of(result) is var glyph and not 0)
                    _ui.DrawTexture(_kit.Snap(middle), new Vector2(16f * Scale), glyph);
                continue;
            }
            for (var step = 0; step <= ArcSteps; step++)
            {
                if (!OnArc(step, out var along) || MathF.Abs(along - 0.5f) < 0.2f || step / 2 % 2 == 1) continue;
                _kit.Dot(center + CircleScreenLayout.PlaceDirection(start + step / (float)ArcSteps) * radius, 3f, Broken);
            }
            // The break: a cross where the two met
            for (var i = -2; i <= 2; i++)
            {
                _kit.Dot(middle + new Vector2(i, i) * 3f * Scale, 3f, LackBright);
                _kit.Dot(middle + new Vector2(i, -i) * 3f * Scale, 3f, LackBright);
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
                var at = center + direction * ((28f + i * 4f) * Scale);
                if (i == running)
                {
                    _kit.Dot(at, 4f, color.WithAlpha(0.5f));
                    _kit.Dot(at, 2f, Pale(color));
                }
                else
                {
                    _kit.Dot(at, 2f, color.WithAlpha(0.75f));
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
            _kit.Dot(center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * (96f * Scale), 2f, color);
        }
    }

    private void DrawWellHover(UiRect rect, float radius, bool lifting)
    {
        if (_ui.IsHovered(rect.Center, rect.Size)) _kit.Ring(rect.Center, radius, 28, lifting ? TealLight : BrassLight, 2f);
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
            var rect = CircleScreenLayout.Slot(Canvas, slot, staff.Slots);
            var holdsCircles = staff.Arcana?.HasSlot(slot) == true;
            _ui.DrawTexture(rect.Center, rect.Size, plaque, holdsCircles || spells.IsBound(slot) ? Rgba.White : Rgba.Gray(0.55f));
            var well = new Vector2(rect.Center.X, rect.Top + 24f * Scale);
            if (circles.CircleAt(slot) is { Heart: { } heart })
            {
                _kit.DrawOrb(heart, well, Rgba.White, 0f);
            }
            else if (spells.IsBound(slot))
            {
                using var _ = _ui.UseFont(UiFont.Body);
                _ui.DrawTextMiddle("rune", well, _kit.Px(SmallPx), BrassLight);
            }
            using (_ui.UseFont(UiFont.Display))
                _ui.DrawTextMiddle(_kit.Number(slot + 1), new Vector2(rect.Center.X, rect.Bottom - 9f * Scale), _kit.Px(BodyPx),
                    slot == view.Slot ? TealLight : BrassLight);
            if (slot == view.Slot)
                _ui.DrawBorder(rect.Center, rect.Size + new Vector2(4f * Scale), 2f * Scale, TealLight);
            else if (_ui.IsHovered(rect.Center, rect.Size))
                _ui.DrawBorder(rect.Center, rect.Size + new Vector2(2f * Scale), Scale, BrassLight);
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
        var label = CircleScreenLayout.SlotLabel(Canvas);
        using (_ui.UseFont(UiFont.Body))
        {
            var line = _ui.FitLine(_slotLabel.Text, _kit.Px(BodyPx), label.Size.X);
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
        var page = CircleScreenLayout.Note(Canvas);
        var bind = CircleScreenLayout.Bind(Canvas);
        // The notice sits over the buttons; the note above it gives way when both would not fit
        var floor = page.Bottom;
        if (view.Notice is { } notice)
        {
            var height = _kit.MeasureWrapped(notice, page.Size.X, SmallPx);
            floor -= height + 4f * Scale;
            _kit.Wrapped(notice, page.Left, floor + 2f * Scale, page.Size.X, SmallPx, view.Confirming ? Lack : Mark);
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
        _kit.DrawButton(bind, view.Confirming ? "REPLACE" : unchanged && bound != null ? "BOUND" : "BIND",
            _bindable && !unchanged, view.Confirming);
        _kit.DrawButton(CircleScreenLayout.Clear(Canvas), "CLEAR", true, false);
    }

    private float DrawLine(CircleNoteLine line, UiRect page, float top)
    {
        var k = Scale / 3f;
        switch (line.Style)
        {
            case CircleNoteStyle.Title:
                // A long name takes a second line instead of losing its end
                return _kit.Wrapped(line.Text, page.Left, top, page.Size.X, TitlePx, Ink) + 2f * k;
            case CircleNoteStyle.Missing:
                return _kit.Wrapped("- " + line.Text, page.Left, top, page.Size.X, BodyPx, Lack) + 4f * k;
            case CircleNoteStyle.Warning:
                return _kit.Wrapped(line.Text, page.Left, top, page.Size.X, BodyPx, Mark) + 6f * k;
            case CircleNoteStyle.Faint:
                return _kit.Wrapped(line.Text, page.Left, top, page.Size.X, SmallPx, Faded) + 5f * k;
            case CircleNoteStyle.Stat:
                return _kit.Wrapped(line.Text, page.Left, top, page.Size.X, BodyPx, Ink) + 2f * k;
            default:
                return _kit.Wrapped(line.Text, page.Left, top, page.Size.X, BodyPx, Ink) + 6f * k;
        }
    }

    // The note's height as DrawLine lays it out
    private float NoteHeight()
    {
        var k = Scale / 3f;
        var width = CircleScreenLayout.Note(Canvas).Size.X;
        var height = 0f;
        foreach (var line in _notes)
        {
            height += line.Style switch
            {
                CircleNoteStyle.Title => _kit.MeasureWrapped(line.Text, width, TitlePx) + 2f * k,
                CircleNoteStyle.Missing => _kit.MeasureWrapped("- " + line.Text, width, BodyPx) + 4f * k,
                CircleNoteStyle.Warning => _kit.MeasureWrapped(line.Text, width, BodyPx) + 6f * k,
                CircleNoteStyle.Faint => _kit.MeasureWrapped(line.Text, width, SmallPx) + 5f * k,
                CircleNoteStyle.Stat => _kit.MeasureWrapped(line.Text, width, BodyPx) + 2f * k,
                _ => _kit.MeasureWrapped(line.Text, width, BodyPx) + 6f * k,
            };
        }
        return height;
    }

    // ---- the line under the pointer

    private void DrawTip(CircleScreenView view, Inventory inventory, ArcanaStudy study, StaffArcanaLimits? limits, bool spending)
    {
        if (_ui.Pointer is not { } pointer) return;
        var hit = CircleScreenLayout.HitAt(pointer, Canvas, view.Pack.Count, ArcanaRegistry.Catalog.Base.Count, 0);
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

        _kit.DrawTip(text, pointer);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_table);
        foreach (var slot in _slots) _gl.DeleteTexture(slot);
        _gl.DeleteTexture(_closed);
    }
}
