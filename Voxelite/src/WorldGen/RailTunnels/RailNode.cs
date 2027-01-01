using System.Numerics;
using VoxelEngine.WorldGen.Outposts;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// Where a railway cell's station would stand (<see cref="RailNodes"/>): its center column (<see cref="X"/>,
/// <see cref="Z"/>) and bed row <see cref="BedY"/> (the track lies on the cell under it), the axis its track runs along
/// (<see cref="AlongX"/>: along X, else along Z), and the side its platform keeps: across the track toward
/// <see cref="Across"/> times -1, so a positive offset across is the siding's side. An outpost's station
/// (<see cref="Outpost"/> set) stands past the end of its gallery <see cref="Gallery"/>, its platform facing the hall.
/// Every field is a pure function of the cell and the seed.
/// </summary>
public sealed record RailNode(int CellX, int CellZ, int X, int BedY, int Z, bool AlongX, int AcrossSign, ulong Hash,
    OutpostSite? Outpost = null, int Gallery = -1)
{
    /// <summary>The unit step along the track.</summary>
    public Vector3 Along => AlongX ? Vector3.UnitX : Vector3.UnitZ;

    /// <summary>The unit step across the track, away from the platform.</summary>
    public Vector3 Across => AlongX ? new Vector3(0f, 0f, AcrossSign) : new Vector3(AcrossSign, 0f, 0f);

    /// <summary>The bed point at the middle of the center column.</summary>
    public Vector3 Center => new(X + 0.5f, BedY, Z + 0.5f);

    /// <summary>The bed point <paramref name="along"/> blocks along the track and <paramref name="across"/> across it.</summary>
    public Vector3 At(float along, float across) => Center + Along * along + Across * across;

    /// <summary>The world column <paramref name="along"/> cells along and <paramref name="across"/> cells across.</summary>
    public (int X, int Z) Column(int along, int across) => AlongX
        ? (X + along, Z + across * AcrossSign)
        : (X + across * AcrossSign, Z + along);

    /// <summary>The end of the track on side <paramref name="sign"/> (+1 along, -1 against), where lines attach.</summary>
    public Vector3 Port(int sign) => At(sign * RailTunnelConfig.PortReach, 0f);
}
