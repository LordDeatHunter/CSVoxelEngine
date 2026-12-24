using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.UI;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The Codex Arcana's menu: the held book's open spread over the screen (<c>arcana/book/menu.png</c>, at whole canvas
/// units per texel, <see cref="BookMenuLayout"/>), written in ink without the HUD's text shadow. Three pages behind
/// the tabs on its top edge: the aspects (the grid on the left, the chosen one's notes on the right,
/// <see cref="BookAspectNotes"/>), the study page (what the player carries on the left, the thing studied last on the
/// right) and the spells (the discovered ones on the left, the chosen one's circle, text and name on the right).
/// </summary>
internal sealed class BookMenuRenderer : IDisposable
{
    private const string ArtPath = "assets/textures/arcana/book/menu.png";
    private const int ArtSheet = 256;
    private const float HeadPx = 24f;
    private const float BodyPx = 16f;
    private const float SmallPx = 13f;
    private const int RingDots = 40;

    // The held book's colors, which are the sprite's (tools/generate-codex-arcana-art.py)
    private static readonly Rgba Ink = new(0x44, 0x29, 0x23);
    private static readonly Rgba Faded = new(0x8A, 0x4E, 0x3A);
    private static readonly Rgba Mark = new(0x90, 0x39, 0xB2);
    private static readonly Rgba Leather = new(0x8A, 0x4E, 0x3A);
    private static readonly Rgba LeatherLight = new(0xA2, 0x61, 0x4B);
    private static readonly Rgba LeatherDark = new(0x44, 0x29, 0x23);
    private static readonly Rgba Paper = new(0xE0, 0xD6, 0xBA);
    private static readonly Rgba PaperShade = new(0xC2, 0xBC, 0xAB);
    private static readonly Rgba Unknown = new(0xA2, 0x61, 0x4B, 130);
    private static readonly Rgba Dim = new(0, 0, 0, 120);
    private static readonly string[] TabNames = ["ASPECTS", "STUDY", "SPELLS"];

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint _art;
    private readonly Dictionary<(string Text, int Width, int Px), string[]> _wrapped = new();
    private readonly List<string> _wrapScratch = [];
    private readonly Dictionary<(int, int), string> _counts = new();
    private IReadOnlyList<ArcanaAspect>? _aspects;
    private List<BookLine> _notes = [];
    private (string? Aspect, int Version) _notesFor = (null, -1);
    private (string? Key, SpellReading? Reading, string Name, string Description, string Numbers) _spell;
    private int _spellVersion = -1;
    private readonly Dictionary<string, string> _spellNames = new(StringComparer.Ordinal);
    private int _spellNamesVersion = -1;

    internal BookMenuRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _art = TextureLoader.LoadFromFile(gl, ArtPath);
    }

    /// <summary>Draws the open book and its page.</summary>
    internal void Draw(BookMenuView view, Inventory inventory, float time)
    {
        if (_ui.Font == null) return;
        var canvas = _ui.ScreenSize;
        var scale = BookMenuLayout.Scale(canvas);
        var book = BookMenuLayout.Book(canvas);
        _ui.DrawRect(_ui.ScreenCenter, canvas, Dim);
        _ui.ClearDepthForOverlay();
        DrawTabs(view, canvas);
        // The sheet is larger than the book on it; the book sits in its top left corner
        _ui.DrawTexture(new Vector2(book.Left, book.Top) + new Vector2(ArtSheet * 0.5f * scale), new Vector2(ArtSheet * scale), _art);

        _ui.TextShadowed = false;
        var study = inventory.Arcana;
        switch (view.Tab)
        {
            case BookMenuTab.Aspects: DrawAspects(view, study, canvas, scale); break;
            case BookMenuTab.Study: DrawStudy(view, study, canvas, scale, time); break;
            default: DrawSpells(view, study, canvas, scale, time); break;
        }
        _ui.TextShadowed = true;
    }

    private void DrawTabs(BookMenuView view, Vector2 canvas)
    {
        for (var i = 0; i < TabNames.Length; i++)
            DrawTab(BookMenuLayout.Tab(canvas, i), TabNames[i], (int)view.Tab == i);
        DrawTab(BookMenuLayout.Close(canvas), "CLOSE", false);
    }

    // A tab is a slip of paper (the open page's) or leather standing over the book's top edge
    private void DrawTab(UiRect rect, string name, bool active)
    {
        var hovered = _ui.IsHovered(rect.Center, rect.Size);
        _ui.DrawRect(rect.Center, rect.Size, LeatherDark);
        _ui.DrawRect(rect.Center + new Vector2(0f, 1f), rect.Size - new Vector2(4f, 2f), active ? Paper : hovered ? LeatherLight : Leather);
        using var _ = _ui.UseFont(UiFont.Display);
        _ui.TextShadowed = active ? false : true;
        _ui.DrawTextMiddle(name, rect.Center - new Vector2(0f, 2f), Px(BodyPx), active ? Ink : Paper);
        _ui.TextShadowed = true;
    }

    // ---- aspects

    private void DrawAspects(BookMenuView view, ArcanaStudy study, Vector2 canvas, float scale)
    {
        var catalog = ArcanaRegistry.Catalog;
        var aspects = _aspects ??= BookMenuLists.Aspects(catalog);
        var baseCount = catalog.Base.Count;
        var left = BookMenuLayout.LeftPage(canvas);
        Heading("Aspects", left);
        using (_ui.UseFont(UiFont.Display))
            _ui.DrawText("Fusions", BookMenuLayout.Point(canvas, 18f, BookMenuLayout.FusedTop(baseCount) - 1f), Px(BodyPx), Faded);

        ArcanaAspect? chosen = null;
        for (var i = 0; i < aspects.Count; i++)
        {
            var aspect = aspects[i];
            var cell = BookMenuLayout.AspectCell(canvas, i, baseCount);
            var isChosen = aspect.Id == view.Aspect;
            if (isChosen) chosen = aspect;
            if (isChosen || _ui.IsHovered(cell.Center, cell.Size))
                _ui.DrawRect(cell.Center, cell.Size - new Vector2(scale), PaperShade);
            if (isChosen)
                _ui.DrawRect(new Vector2(cell.Center.X, cell.Bottom - scale), new Vector2(cell.Size.X - 3f * scale, scale), Ink);
            DrawAspectCell(study, aspect, cell, scale);
        }

        var right = BookMenuLayout.RightPage(canvas);
        if (chosen == null)
        {
            Heading("The Codex Arcana", right);
            Wrapped("Everything carries aspects. Hold right-click on a thing in the world to study it, or lay what you carry on the study page.",
                right.Left, right.Top + HeadPx + 18f, right.Size.X, BodyPx, Ink);
            return;
        }
        if (_notesFor != (chosen.Id, study.Version))
        {
            _notesFor = (chosen.Id, study.Version);
            _notes = BookAspectNotes.Describe(study, catalog, chosen);
        }
        var stage = BookAspectNotes.Stage(study, chosen);
        var iconSize = 16f * scale * 0.75f;
        if (stage != AspectStage.Unknown && _ui.AspectIcons.Of(chosen) is var icon and not 0)
            _ui.DrawTexture(new Vector2(right.Right - iconSize * 0.5f, right.Top + iconSize * 0.5f), new Vector2(iconSize), icon,
                stage == AspectStage.Learned ? Rgba.White : Rgba.White.WithAlpha(0.5f));
        DrawLines(_notes, right, right.Size.X - iconSize - 4f);
    }

    private void DrawAspectCell(ArcanaStudy study, ArcanaAspect aspect, UiRect cell, float scale)
    {
        var stage = BookAspectNotes.Stage(study, aspect);
        var iconCenter = cell.Center - new Vector2(0f, 2f * scale);
        var size = new Vector2(11f * scale);
        var icon = _ui.AspectIcons.Of(aspect);
        if (stage == AspectStage.Unknown || icon == 0)
        {
            using var _ = _ui.UseFont(UiFont.Display);
            _ui.DrawTextMiddle("?", iconCenter, Px(HeadPx), stage == AspectStage.Unknown ? Unknown : Faded);
            return;
        }
        _ui.DrawTexture(iconCenter, size, icon, stage == AspectStage.Learned ? Rgba.White : Rgba.White.WithAlpha(0.45f));
        if (stage == AspectStage.Learned)
        {
            if (study.Knows(aspect, 2))
                _ui.DrawRect(new Vector2(cell.Center.X, cell.Bottom - 2.5f * scale), new Vector2(8f * scale, scale), Mark);
            return;
        }
        if (aspect.IsFused) return;
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextMiddle(Count(study.Progress(aspect, 1), aspect.Studies), new Vector2(cell.Center.X, cell.Bottom - 2.5f * scale),
                Px(SmallPx), Ink);
    }

    // ---- study

    private void DrawStudy(BookMenuView view, ArcanaStudy study, Vector2 canvas, float scale, float time)
    {
        var left = BookMenuLayout.LeftPage(canvas);
        Heading("Study", left);
        Wrapped("Click a thing you carry, or drop it on the facing page. Nothing is used up.",
            left.Left, left.Top + HeadPx + 20f, left.Size.X, SmallPx, Faded);
        var items = view.Items;
        var slots = BookMenuLayout.ItemColumns * BookMenuLayout.ItemRows;
        for (var slot = 0; slot < slots; slot++)
        {
            var index = view.ItemRow * BookMenuLayout.ItemColumns + slot;
            if (index >= items.Count) break;
            var id = items[index];
            var cell = BookMenuLayout.ItemCell(canvas, slot);
            if (_ui.IsHovered(cell.Center, cell.Size)) _ui.DrawRect(cell.Center, cell.Size - new Vector2(scale), PaperShade);
            var thing = ArcanaThings.Of(id);
            var nothing = ArcanaSources.For(id).Count == 0;
            if (id != view.Dragged)
                _ui.DrawIdIcon(cell.Center, 12f * scale, id, 0f, time, nothing ? Rgba.White.WithAlpha(0.4f) : null);
            // A studied thing carries a mark in the emblem's violet
            if (thing != null && study.Scanned.Contains(thing))
                _ui.DrawRect(new Vector2(cell.Right - 2.5f * scale, cell.Top + 2.5f * scale), new Vector2(2f * scale), Mark);
        }
        if (items.Count > (view.ItemRow + BookMenuLayout.ItemRows) * BookMenuLayout.ItemColumns)
            using (_ui.UseFont(UiFont.Body))
                _ui.DrawTextCentered("scroll for more", left.Center.X, left.Bottom - SmallPx - 2f, Px(SmallPx), Faded);

        DrawStudied(view, BookMenuLayout.RightPage(canvas), scale, time);
        if (view.Dragged != 0 && view.Hover is { } pointer)
        {
            _ui.ClearDepthForOverlay();
            _ui.DrawIdIcon(pointer, 14f * scale, view.Dragged, 0f, time);
        }
    }

    private void DrawStudied(BookMenuView view, UiRect page, float scale, float time)
    {
        if (view.Studied is not { } studied)
        {
            Heading("Lay it here", page);
            Wrapped("The book writes down what a thing carries. A thing studied once is known for good.",
                page.Left, page.Top + HeadPx + 18f, page.Size.X, BodyPx, Faded);
            return;
        }
        var (target, outcome) = studied;
        Heading(ScanTargetNames.Of(target), page);
        _ui.DrawIdIcon(new Vector2(page.Center.X, page.Top + HeadPx + 20f * scale), 28f * scale, target.Id, 0f, time);
        var top = page.Top + HeadPx + 40f * scale;
        var note = outcome.Verdict switch
        {
            ScanVerdict.AlreadyScanned => "Already studied.",
            ScanVerdict.CarriesNothing => "There is nothing to learn from it.",
            _ => "Written down.",
        };
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextCentered(note, page.Center.X, top, Px(BodyPx), Ink);
        top += BodyPx + 10f;
        var carried = ArcanaSources.ForThing(target.Thing);
        var size = 12f * scale;
        var stride = size + 30f;
        var x = page.Center.X - (carried.Count - 1) * stride * 0.5f - 10f;
        foreach (var amount in carried)
        {
            if (_ui.AspectIcons.Of(amount.Aspect) is var icon and not 0)
                _ui.DrawTexture(new Vector2(x, top + size * 0.5f), new Vector2(size), icon);
            using (_ui.UseFont(UiFont.Body))
                _ui.DrawTextCenteredY(Count(amount.Amount, 0), x + size * 0.5f + 3f, top + size * 0.5f, Px(BodyPx), Ink);
            x += stride;
        }
        top += size + 10f;
        foreach (var orb in outcome.Learned)
        {
            using (_ui.UseFont(UiFont.Display))
                _ui.DrawTextCentered(orb.IsGreater ? $"Learned: Greater {orb.Aspect.Name}" : $"Learned: {orb.Aspect.Name}",
                    page.Center.X, top, Px(BodyPx), Mark);
            top += BodyPx + 8f;
        }
    }

    // ---- spells

    private void DrawSpells(BookMenuView view, ArcanaStudy study, Vector2 canvas, float scale, float time)
    {
        var left = BookMenuLayout.LeftPage(canvas);
        var right = BookMenuLayout.RightPage(canvas);
        Heading("Spells", left);
        var spells = view.Spells;
        if (spells.Count == 0)
        {
            Wrapped("No spell is written here yet. A circle bound at a spell table is written down the first time it is cast.",
                left.Left, left.Top + HeadPx + 18f, left.Size.X, BodyPx, Faded);
            return;
        }
        if (_spellNamesVersion != study.Version)
        {
            _spellNamesVersion = study.Version;
            _spellNames.Clear();
        }
        using (_ui.UseFont(UiFont.Body))
            for (var row = 0; row < BookMenuLayout.SpellRows && view.SpellRow + row < spells.Count; row++)
            {
                var key = spells[view.SpellRow + row];
                var rect = BookMenuLayout.SpellRow(canvas, row);
                if (key == view.Spell) _ui.DrawRect(rect.Center, rect.Size, PaperShade);
                else if (_ui.IsHovered(rect.Center, rect.Size)) _ui.DrawRect(rect.Center, rect.Size, PaperShade);
                if (!_spellNames.TryGetValue(key, out var name)) _spellNames[key] = name = BookMenuLists.SpellName(study, key);
                var line = _ui.FitLine(name, Px(BodyPx), rect.Size.X - 4f * scale);
                _ui.DrawTextCenteredY(line.Text, rect.Left + 2f * scale, rect.Center.Y, line.Scale, Ink);
            }
        if (view.Spell is not { } chosen)
        {
            Wrapped("Choose a spell to see its circle.", right.Left, right.Top + 18f, right.Size.X, BodyPx, Faded);
            return;
        }
        if (_spell.Key != chosen || _spellVersion != study.Version)
        {
            _spellVersion = study.Version;
            var reading = BookMenuLists.Reading(chosen);
            _spell = (chosen, reading, BookMenuLists.SpellName(study, chosen),
                reading != null ? SpellText.Description(reading) + " " + SpellText.SelfDescription(reading) : "",
                reading != null ? SpellText.Numbers(reading) : "");
        }
        if (_spell.Reading is { } spell) DrawCircle(spell.Circle, canvas, scale);
        var textTop = BookMenuLayout.Point(canvas, 0f, 84f).Y;
        using (_ui.UseFont(UiFont.Display))
        {
            var title = _ui.FitLine(_spell.Name, Px(BodyPx + 2f), right.Size.X);
            _ui.DrawTextCentered(title.Text, right.Center.X, textTop, title.Scale, Ink);
        }
        var below = Wrapped(_spell.Description, right.Left, textTop + BodyPx + 18f, right.Size.X, SmallPx, Ink);
        using (_ui.UseFont(UiFont.Body))
        {
            var numbers = _ui.FitLine(_spell.Numbers, Px(SmallPx), right.Size.X);
            _ui.DrawText(numbers.Text, new Vector2(right.Left, below + 2f), numbers.Scale, Faded);
        }

        if (view.Renaming)
        {
            var field = BookMenuLayout.RenameField(canvas);
            _ui.TextShadowed = true;
            _ui.DrawInputField(field.Center, field.Size, view.RenameField, true, "A name of your own", time);
            _ui.TextShadowed = false;
        }
        var button = BookMenuLayout.RenameButton(canvas);
        _ui.DrawRect(button.Center, button.Size, _ui.IsHovered(button.Center, button.Size) ? Mark : Ink);
        _ui.DrawRect(button.Center, button.Size - new Vector2(2f * scale), Paper);
        using (_ui.UseFont(UiFont.Display))
            _ui.DrawTextMiddle(view.Renaming ? "WRITE" : "RENAME", button.Center - new Vector2(0f, 2f), Px(BodyPx), Ink);
    }

    // The circle as the canonical key writes it: the heart in the middle, the ring's places at the four quarters from
    // the top round to the right, a dotted ring through them and a stroke from the heart to every place that holds an orb
    private void DrawCircle(SpellCircle circle, Vector2 canvas, float scale)
    {
        var (center, radius) = BookMenuLayout.Circle(canvas);
        var dot = new Vector2(scale);
        for (var i = 0; i < RingDots; i++)
        {
            var angle = i * MathF.Tau / RingDots;
            _ui.DrawRect(Snap(center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * radius, scale), dot, Faded);
        }
        var orb = 12f * scale;
        for (var place = 0; place < circle.Ring.Count; place++)
        {
            var angle = place * MathF.Tau / circle.Ring.Count;
            var direction = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
            var at = center + direction * radius;
            if (circle.Ring[place] is not { } placed)
            {
                _ui.DrawRect(Snap(at, scale), dot * 3f, Paper);
                _ui.DrawRect(Snap(at, scale), dot, Faded);
                continue;
            }
            for (var step = 9f * scale; step < radius - 7f * scale; step += 2f * scale)
                _ui.DrawRect(Snap(center + direction * step, scale), dot, Ink);
            DrawOrb(placed, at, orb, scale);
        }
        if (circle.Heart is { } heart) DrawOrb(heart, center, orb * 1.25f, scale);
    }

    private void DrawOrb(ArcanaOrb orb, Vector2 center, float size, float scale)
    {
        _ui.DrawRect(center, new Vector2(size + 2f * scale), Paper);
        if (_ui.AspectIcons.Of(orb.Aspect) is var icon and not 0)
            _ui.DrawTexture(center, new Vector2(size), icon);
        // A greater orb is underlined in the emblem's violet
        if (orb.IsGreater)
            _ui.DrawRect(center + new Vector2(0f, size * 0.5f + scale), new Vector2(size * 0.7f, scale), Mark);
    }

    // ---- text

    private float Px(float px) => _ui.CountScale * px / TextSize.Body;

    private static Vector2 Snap(Vector2 point, float scale) =>
        new(MathF.Round(point.X / scale) * scale, MathF.Round(point.Y / scale) * scale);

    private void Heading(string text, UiRect page)
    {
        using var _ = _ui.UseFont(UiFont.Display);
        var line = _ui.FitLine(text, Px(HeadPx), page.Size.X);
        _ui.DrawText(line.Text, new Vector2(page.Left, page.Top), line.Scale, Ink);
    }

    private void DrawLines(List<BookLine> lines, UiRect page, float headingWidth)
    {
        var top = page.Top;
        foreach (var line in lines)
        {
            if (line.Style == BookLineStyle.Heading)
            {
                using var _ = _ui.UseFont(UiFont.Display);
                var fitted = _ui.FitLine(line.Text, Px(HeadPx), headingWidth);
                _ui.DrawText(fitted.Text, new Vector2(page.Left, top), fitted.Scale, Ink);
                top += HeadPx + 18f;
                continue;
            }
            top = Wrapped(line.Text, page.Left, top, page.Size.X, BodyPx, line.Style == BookLineStyle.Faint ? Faded : Ink) + 8f;
        }
    }

    // Body text wrapped to a page; returns the y below its last line
    private float Wrapped(string text, float left, float top, float width, float px, Rgba color)
    {
        using var _ = _ui.UseFont(UiFont.Body);
        var scale = Px(px);
        var key = (text, (int)width, (int)px);
        if (!_wrapped.TryGetValue(key, out var lines))
        {
            if (_wrapped.Count > 256) _wrapped.Clear();
            _wrapScratch.Clear();
            TextWrap.Wrap(text, width, line => _ui.MeasureTextWidth(line.ToString(), scale), _wrapScratch);
            _wrapped[key] = lines = [.. _wrapScratch];
        }
        foreach (var line in lines)
        {
            _ui.DrawText(line, new Vector2(left, top), scale, color);
            top += px + 7f;
        }
        return top;
    }

    // "have/need" under an aspect in progress, or a bare "xN" amount with need 0
    private string Count(int have, int need)
    {
        if (!_counts.TryGetValue((have, need), out var text))
            _counts[(have, need)] = text = need > 0 ? $"{have}/{need}" : $"x{have}";
        return text;
    }

    public void Dispose() => _gl.DeleteTexture(_art);
}
