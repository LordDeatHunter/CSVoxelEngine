using VoxelEngine.Data;
using VoxelEngine.Simulation.Waystones;

namespace VoxelEngine.UI.Waystone;

/// <summary>The color a realm's tag (<see cref="WaystoneRealms.Tag"/>) is lettered in, in the waystone and waypoint
/// lists.</summary>
public static class RealmColors
{
    private static readonly Rgba Underground = new(196, 172, 136);
    private static readonly Rgba Sky = new(150, 205, 255);

    public static Rgba Of(WaystoneRealm realm) => realm switch
    {
        WaystoneRealm.Underground => Underground,
        WaystoneRealm.Hell => UiTheme.DangerRed,
        WaystoneRealm.Sky => Sky,
        _ => UiTheme.ReadyGreen,
    };
}
