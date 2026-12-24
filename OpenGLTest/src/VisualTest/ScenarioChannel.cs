using System;
using System.IO;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.VisualTest;

/// <summary>
/// A scenario's <c>channel</c> step: the cast button held for the step's seconds while the view turns evenly from
/// where it looks onto the step's yaw and pitch, as a player sweeping a held spell does. With <c>parts</c> the staff
/// in hand first gets that spell bound to its selected slot (free, as in creative). A spell that charges is cast as a
/// tap whenever its pace allows, or with <c>charge</c> held that many seconds before each release. With <c>shots</c> it saves that
/// many consecutive frames (<c>NN-name-KK.png</c>) from <c>shotAt</c> seconds in, which is what shows whether a held
/// beam follows the view or jumps. With <c>sneak</c> the hold is a sneaking one: the circle is cast on yourself, once
/// per step, as a press does.
/// </summary>
internal sealed class ScenarioChannel
{
    private bool _running;
    private float _elapsed;
    private float _fromYaw;
    private float _fromPitch;
    private int _shotsTaken;
    private bool _pressed;

    /// <summary>Runs one frame of <paramref name="step"/>; true once its seconds have passed and the button is let go.</summary>
    internal bool Drive(World world, VisualStep step, int index, VisualScenario scenario, ScriptedKeyboard keys,
        double deltaTime, VisualDirector director)
    {
        if (!_running)
            Begin(world, step, index, scenario);

        _elapsed += (float)deltaTime;
        var t = MathUtils.Clamp01(_elapsed / step.Seconds);
        world.Camera.TestTeleport(world.Camera.Position,
            MathUtils.Lerp(_fromYaw, step.Yaw ?? _fromYaw, t), MathUtils.Lerp(_fromPitch, step.Pitch ?? _fromPitch, t));

        keys.ReleaseAll();
        world.RightClick.SetUseHeld(true);
        world.Update(deltaTime, keys);
        // The held button repeats its use; the cast's own pace refuses the ones that come too soon. A sneaking hold is
        // one press: a self cast never streams
        if (step.On) world.Camera.SetSneaking(true);
        if (!step.On || !_pressed)
            _pressed |= world.RightClick.TryUseOrBeginCharge(World.InteractionReach, out _);
        // A spell that charges is let go after the step's `charge` seconds: at once (a tap) without one
        if (world.RightClick.Charge.IsCharging && world.RightClick.Charge.HeldSeconds >= step.Charge)
            world.RightClick.Charge.Release();

        if (_shotsTaken < step.Shots && _elapsed >= step.ShotAt)
        {
            _shotsTaken++;
            director.RequestScreenshot(
                Path.Combine(scenario.OutputDir, $"{index + 1:D2}-{step.ShotName}-{_shotsTaken:D2}.png"), step.HideHud);
        }

        if (_elapsed < step.Seconds) return false;
        world.RightClick.Charge.Cancel();
        world.RightClick.SetUseHeld(false);
        if (step.On) world.Camera.SetSneaking(false);
        _running = false;
        return true;
    }

    private void Begin(World world, VisualStep step, int index, VisualScenario scenario)
    {
        _running = true;
        _elapsed = 0f;
        _shotsTaken = 0;
        _pressed = false;
        _fromYaw = world.Camera.Yaw;
        _fromPitch = world.Camera.Pitch;
        Log.WriteLine($"[visual] {index + 1}/{scenario.Steps.Count} channel {step.Seconds}s");
        var slot = HeldStaff.SelectedSlot(world.Inventory);
        if (step.Text is { } text)
        {
            if (!SpellCircle.TryParse(text, out var circle) || slot < 0
                || HeldCircles.TryBind(world.Inventory, slot, circle, creative: true) != CircleVerdict.Ok)
                throw new InvalidOperationException($"Step {index + 1} (channel): the circle '{text}' does not bind to the held staff.");
            return;
        }
        if (step.Parts.Length == 0) return;

        if (!SpellDesign.TryParse(step.Parts, out _, out var missing))
            throw new InvalidOperationException($"Step {index + 1} (channel): no spell part '{missing}'.");
        if (slot < 0 || !HeldStaff.TryBind(world.Inventory, slot, step.Parts, creative: true))
            throw new InvalidOperationException(
                $"Step {index + 1} (channel): '{string.Join(", ", step.Parts)}' does not bind to the held staff.");
    }
}
