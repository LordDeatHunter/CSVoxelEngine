using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// The chests a tamed mount carries (<see cref="MountSpec.Chests"/>, <see cref="TameBond.Chests"/>): which animal a chest
/// screen's target means, who reaches it and who may open it, one rule for singleplayer, a server and a client's own early
/// close. Their contents live on the animal's bond alone, so wherever the animal goes (a save, a park, a death) they go once.
/// Main thread only.
/// </summary>
internal static class MountChests
{
    /// <summary>The living animal that carries chests <paramref name="id"/>, or null once they are off, it died or it left
    /// play.</summary>
    public static Animal? Find(IReadOnlyList<Animal> animals, int id)
    {
        if (id <= 0) return null;
        for (var i = 0; i < animals.Count; i++)
            if (animals[i] is { IsDying: false, IsDead: false, Bond: { } bond } animal && bond.ChestId == id)
                return animal;
        return null;
    }

    /// <summary>Whether a player at <paramref name="eye"/> reaches the chests of <paramref name="animal"/> within
    /// <paramref name="reach"/> of its body, plus a chest's slack.</summary>
    public static bool InReach(Animal animal, Vector3 eye, float reach) =>
        Vector3.Distance(eye, animal.Position) <= reach + animal.BodyHalfExtent + ChestAccess.ReachSlackBlocks;

    /// <summary>What chests <paramref name="id"/> hold for a player at <paramref name="eye"/>, or null when they are gone or
    /// out of reach.</summary>
    public static ChestState? Reach(World world, int id, Vector3 eye) =>
        Find(world.Populations.Wildlife, id) is { } animal && InReach(animal, eye, World.InteractionReach) ? animal.Bond!.Chests : null;

    /// <summary>Whether a look rests on the chests <paramref name="animal"/> carries; false without any.</summary>
    public static bool AimedAt(Animal animal, Vector3 eye, Vector3 direction) =>
        animal is { Bond.CarriesChests: true, Type.Mount.Chests: { } spec }
        && spec.AimedAt(animal.Feet, animal.Facing, eye, direction, TamingConfig.MountReachBlocks);
}
