using System;
using System.Collections.Generic;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The "spell discovered" flourish, GL-free: the spells the local player cast for the first time, shown one after
/// another for <see cref="CircleCastConfig.DiscoverySeconds"/> each. Singleplayer feeds it from the cast itself, a
/// client from the server's <see cref="Networking.NetMessage.SpellDiscovered"/>; the HUD draws <see cref="Current"/>.
/// </summary>
public sealed class SpellDiscoveries
{
    private readonly Queue<SpellReading> _waiting = new();

    /// <summary>The spell on show, or null.</summary>
    public SpellReading? Current { get; private set; }

    /// <summary>Seconds <see cref="Current"/> has been on show.</summary>
    public float Age { get; private set; }

    /// <summary>How opaque the card is: it fades in and out over <see cref="CircleCastConfig.DiscoveryFadeSeconds"/>.</summary>
    public float Alpha => Current == null
        ? 0f
        : MathUtils.Clamp01(MathF.Min(Age, CircleCastConfig.DiscoverySeconds - Age) / CircleCastConfig.DiscoveryFadeSeconds);

    /// <summary>Called when a spell comes on show (its sound).</summary>
    public Action<SpellReading>? Shown { get; set; }

    /// <summary>Queues <paramref name="reading"/> for its flourish.</summary>
    public void Show(SpellReading reading) => _waiting.Enqueue(reading);

    /// <summary>Ages the card and brings on the next.</summary>
    public void Update(float deltaTime)
    {
        if (Current != null && (Age += deltaTime) >= CircleCastConfig.DiscoverySeconds) Current = null;
        if (Current != null || !_waiting.TryDequeue(out var next)) return;
        Current = next;
        Age = 0f;
        Shown?.Invoke(next);
    }
}
