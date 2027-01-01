using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Arcana.Casting.Charging;

/// <summary>
/// The charge one caster holds, GL-free, the charging twin of <see cref="Channels.HeldChannel"/>: it begins when the
/// cast button goes down on a spell that can be charged, grows with the clock of the side that owns it (the server's
/// for a connected player, so a client cannot claim a longer hold than it made) and ends with the release, which
/// casts, or with a drop, which does not: the staff or its selected slot changed, the caster died or was hit hard
/// enough (<see cref="SpellChargeConfig.InterruptDamage"/> between two ticks), the button was let go by a screen, or
/// it was held past <see cref="SpellChargeConfig.MaxHoldSeconds"/>.
/// </summary>
public sealed class HeldCharge
{
    private double _beganAt;
    private int _staffInstance;
    private int _slot = -1;
    private int _healthSeen;
    private ChargeLook _look;

    /// <summary>Whether a charge is held.</summary>
    public bool IsHeld => _look.IsHeld;

    /// <summary>Whether the charge will be cast on the caster itself (begun with a sneaking press).</summary>
    public bool OnSelf { get; private set; }

    /// <summary>The staff slot being charged; -1 for none.</summary>
    public int Slot => IsHeld ? _slot : -1;

    /// <summary>What the charge shows at <paramref name="now"/>; nothing while none is held.</summary>
    public ChargeLook Look(double now) => IsHeld ? _look with { Level = SpellCharge.LevelOf(now - _beganAt) } : default;

    /// <summary>Seconds the charge has been held at <paramref name="now"/>; 0 without one.</summary>
    public double HeldSeconds(double now) => IsHeld ? now - _beganAt : 0.0;

    /// <summary>Begins charging <paramref name="slot"/> of the staff with the tool instance
    /// <paramref name="staffInstance"/> at <paramref name="now"/>, the caster at <paramref name="health"/>, to be cast
    /// on the caster when <paramref name="onSelf"/>.</summary>
    internal void Begin(ChargeLook look, int staffInstance, int slot, double now, int health, bool onSelf = false)
    {
        OnSelf = onSelf;
        _look = look;
        _staffInstance = staffInstance;
        _slot = slot;
        _beganAt = now;
        _healthSeen = health;
    }

    /// <summary>Ends the charge without a cast.</summary>
    internal void Drop() => _look = default;

    /// <summary>Ends the charge for its cast and returns how long it was held; 0 without one.</summary>
    internal double Release(double now)
    {
        var held = HeldSeconds(now);
        Drop();
        return held;
    }

    /// <summary>Drops a charge that can no longer be held: the caster is <paramref name="dead"/>, its hand holds
    /// another staff (or none) or another slot of it, its health fell by a hard blow since the last tick, or the hold
    /// is too long. Returns whether it dropped one.</summary>
    internal bool Tick(Inventory inventory, bool dead, int health, double now)
    {
        if (!IsHeld) return false;
        var struck = _healthSeen - health >= SpellChargeConfig.InterruptDamage;
        _healthSeen = health;
        if (!dead && !struck && now - _beganAt <= SpellChargeConfig.MaxHoldSeconds
            && inventory.SelectedToolInstance == _staffInstance && HeldStaff.SelectedSlot(inventory) == _slot)
            return false;
        Drop();
        return true;
    }
}
