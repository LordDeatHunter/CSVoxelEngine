namespace VoxelEngine.WorldGen.Karst;

/// <summary>
/// The islets of one karst cluster cell (<see cref="KarstIslets"/>): every one stands wholly in its water and keeps
/// open water between it and its neighbors. Immutable; <see cref="None"/> is a cell without a cluster.
/// </summary>
internal sealed class KarstCluster(KarstIslet[] islets)
{
    internal static readonly KarstCluster None = new([]);

    internal readonly KarstIslet[] Islets = islets;
}
