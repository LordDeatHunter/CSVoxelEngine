using System.Numerics;

namespace VoxelEngine.Mires;

/// <summary>
/// One body's memory of the mire it is in, for what is heard and seen of it (<see cref="MireEffects"/>), GL-free: whether it
/// was in one last frame, and how far it has worked its way through since its last sound. Read from positions alone, so a
/// client's mirrored players and mobs stir a mire as the local body does. Main thread only.
/// </summary>
public sealed class MireTracker
{
    private bool _seeded;
    private bool _within;
    private Vector3 _last;
    private float _worked;

    /// <summary>One frame of the body at <paramref name="feet"/>: whether it just went in, or has worked
    /// <see cref="MireConfig.StirBlocks"/> through the mire since the last time this said so.</summary>
    public MireStir Step(bool within, Vector3 feet)
    {
        var entered = _seeded && within && !_within;
        _worked = within && _within ? _worked + Vector3.Distance(feet, _last) : 0f;
        _seeded = true;
        _within = within;
        _last = feet;
        if (entered) return MireStir.Entered;
        if (_worked < MireConfig.StirBlocks) return MireStir.None;
        _worked = 0f;
        return MireStir.Worked;
    }
}
