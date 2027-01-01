using System.Runtime.CompilerServices;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// Room on the stack for every island one box can yield (<see cref="SkyIslands.MaxIslandsPerBox"/>): what a caller of
/// <see cref="SkyIslands.CollectIslands(int, int, int, int, System.Span{SkyIsland}, int, int)"/> hands it as a span. An
/// island refers to its plan, so a plain <c>stackalloc</c> cannot hold one.
/// </summary>
[InlineArray(SkyIslands.MaxIslandsPerBox)]
public struct SkyIslandBuffer
{
    private SkyIsland _first;
}
