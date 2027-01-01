namespace VoxelEngine.WorldGen.Coast;

/// <summary>The shapes <see cref="CoastFeatures"/> stands in the shallow water off a coast.</summary>
internal enum CoastFeatureKind : byte
{
    /// <summary>A cluster of low rock mounds poking out of the water.</summary>
    Skerries,
    /// <summary>A tapering rock pillar under a soil cap whose rim hangs stone drips.</summary>
    Stack,
    /// <summary>Two rock legs joined by a capped span over an opening a boat passes through.</summary>
    Arch,
    /// <summary>A low dome of land: grass, sand, mud or frozen soil over a beach rim.</summary>
    Islet,
}
