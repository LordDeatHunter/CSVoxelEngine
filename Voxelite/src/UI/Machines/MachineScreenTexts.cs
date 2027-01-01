using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Machines;

/// <summary>The small texts of a machine's screen. GL-free.</summary>
public static class MachineScreenTexts
{
    /// <summary>What a machine that holds nothing says of it.</summary>
    public static string Idle(MachineKind kind) => kind switch
    {
        MachineKind.Assemble => "Crafts from the chests at its PULL sides",
        MachineKind.Crush => "Nothing to crush",
        MachineKind.Saw => "Nothing to saw",
        MachineKind.Wash => "Nothing to wash",
        MachineKind.Coil => "Nothing to wind",
        _ => "Nothing to cut",
    };

    /// <summary>A recipe in one line: what it makes, of what.</summary>
    public static string Describe(MachineRecipe recipe)
    {
        var parts = recipe.Ingredients is { } needs ? needs.Select(n => (Id: n.AcceptedIds[0], n.Count))
            : recipe.Mix ?? [(recipe.InputIds[0], recipe.InputCount)];
        return $"{recipe.ResultCount} {Inventory.DisplayName(recipe.ResultId)}: "
               + string.Join(", ", parts.Select(p => $"{p.Count} {Inventory.DisplayName(p.Id)}"));
    }
}
