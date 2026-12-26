using System.Numerics;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>What the arcana works reach of the world round them each tick: where their drops and sounds go and how the
/// item pipes' sides are set (which pipes carry a table's filled orbs off, <see cref="OrbOutput"/>).</summary>
public interface IArcanaWorksOutlet
{
    /// <summary>The item pipes' side roles and ports.</summary>
    SideRoles ItemPipeSides { get; }

    /// <summary>Drops <paramref name="count"/> of an item at an exact spot, tossed by <paramref name="hop"/> if given.</summary>
    void Drop(ushort id, Vector3 at, int count, Vector3? hop = null);

    /// <summary>Drops an item that carries its own data (a partial orb and its gas).</summary>
    void DropInstance(ItemStack stack, Vector3 at);

    /// <summary>Plays a sound group there.</summary>
    void Sound(string group, Vector3 at);
}
