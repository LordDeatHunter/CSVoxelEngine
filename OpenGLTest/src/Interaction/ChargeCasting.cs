using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Networking;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// The local player's side of charging a spell, a <see cref="RightClickAction"/> component; main thread only. The
/// input's press on a staff whose selected slot holds a circle that can be charged begins the charge
/// (<see cref="TryBegin"/>), letting the button go casts it at what the hold made (<see cref="Release"/>, a tap being
/// the plain cast), and a screen taking the button drops it (<see cref="Cancel"/>). A connected client tells its
/// server each of the three, and the server times the hold itself; in singleplayer the one
/// <see cref="HeldCharge"/> is the truth. <see cref="Update"/> drops a charge that can no longer be held.
/// </summary>
internal sealed class ChargeCasting(World world, bool clientMode)
{
    private PlayerContext Local => world.LocalPlayer.LocalContext();

    /// <summary>Whether the local player is charging a spell.</summary>
    internal bool IsCharging => Local.Charge.IsHeld;

    /// <summary>Whether a charge was dropped while the button stayed down: the hold does nothing more until it is let
    /// go, so a broken charge does not start again by itself.</summary>
    internal bool DroppedThisHold { get; private set; }

    /// <summary>Seconds the local charge has been held.</summary>
    internal double HeldSeconds => Local.Charge.HeldSeconds(world.Clock.Now);

    /// <summary>
    /// Begins charging <paramref name="slot"/> of the staff in <paramref name="player"/>'s hand when it holds a
    /// circle of a form that is not held, to be cast on the caster when <paramref name="onSelf"/>. False, changing
    /// nothing, for anything else (which is then cast at once).
    /// </summary>
    internal bool TryBegin(PlayerContext player, int slot, bool onSelf = false)
    {
        if (CircleCastRules.Prepare(player.Inventory, slot, out _, out var reading) != CastVerdict.Cast
            || !reading!.Chargeable)
            return false;
        if (player.Charge.IsHeld) return true;
        player.Charge.Begin(ChargeLook.Of(reading), player.Inventory.SelectedToolInstance, slot, world.Clock.Now,
            player.Health?.Health ?? 0, onSelf);
        if (clientMode)
            world.Intents.RaiseIntent(WorldIntent.ChargeStart(world.Camera.AimEye, world.Camera.LastAimDirection, slot, onSelf));
        return true;
    }

    /// <summary>The button was let go: casts the charged slot at the charge the hold made. Returns whether a spell
    /// was cast here (a client's is its prediction; its server times the hold and judges the cast).</summary>
    internal bool Release()
    {
        var player = Local;
        if (!player.Charge.IsHeld) return false;
        var slot = player.Charge.Slot;
        var onSelf = player.Charge.OnSelf;
        var level = SpellCharge.LevelOf(player.Charge.Release(world.Clock.Now));
        var verdict = world.Circles.CastFor(player, slot, world.Circles.LocalPacing, world.Clock.Now, 0, level, onSelf);
        var cast = verdict == CastVerdict.Cast;
        if (!cast) world.RightClick.Refusals.Refused(verdict, world.Hud.Toast);
        if (clientMode)
            world.Intents.RaiseIntent(WorldIntent.ChargeRelease(world.Camera.AimEye, world.Camera.LastAimDirection, slot));
        if (cast) world.LocalPlayer.CastSwing(onSelf);
        return cast;
    }

    /// <summary>Drops the charge without a cast (a screen took the button); a client tells its server.</summary>
    internal void Cancel()
    {
        var player = Local;
        if (!player.Charge.IsHeld) return;
        player.Charge.Drop();
        if (clientMode)
            world.Intents.RaiseIntent(WorldIntent.UseRelease(world.Camera.AimEye, world.Camera.LastAimDirection));
    }

    /// <summary>The button is up: the next press may charge again.</summary>
    internal void ButtonUp() => DroppedThisHold = false;

    /// <summary>One update: a charge whose staff or slot changed, whose caster died or was hit hard, or that was held
    /// too long is dropped (a server drops its own copy by the same rule).</summary>
    internal void Update()
    {
        var player = Local;
        if (player.Charge.Tick(player.Inventory, player.Health?.IsDead ?? false, player.Health?.Health ?? 0, world.Clock.Now))
            DroppedThisHold = true;
    }
}
