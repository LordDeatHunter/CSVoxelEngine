using System.Collections.Generic;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// The "aspect learned" cards the HUD shows one after another, GL-free: each learned aspect waits its turn, is shown
/// for <see cref="ShowSeconds"/> and fades in and out at its ends.
/// </summary>
public sealed class LearnedToasts
{
    public const float ShowSeconds = 3.2f;
    public const float FadeSeconds = 0.35f;

    private readonly Queue<ArcanaOrb> _waiting = new();
    private float _age;

    /// <summary>The aspect on show, or null.</summary>
    public ArcanaOrb? Current { get; private set; }

    /// <summary>The shown card's alpha, 0..1.</summary>
    public float Alpha =>
        Current == null ? 0f : MathUtils.Clamp01(System.MathF.Min(_age, ShowSeconds - _age) / FadeSeconds);

    public void Push(ArcanaOrb orb) => _waiting.Enqueue(orb);

    public void Update(float deltaTime)
    {
        if (Current != null && (_age += deltaTime) >= ShowSeconds) Current = null;
        if (Current != null || !_waiting.TryDequeue(out var next)) return;
        Current = next;
        _age = 0f;
    }
}
