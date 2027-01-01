using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Tests.Support;

/// <summary>An <see cref="IArcanaWorksOutlet"/> that keeps what the arcana works drop, over the item pipe sides it is
/// given.</summary>
internal sealed class RecordingArcanaOutlet(SideRoles itemPipeSides) : IArcanaWorksOutlet
{
    private readonly List<(ushort Id, int Count)> _piles = [];

    public SideRoles ItemPipeSides => itemPipeSides;

    /// <summary>The items dropped that carry their own data.</summary>
    public List<ItemStack> Instances { get; } = [];

    /// <summary>How many of <paramref name="id"/> were dropped.</summary>
    public int CountOf(ushort id) => _piles.Where(p => p.Id == id).Sum(p => p.Count);

    public void Drop(ushort id, Vector3 at, int count, Vector3? hop = null) => _piles.Add((id, count));

    public void DropInstance(ItemStack stack, Vector3 at) => Instances.Add(stack);

    public void Sound(string group, Vector3 at)
    {
    }
}
