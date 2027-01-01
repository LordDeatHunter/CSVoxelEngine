using VoxelEngine.WorldGen.Chambers;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// What the structures that dig or wall their own rooms underground (sealed ruins and waystone crypts, buried dungeons,
/// spider dens, outpost halls) ask of the chamber caves before they settle on a depth: whether a box of cells can meet a
/// chamber's rooms (<see cref="ChamberSite.Box"/>) or one of its passages. A room stamped into a chamber's air would hang
/// in it, stand on nothing or wall off the chamber's way through, so such a structure tries other depths of its own
/// column (<see cref="Depth"/>) and only gives up when none is clear. Conservative (boxes, not the carved shape) and a
/// pure function of the box and the seed; always clear in a world that digs no chambers, so those keep their sites.
/// </summary>
internal static class ChamberClearance
{
    /// <summary>How many depths a structure tries, its own hashed one first; only that one in a world without chambers,
    /// which so keeps every site exactly as it was (and which has no underground jungle either).</summary>
    internal static int Tries => ChamberCaves.Active || UnderJungleLand.Active ? 6 : 1;

    /// <summary>Whether any chamber's rooms or passages, or the underground jungle, can open a cell of the inclusive box, or a
    /// jungle shrine's way down lies in it.</summary>
    internal static bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ) =>
        UnderJungleLand.MayTouch(minX, minY, minZ, maxX, maxY, maxZ)
        || JungleShrinePlacement.Meets(minX, minY, minZ, maxX, maxY, maxZ)
        || (ChamberCaves.Active && ChamberSites.AnyTouches(new ChamberBox(minX, minY, minZ, maxX, maxY, maxZ)));

    /// <summary>
    /// The share (0..1) of a structure's depth range that try <paramref name="attempt"/> takes: the structure's own
    /// hashed share first (<paramref name="first"/>, so a site no chamber meets keeps exactly the depth it always had),
    /// then shares of its hash spread over the range.
    /// </summary>
    internal static float Depth(ulong hash, int attempt, float first) =>
        attempt == 0 ? first : SplitMix64.Unit(SplitMix64.Mix(hash ^ 0xC1EA4A9CUL), attempt);
}
