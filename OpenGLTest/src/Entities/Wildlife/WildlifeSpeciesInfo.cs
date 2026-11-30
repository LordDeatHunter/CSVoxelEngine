using System;
using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One species' row in <see cref="WildlifeSpecies"/>: its entity file name, how to build its <see cref="Animal"/>
/// (the type, the body center, whether it plays its spawn clip), its content contract (throws naming the model
/// file), its body height and half width, whether it flies or swims, and for a critter (one hit point, never
/// noticing anybody) the hours it keeps and the size of the group one spawn places.
/// </summary>
public sealed record WildlifeSpeciesInfo(
    string Name,
    Func<EntityType, Vector3, bool, Animal> Create,
    Action<EntityType> Validate,
    float Height,
    float HalfExtent,
    bool Flies = false,
    bool Swims = false,
    bool Critter = false,
    CritterHours Hours = CritterHours.Any,
    int GroupMin = 1,
    int GroupMax = 1);
