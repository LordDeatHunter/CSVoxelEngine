using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Steps;

/// <summary>
/// The popup a [?] on a crafting row opens: the steps to its item (<see cref="StepPlan"/>), kept up to date with what the
/// player holds, GL-free. It only explains; nothing in it makes or moves anything. What the player flipped a step to is
/// remembered until the world closes.
/// </summary>
public sealed class RecipeStepsView
{
    private readonly Dictionary<int, StepWay> _flips = new();
    private List<int> _watched = [];
    private int _stockSeen;
    private float _checkAt;

    /// <summary>The steps on show, or null while the popup is closed.</summary>
    public StepPlan? Plan { get; private set; }

    /// <summary>The item whose steps are asked for, 0 while the popup is closed.</summary>
    public ushort ItemId { get; private set; }

    public bool IsOpen => ItemId != 0;

    /// <summary>The steps' eased scroll.</summary>
    public SmoothScroll Scroll { get; } = new();

    /// <summary>Opens the steps to <paramref name="itemId"/>, or closes them when they are the ones on show.</summary>
    public void Toggle(ushort itemId)
    {
        var opens = ItemId != itemId;
        Close();
        if (opens) ItemId = itemId;
    }

    public void Close()
    {
        ItemId = 0;
        Plan = null;
        Scroll.JumpTo(0f);
    }

    /// <summary>Closes the popup and forgets every flip, as leaving a world does.</summary>
    public void Reset()
    {
        Close();
        _flips.Clear();
    }

    /// <summary>Turns step <paramref name="row"/> to the next way there is to its thing.</summary>
    public void Flip(int row)
    {
        if (Plan == null || row < 0 || row >= Plan.Rows.Count || Plan.Rows[row] is not { Way: { } way, Ways.Count: > 1 } step) return;
        var at = 0;
        while (step.Ways[at] != way) at++;
        _flips[step.Node] = step.Ways[(at + 1) % step.Ways.Count];
        Plan = null;
    }

    /// <summary>Works the steps out when the popup opened or a step was flipped, and again when the player's stock of
    /// anything on any road to the item changed.</summary>
    public void Refresh(Inventory inventory, float now)
    {
        if (!IsOpen) return;
        if (Plan != null && now < _checkAt && _checkAt - now <= UiConfig.StepsCheckSeconds) return;
        _checkAt = now + UiConfig.StepsCheckSeconds;
        if (Plan == null) _watched = StepResolver.Reachable(ItemId);
        var molten = MoltenIn(inventory);
        var stock = new HashCode();
        foreach (var node in _watched) stock.Add(StockOf(node));
        var seen = stock.ToHashCode();
        if (Plan != null && seen == _stockSeen) return;
        _stockSeen = seen;
        Plan = StepResolver.Resolve(ItemId, StockOf, _flips, inventory.CraftChoices);

        // A metal piece counts hot or cold, a molten metal in whatever vessel it is carried
        int StockOf(int node)
        {
            if (StepWay.IsMolten(node)) return molten.GetValueOrDefault(node);
            var id = (ushort)node;
            return inventory.CountFor(id) + (HotMetals.CanHeat(id) ? inventory.CountFor(HotMetals.HotOf(id)) : 0);
        }
    }

    private static Dictionary<int, int> MoltenIn(Inventory inventory) => inventory.Tools
        .SelectMany(tool => tool.Get<CrucibleComponent>().Metals)
        .GroupBy(metal => AspectMaking.MaterialBase + metal.MaterialId)
        .ToDictionary(g => g.Key, g => g.Sum(metal => metal.MoltenMl));
}
