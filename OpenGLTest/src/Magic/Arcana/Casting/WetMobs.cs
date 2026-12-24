using System.Runtime.CompilerServices;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// Which mobs a soak left wet and until when, on the authoritative side: what a storm form asks before it jumps
/// (a wet mob carries it further). It holds no mob alive.
/// </summary>
internal sealed class WetMobs
{
    private readonly ConditionalWeakTable<Mob, StrongBox<double>> _until = new();

    /// <summary>Wets <paramref name="mob"/> until <paramref name="until"/> on the world's clock (a later mark wins).</summary>
    public void Mark(Mob mob, double until)
    {
        var box = _until.GetOrCreateValue(mob);
        if (until > box.Value) box.Value = until;
    }

    /// <summary>Whether <paramref name="mob"/> is still wet at <paramref name="now"/>.</summary>
    public bool IsWet(Mob mob, double now) => _until.TryGetValue(mob, out var box) && box.Value > now;
}
