namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// What a garden mob is beyond its kind, place and health: how it was spawned, and what a save keeps of it
/// (<see cref="GardenMob.State"/>).
/// </summary>
/// <param name="Dormant">Whether it hides, waiting (a statue nobody woke, a bush); a kind that cannot hide ignores it.</param>
/// <param name="Face">The face a spitter bloom grows from.</param>
/// <param name="Harry">Whether a moss boar goes for whoever keeps farthest away or shoots, not for the nearest.</param>
/// <param name="HomeHeight">The body-center height a drift spore keeps to, or null for the height it stands at.</param>
public readonly record struct GardenMobState(bool Dormant = false, GardenFace Face = GardenFace.Floor, bool Harry = false,
    float? HomeHeight = null);
