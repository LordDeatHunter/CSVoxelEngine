using System;

namespace VoxelEngine.Player.Dodge;

/// <summary>
/// One player's dodge clock, GL-free: a slide to a side or back along the ground that lasts <see cref="CombatConfig.DodgeSeconds"/>,
/// through all of which no blow lands (<see cref="IsActive"/>, read by the hit paths), and then rests
/// <see cref="CombatConfig.DodgeCooldownSeconds"/> before the next may start. The local <see cref="Camera"/> owns one,
/// which its physics starts and moves the body by; a server keeps one per player, started by the client's
/// <see cref="Networking.NetIntentKind.Dodge"/> intent, so the invulnerability is judged where the blows are.
/// </summary>
public sealed class PlayerDodge
{
    // Seconds since the last dodge started; a fresh clock is long past any dodge
    private float _elapsed = float.PositiveInfinity;

    /// <summary>The direction of the dodge in progress, or of the last one.</summary>
    public DodgeDirection Direction { get; private set; }

    /// <summary>How many dodges have started, ever: a reader compares it with the count it saw last to play each once.</summary>
    public int Count { get; private set; }

    /// <summary>Whether a dodge is in progress: the body is carried along it and no blow lands.</summary>
    public bool IsActive => _elapsed < CombatConfig.DodgeSeconds;

    /// <summary>How far through the dodge the body is, 0 as it starts to 1 once it is over (also with none in progress).</summary>
    public float Progress => IsActive ? _elapsed / CombatConfig.DodgeSeconds : 1f;

    /// <summary>Whether the last dodge and its rest are over, so another may start.</summary>
    public bool IsReady => _elapsed >= CombatConfig.DodgeSeconds + CombatConfig.DodgeCooldownSeconds;

    /// <summary>
    /// Starts a dodge toward <paramref name="direction"/> when the last one has rested and <paramref name="stamina"/>
    /// pays <see cref="CombatConfig.DodgeCost"/> (free when <paramref name="free"/> or with no pool: a server, which
    /// leaves the cost to its client). Returns whether it started.
    /// </summary>
    public bool TryStart(DodgeDirection direction, PlayerStamina? stamina, bool free)
    {
        if (!IsReady) return false;
        if (stamina?.TrySpend(CombatConfig.DodgeCost, free) == false) return false;
        Direction = direction;
        _elapsed = 0f;
        Count++;
        return true;
    }

    /// <summary>Advances the clock by <paramref name="deltaTime"/> seconds.</summary>
    public void Update(float deltaTime) => _elapsed += Math.Max(0f, deltaTime);
}
