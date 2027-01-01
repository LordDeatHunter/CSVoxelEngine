using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.OrbTable;

namespace VoxelEngine.App;

/// <summary>The orb table screen's "how many?" popup: a ctrl-click on a stack of orbs asks how many to put on the table or
/// take off. Owned by <see cref="OrbTableInput"/>; main thread only.</summary>
internal sealed class OrbTableAmountInput(RenderManager renderManager, OrbTableInput table)
    : AmountMenuControl(renderManager, table.View.Amount)
{
    internal void Open(AmountPurpose purpose, OrbTableStack stack, Vector2 anchor) =>
        View.Open(purpose, stack.Id, -1, stack.Count, anchor);

    /// <summary>Every playing frame: the count follows what is really there, and a held slider knob the pointer.</summary>
    internal void Update(World world, Vector2? pointer)
    {
        if (View.IsOpen && View.SetAvailable(Available(world))) TrackSlider(pointer);
    }

    private int Available(World world)
    {
        if (View.Purpose == AmountPurpose.Deposit) return world.Inventory.CountFor(View.Id);
        if (table.View.Empties.Id == View.Id) return table.View.Empties.Count;
        foreach (var stack in table.View.Filled)
            if (stack.Id == View.Id) return stack.Count;
        return 0;
    }

    protected override void Move(World world, AmountPurpose purpose, ushort id, int chestSlot, int count) => table.Do(world,
        purpose == AmountPurpose.Deposit ? OrbTableMove.PutEmpties(id, count)
        : OrbTableManager.EmptyTierOf(id) > 0 ? OrbTableMove.TakeEmpties(count)
        : OrbTableMove.TakeFilled(id, count));
}
