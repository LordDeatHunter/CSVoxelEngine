using System;

namespace VoxelEngine.WorldGen.Coast.Wrecks;

/// <summary>
/// The shape of half a wooden ship lying on a beach, asked point by point (<see cref="At"/>): a round-bilged hull that
/// narrows to its keel and to its stem (or its transom), broken off in jagged strakes at the other end with two bare ribs
/// standing out of the break, and a holed deck. Points come in the wreck's frame (along the hull, across it, up from the
/// sand) and are turned back through its pitch and roll into the ship's. A pure function of the site.
/// </summary>
internal readonly struct ShipHull
{
    // The bare ribs' stations, from the break
    private static readonly float[] Ribs = [-1.6f, 0.6f];

    private readonly bool _stern;
    private readonly ulong _hash;
    private readonly float _rollSin, _rollCos, _pitchSin, _pitchCos;

    internal ShipHull(ShipwreckSite site)
    {
        _stern = site.Stern;
        _hash = site.Hash;
        var roll = MathUtils.Lerp(ShipwreckConfig.MinRoll, ShipwreckConfig.MaxRoll, SplitMix64.Unit(_hash, 1));
        if (SplitMix64.Unit(_hash, 2) < 0.5f) roll = -roll;
        var pitch = MathUtils.Lerp(ShipwreckConfig.MinPitch, ShipwreckConfig.MaxPitch, SplitMix64.Unit(_hash, 3));
        (_rollSin, _rollCos) = MathF.SinCos(roll * MathF.PI / 180f);
        (_pitchSin, _pitchCos) = MathF.SinCos(pitch * MathF.PI / 180f);
    }

    /// <summary>What the ship is at a point <paramref name="along"/> the hull from its middle toward the whole end,
    /// <paramref name="across"/> it and <paramref name="up"/> from the sand's top.</summary>
    internal HullPart At(float along, float across, float up)
    {
        // Back through the pitch (the whole end lifted) and the roll
        var a = along * _pitchCos + up * _pitchSin;
        var h = up * _pitchCos - along * _pitchSin;
        var side = across * _rollCos + h * _rollSin;
        var v = h * _rollCos - across * _rollSin + ShipwreckConfig.Sunk;
        var t = a + ShipwreckConfig.Length * 0.5f;

        if (IsRib(t, side, v)) return HullPart.Timber;
        if (t < 0f || t > ShipwreckConfig.Length || v > RailAt(t)) return HullPart.Outside;
        var keel = KeelAt(t);
        if (MathF.Abs(side) < 0.6f && v > keel - 0.7f && v < keel + 0.5f) return HullPart.Timber;
        var beam = HalfBeamAt(t, v);
        if (MathF.Abs(side) > beam) return HullPart.Outside;

        const float plank = ShipwreckConfig.PlankThickness;
        var end = t > ShipwreckConfig.Length - plank;
        var hold = !end && v > keel + plank && MathF.Abs(side) < HalfBeamAt(t + plank * 0.6f, v) - plank;
        if (!hold) return Planking(t, side, v, keel);
        if (v < ShipwreckConfig.DeckHeight) return HullPart.Hold;
        if (v > ShipwreckConfig.DeckHeight + 0.5f) return HullPart.OverDeck;
        var broken = Roll(7, (int)MathF.Floor(t / 2f), (int)MathF.Floor(side / 1.5f)) < ShipwreckConfig.DeckHoleChance;
        return t < 4.2f + 2f * Roll(8, (int)MathF.Floor(side), 0) || broken ? HullPart.Hold : HullPart.Deck;
    }

    // The skin: each strake breaks off at its own length, and a plank here and there is gone above the sand
    private HullPart Planking(float t, float side, float v, float keel)
    {
        var strake = (int)MathF.Floor(v * 1.1f) * 2 + (side < 0f ? 1 : 0);
        if (t < 3.4f * Roll(5, strake, 0)) return HullPart.Outside;
        if (v > keel + 2f && t < ShipwreckConfig.Length - 2f
            && Roll(6, strake, (int)MathF.Floor(t / 2.5f)) < ShipwreckConfig.HoleChance) return HullPart.Outside;
        // Dark wales along the rail and the bilge
        var rail = RailAt(t);
        return v > rail - 0.9f || (v > 3.1f && v < 3.9f) ? HullPart.Timber : HullPart.Plank;
    }

    private bool IsRib(float t, float side, float v)
    {
        for (var i = 0; i < Ribs.Length; i++)
        {
            if (MathF.Abs(t - Ribs[i]) > 0.5f) continue;
            var top = ShipwreckConfig.Height * (0.55f + 0.4f * Roll(4, i, side < 0f ? 1 : 0));
            if (v < -0.4f || v > top) return false;
            var beam = HalfBeamAt(0f, v);
            return MathF.Abs(side) <= beam && (MathF.Abs(side) >= beam - 0.9f || v < 0.8f);
        }
        return false;
    }

    private float KeelAt(float t)
    {
        var way = Way(t);
        return (_stern ? 1.1f : 3.2f) * way * way * way;
    }

    // The rail's sheer: up toward the stem, higher still over the quarterdeck
    private float RailAt(float t)
    {
        var way = Way(t);
        var rail = ShipwreckConfig.Height + 1.3f * way * way;
        return _stern && t > ShipwreckConfig.Length * 0.62f ? rail + 1f : rail;
    }

    // Half the hull's width at a station and a height: full amidships, drawn in to the stem, rounded down to the keel
    private float HalfBeamAt(float t, float v)
    {
        var way = Way(t);
        var plan = _stern ? 1f - 0.3f * way * way : MathF.Pow(MathF.Max(0f, 1f - MathF.Pow(way, 2.3f)), 0.75f);
        var keel = KeelAt(t);
        var rise = MathUtils.Clamp01((v - keel) / (ShipwreckConfig.Height * 0.8f - keel));
        return ShipwreckConfig.HalfBeam * plan * MathF.Pow(rise, 0.5f);
    }

    private static float Way(float t) => MathUtils.Clamp01(t / ShipwreckConfig.Length);

    private float Roll(int salt, int a, int b) => SplitMix64.Unit(SplitMix64.Hash(a, b, (int)_hash ^ salt * 7919), 0);
}
