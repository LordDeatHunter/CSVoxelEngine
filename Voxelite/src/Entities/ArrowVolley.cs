using VoxelEngine.Items;

namespace VoxelEngine.Entities;

/// <summary>
/// The arrows one draw of a bow shot together (<see cref="BowProfile.Arrows"/>): what they share in flight. A volley let
/// go at a full draw pins the first mob that two of its arrows strike (<see cref="Pins"/>).
/// </summary>
/// <param name="pin">What a full double hit does (<see cref="BowProfile.Pin"/>), or null for a volley that pins nothing:
/// a partial draw's, or a bow without a pin.</param>
internal sealed class ArrowVolley(VolleyPin? pin)
{
    private Mob? _struck;
    private bool _spent;

    /// <summary>
    /// Notes that one of its arrows struck <paramref name="mob"/> and returns the pin when that is the volley's second
    /// arrow in the same mob, else null. A volley pins once at most.
    /// </summary>
    public VolleyPin? Pins(Mob mob)
    {
        if (pin == null || _spent) return null;
        if (_struck != mob)
        {
            _struck ??= mob;
            return null;
        }
        _spent = true;
        return pin;
    }
}
