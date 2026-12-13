namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>The kind of one worldgen anomaly (<see cref="AnomalySites"/>): the single big form a site holds.</summary>
internal enum AnomalyKind : byte
{
    /// <summary>Grass-topped earth islands hovering over the land or a shallow coast, trees and all.</summary>
    FloatingIsland,

    /// <summary>One giant thick ledge cantilevered off a slope, its back buried in the hill.</summary>
    Overhang,

    /// <summary>A cluster of sheer, skinny dirt-and-stone posts.</summary>
    Pillars,

    /// <summary>A sky-high stone needle with up to two lesser ones.</summary>
    Needle,

    /// <summary>A sheer collapsed shaft punched deep into the ground, a ledge spiraling part way down its wall.</summary>
    Sinkhole,

    /// <summary>A narrow winding slot cut clean through a hill, most spanned by a natural bridge.</summary>
    SlotCanyon,

    /// <summary>Rocks of a wide flat cap on a narrow stem.</summary>
    MushroomRock,

    /// <summary>A domed hill with a hall inside, lit by an oculus in its crown and a doorway.</summary>
    HollowHill,
}
