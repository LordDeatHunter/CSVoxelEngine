using System;
using System.Linq;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>The sky people's templates (<c>data/structures/sky_*.json</c>) by the part each plays in a site.</summary>
internal static class SkyHomeTemplates
{
    internal static readonly StructureTemplate Hall = Named("sky_hall");
    internal static readonly StructureTemplate Lodge = Named("sky_lodge");
    internal static readonly StructureTemplate CliffHouse = Named("sky_cliff_house");
    internal static readonly StructureTemplate Pavilion = Named("sky_pavilion");
    internal static readonly StructureTemplate Gate = Named("sky_gate");
    internal static readonly StructureTemplate Garden = Named("sky_garden");
    internal static readonly StructureTemplate Yard = Named("sky_yard");
    internal static readonly StructureTemplate Lantern = Named("sky_lantern");

    /// <summary>The small homes, one trade each: a hamlet holds each at most once, so one powered set at the most.</summary>
    internal static readonly StructureTemplate[] SmallHomes =
        [Named("sky_home_mill"), Named("sky_home_potter"), Named("sky_home_gardener"), Named("sky_home_tea")];

    private static StructureTemplate Named(string name) =>
        StructureRegistry.Of(StructureKind.SkyHome).FirstOrDefault(t => t.Name == name)
        ?? throw new InvalidOperationException($"The sky homes need the structure template '{name}'.");
}
