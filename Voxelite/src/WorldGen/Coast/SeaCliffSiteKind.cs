namespace VoxelEngine.WorldGen.Coast;

/// <summary>What a sea cliff site (<see cref="SeaCliffSite"/>) cuts into the face; each site rolls one.</summary>
internal enum SeaCliffSiteKind : byte
{
    /// <summary>No site in the cell.</summary>
    None,

    /// <summary>A headland finger of land reaching out to sea, a hanging arch through it near its end.</summary>
    Arch,

    /// <summary>A grotto: a low mouth at the waterline, a winding flooded passage and a domed chamber, sometimes a
    /// skylight shaft over it.</summary>
    SeaCave,

    /// <summary>A big open-fronted bite out of the cliff's foot under a deep overhanging roof, the floor rising inside
    /// to shallow water over rock shelves and boulders, a dry ledge along one side wall, a shallow shelf in front.</summary>
    CarveIn,

    /// <summary>A flooded passage under a rock arch through the cliff to a sheltered clearing open to the sky, a still
    /// pool at its inner end.</summary>
    Through,
}
