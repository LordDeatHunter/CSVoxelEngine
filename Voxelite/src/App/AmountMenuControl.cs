using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Rendering;
using VoxelEngine.UI.AmountMenu;

namespace VoxelEngine.App;

/// <summary>
/// The mouse and keys of a "how many?" popup (<see cref="AmountMenuView"/>), whichever screen it is over: the slider, the
/// wheel, 1 / HALF / ALL, typed digits, CANCEL, a click outside and the confirm. What the confirmed count does is the
/// screen's (<see cref="Move"/>). Main thread only.
/// </summary>
internal abstract class AmountMenuControl(RenderManager renderManager, AmountMenuView view)
{
    // Shift + the wheel or PageUp/PageDown step this many units at once
    private const int BigStep = 10;

    protected AmountMenuView View { get; } = view;

    /// <summary>Whether the popup is up.</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Closes the popup without moving anything.</summary>
    internal virtual void Close() => View.Close();

    /// <summary>Moves the confirmed count; the popup is closed by then.</summary>
    protected abstract void Move(World world, AmountPurpose purpose, ushort id, int chestSlot, int count);

    /// <summary>A held slider knob follows the pointer (canvas units).</summary>
    protected void TrackSlider(Vector2? pointer)
    {
        if (View.SliderHeld && pointer is { } at)
            View.SetFraction(AmountMenuLayout.SliderFraction(at.X, View.Anchor, renderManager.Ui.ScreenSize));
    }

    /// <summary>Whether a click at <paramref name="window"/> would land on one of the popup's buttons (the click sounds).</summary>
    internal bool OverButton(Vector2 window) =>
        HitAt(window) is AmountMenuHit.One or AmountMenuHit.Half or AmountMenuHit.All or AmountMenuHit.Cancel
            or AmountMenuHit.Confirm;

    /// <summary>A left press: on the slider it grabs the knob there.</summary>
    internal void HandlePress(Vector2 window)
    {
        if (HitAt(window) != AmountMenuHit.Slider) return;
        View.SliderHeld = true;
        View.SetFraction(AmountMenuLayout.SliderFraction(renderManager.Ui.ToCanvas(window).X, View.Anchor,
            renderManager.Ui.ScreenSize));
    }

    /// <summary>A left release: a knob drag ends; otherwise the button under it acts, and outside the popup it cancels.</summary>
    internal void HandleRelease(Vector2 window)
    {
        if (View.SliderHeld)
        {
            View.SliderHeld = false;
            return;
        }
        Press(HitAt(window));
    }

    /// <summary>What a press of the popup's control <paramref name="hit"/> does (a click, or a scenario's press).</summary>
    internal void Press(AmountMenuHit hit)
    {
        switch (hit)
        {
            case AmountMenuHit.One:
                View.Set(1);
                break;
            case AmountMenuHit.Half:
                View.Set(View.Half);
                break;
            case AmountMenuHit.All:
                View.Set(View.Available);
                break;
            case AmountMenuHit.Confirm:
                Confirm();
                break;
            case AmountMenuHit.Cancel or AmountMenuHit.Outside:
                Close();
                break;
        }
    }

    /// <summary>The wheel's whole notches step the count, up for more; with shift held, ten at a time.</summary>
    internal void HandleScroll(int notches, bool shift)
    {
        if (notches != 0) View.Step(notches * (shift ? BigStep : 1));
    }

    /// <summary>A typed character goes into the count field (digits only).</summary>
    internal void Type(char c) => View.Type(c);

    /// <summary>A pressed key: Enter confirms, Backspace erases a digit, the arrows step by one, PageUp/PageDown by ten,
    /// Home and End pick one and all. Escape is the polled close's.</summary>
    internal void HandleKey(Key key)
    {
        switch (key)
        {
            case Key.Enter or Key.KeypadEnter:
                Confirm();
                break;
            case Key.Backspace:
                View.Erase();
                break;
            case Key.Up or Key.Right:
                View.Step(1);
                break;
            case Key.Down or Key.Left:
                View.Step(-1);
                break;
            case Key.PageUp:
                View.Step(BigStep);
                break;
            case Key.PageDown:
                View.Step(-BigStep);
                break;
            case Key.Home:
                View.Set(1);
                break;
            case Key.End:
                View.Set(View.Available);
                break;
        }
    }

    private void Confirm()
    {
        if (!View.IsOpen || Program.ActiveWorld is not { } world) return;
        var (purpose, id, slot, count) = (View.Purpose, View.Id, View.ChestSlot, View.Count);
        Close();
        Move(world, purpose, id, slot, count);
    }

    private AmountMenuHit HitAt(Vector2 window) => !View.IsOpen
        ? AmountMenuHit.Outside
        : AmountMenuLayout.HitAt(renderManager.Ui.ToCanvas(window), View.Anchor, renderManager.Ui.ScreenSize);
}
