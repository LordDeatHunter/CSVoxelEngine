using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>
/// The rules of the main menu's character page, GL-free: the tabs, picking a style, a color or a build, the drags over the preview,
/// the picker and the scrollbar, and what the four buttons do. An edit changes only the draft; SAVE hands it to
/// <paramref name="save"/>, and leaving with changes asks first. Main thread only.
/// </summary>
/// <param name="saved">The look in the settings.</param>
/// <param name="save">Keeps a new look.</param>
/// <param name="random">What RANDOMIZE draws from.</param>
public sealed class CharacterController(CharacterView view, Func<PlayerLook> saved, Action<PlayerLook> save, Random random)
{
    private Vector2 _dragFrom;

    public CharacterView View => view;

    /// <summary>Opens the page on its first tab with the saved look.</summary>
    public void Open()
    {
        view.Saved = view.Draft = saved();
        view.Pieces.Clear();
        view.LeftEye = null;
        view.Region = ScarRegion.Face;
        view.IsConfirming = false;
        view.Drag = CharacterHitKind.None;
        Show(CharacterCategories.All[0]);
        view.Turntable.Rest(view.Shot.Focus);
    }

    /// <summary>Opens a tab, its tiles from the top.</summary>
    public void Show(CharacterCategory category)
    {
        view.Category = category;
        view.Options = category == CharacterCategory.Scars ? CharacterCategories.OptionsOf(view.Region)
            : CharacterCategories.OptionsOf(category, view.Draft.Body);
        view.WantsAccent = false;
        view.Scroll.JumpTo(0f);
        view.HexFocused = false;
        ShowColor();
    }

    /// <summary>A released click. True when it leaves the page.</summary>
    public bool Click(CharacterHit hit)
    {
        ReadHex();
        if (hit is not { Kind: CharacterHitKind.Picker, Part: ColorPickerPart.Hex }) BlurHex();
        switch (hit.Kind)
        {
            case CharacterHitKind.Category:
                Show((CharacterCategory)hit.Index);
                return false;
            case CharacterHitKind.Tile when hit.Index >= 0 && hit.Index < view.Options.Count:
                if (view.Options[hit.Index].InTheWay(view.Draft) != null) return false;
                view.Pieces.Remember(view.Draft);
                Change(view.With(view.Options[hit.Index]));
                return false;
            case CharacterHitKind.ScarRegion:
                view.Region = (ScarRegion)hit.Index;
                Show(CharacterCategory.Scars);
                return false;
            case CharacterHitKind.ClearScars:
                Change(view.Draft.WithoutScars());
                return false;
            case CharacterHitKind.EyeColors:
                ShareEyeColor(hit.Index == 0);
                return false;
            case CharacterHitKind.BodyType or CharacterHitKind.Bust or CharacterHitKind.EyewearSide or CharacterHitKind.ClosedEye:
                Change(CharacterChoices.On(view.Draft, hit.Kind, hit.Index));
                return false;
            case CharacterHitKind.Part:
                view.WantsAccent = hit.Index == 1;
                ShowColor();
                return false;
            case CharacterHitKind.DefaultColor:
                Change(view.InOwnColors());
                return false;
            case CharacterHitKind.Picker:
                ClickPicker(hit);
                return false;
            case CharacterHitKind.Randomize:
                view.Pieces.Remember(view.Draft);
                Change(RandomLook.Pick(random, view.Draft));
                return false;
            case CharacterHitKind.Reset:
                view.Pieces.Clear();
                view.LeftEye = null;
                Change(PlayerLook.Default);
                return false;
            case CharacterHitKind.Save:
                Save();
                return false;
            case CharacterHitKind.Back:
                return Leave();
            case CharacterHitKind.Discard:
                view.IsConfirming = false;
                view.Draft = view.Saved;
                return true;
            case CharacterHitKind.KeepEditing:
                view.IsConfirming = false;
                return false;
            default:
                return false;
        }
    }

    /// <summary>Escape: it closes the popup, else it is BACK. True when it leaves the page.</summary>
    public bool Escape()
    {
        if (view.IsConfirming)
        {
            view.IsConfirming = false;
            return false;
        }
        ReadHex();
        BlurHex();
        return Leave();
    }

    /// <summary>A pressed button on <paramref name="hit"/>: starts turning the preview, dragging the picker or the
    /// scrollbar.</summary>
    public void Press(CharacterHit hit, Vector2 point, Vector2 screen)
    {
        if (hit is { Kind: CharacterHitKind.Picker, Part: ColorPickerPart.Hex })
        {
            view.HexFocused = true;
            return;
        }
        ReadHex();
        BlurHex();
        _dragFrom = point;
        view.Drag = hit.Kind switch
        {
            CharacterHitKind.Preview or CharacterHitKind.Scrollbar => hit.Kind,
            CharacterHitKind.Picker when hit.Part is ColorPickerPart.Square or ColorPickerPart.Hue => hit.Kind,
            _ => CharacterHitKind.None,
        };
        // Held still, it stops turning already
        if (view.Drag == CharacterHitKind.Preview) view.Turntable.Turn(Vector2.Zero);
        if (view.Drag == CharacterHitKind.Picker && CharacterLayout.Picker(view, screen) is { } picker)
            view.Picker.Press(hit.Part, picker, point);
        if (view.Drag == CharacterHitKind.Scrollbar) GrabThumb(point, screen);
        DragTo(point, screen);
    }

    /// <summary>The pointer of a drag is now at <paramref name="point"/>, wherever that is.</summary>
    public void DragTo(Vector2 point, Vector2 screen)
    {
        switch (view.Drag)
        {
            case CharacterHitKind.Preview when point != _dragFrom:
                view.Turntable.Turn(point - _dragFrom);
                _dragFrom = point;
                break;
            case CharacterHitKind.Picker when CharacterLayout.Picker(view, screen) is { } picker:
                view.Picker.DragTo(picker, point);
                Paint(view.Picker.Color);
                break;
            case CharacterHitKind.Scrollbar:
                var list = CharacterLayout.List(view, screen);
                var track = CharacterLayout.ScrollTrack(view, screen);
                view.Scroll.JumpTo(ScrollList.OffsetForThumbStart(point.Y - _dragFrom.Y - track.Top, track.Size.Y,
                    list.ContentHeight, list.View.Size.Y, UiConfig.ScrollThumbMinLength));
                break;
        }
    }

    /// <summary>The button came up; whether it ended a drag, which is no click.</summary>
    public bool Release()
    {
        var dragged = view.Drag != CharacterHitKind.None;
        view.Drag = CharacterHitKind.None;
        view.Picker.EndDrag();
        return dragged;
    }

    /// <summary>The wheel at <paramref name="point"/>: zooms over the preview, scrolls over the tiles.</summary>
    public void Wheel(float notches, Vector2 point, Vector2 screen)
    {
        if (view.IsConfirming) return;
        if (CharacterLayout.Preview(screen).Contains(point)) view.Turntable.ZoomBy(notches);
        else if (CharacterLayout.IsOverList(point, view, screen)) Scroll(-notches * CharacterLayout.WheelStepRows, screen);
    }

    /// <summary>Scrolls the tiles by <paramref name="rows"/>, held at the list's ends.</summary>
    public void Scroll(float rows, Vector2 screen)
    {
        var list = CharacterLayout.List(view, screen);
        view.Scroll.EaseTo(list.Clamp(view.Scroll.Target + rows * list.RowHeight));
    }

    /// <summary>Takes what was typed in the hex field once it is a color; asked every frame.</summary>
    public void ReadHex()
    {
        if (view.Picker.ReadHex()) Paint(view.Picker.Color);
    }

    /// <summary>Takes the keyboard from the hex field, which then shows the picked color again.</summary>
    public void BlurHex()
    {
        if (!view.HexFocused) return;
        view.HexFocused = false;
        view.Picker.ShowHex();
    }

    private void ClickPicker(CharacterHit hit)
    {
        if (view.Part is not { } part) return;
        switch (hit.Part)
        {
            case ColorPickerPart.Before:
                Paint(view.PickedBefore(part));
                break;
            case ColorPickerPart.Preset:
                Paint(ColorPresets.Of(part)[hit.Index].Color);
                break;
            default:
                return;
        }
        ShowColor();
    }

    // One color for both eyes, or the left one in a color of its own: the one it had before, if it had one
    private void ShareEyeColor(bool shared)
    {
        var own = view.Draft.Picked(LookColor.LeftEye);
        if (shared == (own == null)) return;
        view.LeftEye = own ?? view.LeftEye;
        var look = CharacterChoices.On(view.Draft, CharacterHitKind.EyeColors, shared ? 0 : 1);
        Change(!shared && view.LeftEye is { } before ? look.With(LookColor.LeftEye, before) : look);
    }

    // Another look, with the picker on the color it gives the open tab's part. A style may have another name on another body
    private void Change(PlayerLook look)
    {
        var otherBody = look.Body != view.Draft.Body;
        view.Draft = look;
        if (otherBody && CharacterCategories.SlotOf(view.Category) != null)
            view.Options = CharacterCategories.OptionsOf(view.Category, look.Body);
        ShowColor();
    }

    // The edited part in a new color, or with null in the piece's own; picking exactly that one is the same. A beard in the
    // hair's color follows it, until it is given one of its own
    private void Paint(Rgba? color)
    {
        if (view.Part is not { } part) return;
        if (CharacterParts.HasOwnColor(part) && color == LookStyles.ColorOf(view.Draft.With(part, null), part)) color = null;
        var beardFollows = part == LookColor.Hair && view.Draft.Picked(LookColor.Beard) == view.Draft.Picked(LookColor.Hair);
        view.Draft = view.Draft.With(part, color);
        if (beardFollows) view.Draft = view.Draft.With(LookColor.Beard, color);
    }

    private void ShowColor()
    {
        if (view.Part is { } part) view.Picker.Set(LookStyles.ColorOf(view.Draft, part));
    }

    private void Save()
    {
        if (!view.IsChanged) return;
        save(view.Draft);
        view.Saved = view.Draft;
    }

    private bool Leave()
    {
        view.IsConfirming = view.IsChanged;
        return !view.IsConfirming;
    }

    // A press on the thumb holds it where it was grabbed; one beside it brings the thumb's middle under the pointer
    private void GrabThumb(Vector2 point, Vector2 screen)
    {
        var list = CharacterLayout.List(view, screen);
        if (ScrollbarLayout.Thumb(CharacterLayout.ScrollTrack(view, screen), list.ContentHeight, list.View.Size.Y,
                list.Clamp(view.Scroll.Shown)) is not { } thumb) return;
        _dragFrom = new Vector2(0f, thumb.Contains(point) ? point.Y - thumb.Top : thumb.Size.Y * 0.5f);
    }
}
