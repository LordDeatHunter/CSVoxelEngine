using System;
using System.Collections.Generic;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The shape of a station room and its track, in a station's own frame (<see cref="RailNode.At"/>: along its track,
/// across it away from the platform). The room is <see cref="HalfLength"/> either way along and
/// <see cref="HalfDepth"/> either way across, <see cref="Height"/> air rows over the cell under the bed. The platform
/// is raised one cell on the near side; the main line runs down the middle from port to port
/// (<see cref="RailNode.Port"/>), and a through station (two lines or more, or an outpost's) has a passing siding
/// <see cref="SidingAcross"/> over, joined by switches at <see cref="SwitchAlong"/>. A terminus (a lone station with one
/// line) keeps only the main line from the line's port to a buffer stop short of its far wall, which is a rich ore face.
/// GL-free.
/// </summary>
public static class StationLayout
{
    /// <summary>Cells either way along the track from the center column.</summary>
    public const int HalfLength = 20;

    /// <summary>Cells either way across the track from the center column.</summary>
    public const int HalfDepth = 5;

    /// <summary>Air rows over the cell under the bed (the beams the top row).</summary>
    public const int Height = 5;

    /// <summary>The platform's inner edge, across: cells at or under this offset are platform.</summary>
    public const int PlatformEdge = -2;

    /// <summary>Where the siding runs, across.</summary>
    public const int SidingAcross = 3;

    /// <summary>Where the switches onto the siding stand, along (either way).</summary>
    public const int SwitchAlong = 13;

    /// <summary>Where the siding's straight runs from and to, along (either way).</summary>
    public const int SidingAlong = 3;

    /// <summary>Where a terminus's track ends, along (on the side away from its line).</summary>
    public const int TerminusEnd = 10;

    /// <summary>The world box (x, z) a station's room covers.</summary>
    public static (int MinX, int MinZ, int MaxX, int MaxZ) Footprint(RailNode node)
    {
        var (ax, az) = node.Column(-HalfLength, -HalfDepth);
        var (bx, bz) = node.Column(HalfLength, HalfDepth);
        return (Math.Min(ax, bx), Math.Min(az, bz), Math.Max(ax, bx), Math.Max(az, bz));
    }

    /// <summary>Whether a station with this link mask is a terminus: a lone station with one line.</summary>
    public static bool IsTerminus(RailNode node, int links) => node.Outpost == null && RailNodes.Degree(links) == 1;

    /// <summary>The sides (+1 along, -1 against) the station's lines leave from.</summary>
    public static (bool Plus, bool Minus) PortsUsed(RailNode node, int links)
    {
        bool plus = false, minus = false;
        for (var k = 0; k < RailNodes.Neighbors.Length; k++)
        {
            if ((links & (1 << k)) == 0) continue;
            var (dx, dz) = RailNodes.Neighbors[k];
            if (RailNodes.Spot(node.CellX + dx, node.CellZ + dz) is not { } other) continue;
            if (RailLinks.PortSign(node, other) > 0) plus = true;
            else minus = true;
        }
        return (plus, minus);
    }

    /// <summary>The side a terminus's track runs toward its dead end: away from its one line.</summary>
    public static int DeadEndSign(RailNode node, int links) => PortsUsed(node, links).Plus ? -1 : 1;

    /// <summary>The station's own spans (its main line, its siding or its terminus run), with the cart left standing
    /// there when its hash rolls one.</summary>
    public static IEnumerable<GeneratedSpan> Spans(RailNode node, int links)
    {
        var alongYaw = node.AlongX ? 0f : MathF.PI / 2f;
        // A span's yaws follow its way of travel, from its start to its end
        GeneratedSpan Straight(float from, float to, float across = 0f, CartKind? cart = null)
        {
            var yaw = to >= from ? alongYaw : alongYaw + MathF.PI;
            return new GeneratedSpan(node.At(from, across), yaw, 0f, node.At(to, across), yaw, 0f, TrackLook.Old, cart);
        }

        var cart = CartOf(node, IsTerminus(node, links) ? RailTunnelConfig.TerminusCartChance : RailTunnelConfig.StationCartChance);
        if (IsTerminus(node, links))
        {
            var sign = -DeadEndSign(node, links);
            yield return Straight(sign * RailTunnelConfig.PortReach, sign * SidingAlong);
            yield return Straight(sign * SidingAlong, -sign * TerminusEnd, 0f, cart);
            yield break;
        }

        yield return Straight(-RailTunnelConfig.PortReach, -SwitchAlong);
        yield return Straight(-SwitchAlong, SwitchAlong);
        yield return Straight(SwitchAlong, RailTunnelConfig.PortReach);
        // The siding: an S-bend off each switch onto a straight run beside the main line
        yield return Straight(-SwitchAlong, -SidingAlong) with { End = node.At(-SidingAlong, SidingAcross) };
        yield return Straight(-SidingAlong, SidingAlong, SidingAcross, cart);
        yield return Straight(SidingAlong, SwitchAlong, SidingAcross) with { End = node.At(SwitchAlong, 0f) };
    }

    // The cart a station leaves standing, if its hash rolls one: plain, or now and then a chest cart
    private static CartKind? CartOf(RailNode node, float chance)
    {
        var hash = SplitMix64.Mix(node.Hash ^ 0x7A14UL);
        if (SplitMix64.Unit(hash, 0) >= chance) return null;
        return SplitMix64.Unit(hash, 1) < RailTunnelConfig.ChestCartShare ? CartKind.Chest : CartKind.Plain;
    }
}
