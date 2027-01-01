using System.Numerics;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>The arcana works' way into the world (<see cref="IArcanaWorksOutlet"/>): its drops, its sounds and its item
/// pipes. Owned by <see cref="ArcanaWorksInteraction"/>.</summary>
internal sealed class ArcanaWorksOutlet(World world) : IArcanaWorksOutlet
{
    public SideRoles ItemPipeSides => world.Stations.Pipes.Ports;

    public void Drop(ushort id, Vector3 at, int count, Vector3? hop = null) =>
        world.DropSpawner.SpawnAt(id, at, hop, count: count);

    public void DropInstance(ItemStack stack, Vector3 at) => world.DropSpawner.SpawnInstance(stack, at);

    public void Sound(string group, Vector3 at) => world.Sounds.PlayAt(group, at);
}
