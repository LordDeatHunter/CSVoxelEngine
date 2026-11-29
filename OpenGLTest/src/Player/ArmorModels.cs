using System;
using System.IO;
using VoxelEngine.Config;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Player;

/// <summary>
/// The Blockbench armor models (plans/INVENTORY.md I-3), GL-free: one per armor slot (<see cref="PathOf"/>), authored in the
/// player model's own space, each group named and pivoted like the rig part it covers (<see cref="ArmorLook.PartsOf"/>), so
/// a part's armor cubes ride that part's matrix. Each is drawn in its piece's color (<see cref="ArmorLook.ColorOf"/>)
/// multiplied over the model's own grayscale texture. Loaded once on first use; a model that cannot be read is logged and
/// stays missing, and the renderer falls back to the flat shell for its slot.
/// </summary>
public static class ArmorModels
{
    /// <summary>The model file of each armor slot, in slot order (head, chest, legs, feet, gloves).</summary>
    private static readonly string[] Paths =
    [
        "assets/models/armor/helmet.bbmodel",
        "assets/models/armor/chestplate.bbmodel",
        "assets/models/armor/leggings.bbmodel",
        "assets/models/armor/boots.bbmodel",
        "assets/models/armor/gloves.bbmodel",
    ];

    private static readonly PlayerRig?[] Rigs = new PlayerRig?[GearConfig.ArmorSlotCount];
    private static readonly bool[] Tried = new bool[GearConfig.ArmorSlotCount];

    /// <summary>The model file armor slot <paramref name="slot"/> draws with.</summary>
    public static string PathOf(int slot) => Paths[slot];

    /// <summary>The armor model of slot <paramref name="slot"/> as a rig (its parts and texture), or null when it could
    /// not be loaded.</summary>
    public static PlayerRig? RigOf(int slot)
    {
        if ((uint)slot >= Rigs.Length) return null;
        if (Tried[slot]) return Rigs[slot];
        Tried[slot] = true;
        try
        {
            var data = BbmodelLoader.Load(Paths[slot], ArmorLook.PartsOf(slot));
            if (data.TexturePixels == null)
                throw new InvalidOperationException("it has no texture");
            Rigs[slot] = PlayerRig.FromBbmodel(data);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.WriteLine($"Armor model '{Paths[slot]}' not used ({e.Message}); its slot draws the flat shell.");
        }
        return Rigs[slot];
    }
}
