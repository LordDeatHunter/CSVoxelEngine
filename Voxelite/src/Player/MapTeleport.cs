using System.Numerics;

namespace VoxelEngine.Player;

/// <summary>Where a right-click on the [M] map puts a creative player: the middle of the clicked column, its feet at the
/// height they were. One rule for singleplayer and the server, which land it through the <c>/tp</c> path. GL-free.</summary>
public static class MapTeleport
{
    /// <summary>The feet over block column (<paramref name="x"/>, <paramref name="z"/>) at the height
    /// <paramref name="feet"/> stand now.</summary>
    public static Vector3 FeetOver(int x, int z, Vector3 feet) => new(x + 0.5f, feet.Y, z + 0.5f);
}
