namespace VoxelEngine.WorldGen;

/// <summary>
/// The climate of a world column, a pure function of (x, z) (<see cref="TerrainGenerator"/>).
/// Ocean is a flooded basin selected by continentalness; the six land biomes sit on a temperature
/// x humidity grid (<see cref="BiomeClassifier.Classify"/>): Forest keeps the engine's original
/// rolling grass/dirt/stone terrain, Desert builds dunes of sand over sandstone, Taiga is a cold
/// spruce wood under snow, Frozen is a tundra of permafrost under snow over stone, with dead shrubs
/// and snags and occasional ice, and Steppe and Savanna are the dry grasslands between them. Every
/// selection comes from low-frequency noise fields, so regions are large and contiguous, and the
/// height and surface material blend across their borders rather than stepping. The ordinals
/// persist in imported column files (ColumnFileCodec) and index per-biome tables, so a new biome is
/// appended, never inserted.
/// </summary>
public enum Biome : byte
{
    Forest = 0,
    Desert = 1,
    Ocean = 2,
    Taiga = 3,
    Frozen = 4,

    /// <summary>Temperate and dry or semi-dry: an open grass plain with a dry tint, sparse trees,
    /// between the forest and both the desert and the tundra on the dry axis.</summary>
    Steppe = 5,

    /// <summary>Warm and semi-dry: a dry grassland with scattered trees, between the forest and the
    /// desert on the warm axis.</summary>
    Savanna = 6,

    /// <summary>The hottest, wettest corner of the climate: a lowland rainforest of very tall trees
    /// and heavy undergrowth over mud and shallow pools. Carved out of the warm, wet forest, so it
    /// borders forest, savanna and ocean, never desert or snow.</summary>
    Jungle = 7,

    /// <summary>Dynamic volcanic province: rocky ash and cinder around rare owned calderas.</summary>
    Charred = 8,

    /// <summary>Dynamic temperate or warm wet lowland inside the wetland province: grass and mud hummocks between
    /// shallow pools at the sea level, under dark swamp oaks hung with moss (<see cref="Wetland"/>).</summary>
    Swamp = 9,

    /// <summary>Dynamic warm wet coast inside the wetland province: shallow water over mud with mud islets, a
    /// mangrove wood standing in it on prop roots (<see cref="Wetland"/>).</summary>
    Mangrove = 10,

    /// <summary>Dynamic wide beach: a stretch of warm or temperate sea coast opened into broad, nearly level sand with low
    /// dunes, coconut palms and shells (<see cref="Coast.WideBeaches"/>). The plain narrow shore stays the land biome's own.</summary>
    Beach = 11,
}
