using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// What a filled bucket shows over its base sprite (item JSON <c>fluidLayer</c>): the liquid, in one of three heights and
/// in its own colors. A look is an item frame, so every draw that knows the stack asks <see cref="FrameOf(ItemStack?)"/>:
/// frame 0 is a full bucket of <see cref="Ramp"/>, and each molten material adds its three heights. GL-free; the pixels
/// are <c>Graphics.FluidLayerSprites</c>'.
/// </summary>
/// <param name="Ramp">The colors of frame 0, darkest first; null keeps the ones the layer is drawn in.</param>
public sealed record FluidLayer(IReadOnlyList<Rgba>? Ramp)
{
    /// <summary>How many heights there are: under half full, from half, full.</summary>
    public const int Levels = 3;

    /// <summary>How many colors the layer is drawn in, which every ramp matches.</summary>
    public const int Shades = 4;

    /// <summary>How many looks there are.</summary>
    public static int FrameCount => 1 + ContentRegistry.MoltenMaterials.Count * Levels;

    /// <summary>The height (1..<see cref="Levels"/>) of a vessel <paramref name="fill01"/> full.</summary>
    public static int LevelOf(float fill01) => fill01 >= 1f ? Levels : fill01 >= 0.5f ? 2 : 1;

    /// <summary>The look of a vessel <paramref name="fill01"/> full of a molten material; 0 for an empty one.</summary>
    public static int FrameOf(byte materialId, float fill01) =>
        materialId == 0 || fill01 <= 0f ? 0 : (materialId - 1) * Levels + LevelOf(fill01);

    /// <summary>The look of a stack: 0 for anything whose own item says what is in it.</summary>
    public static int FrameOf(ItemStack? stack)
    {
        if (stack?.Item is not { FluidLayer: not null, CrucibleCapacityMl: > 0 and var capacity }) return 0;
        var contents = stack.Get<CrucibleComponent>();
        return FrameOf(contents.MostMoltenMaterial, contents.MoltenMl / (float)capacity);
    }

    /// <summary>The height and the colors a frame shows, and whether they glow by themselves when the item does.</summary>
    public (int Level, IReadOnlyList<Rgba>? Ramp, bool Glows) LookOf(int frame)
    {
        if (frame <= 0) return (Levels, Ramp, true);
        var material = ContentRegistry.MoltenMaterialById((byte)((frame - 1) / Levels + 1))
                       ?? throw new ArgumentOutOfRangeException(nameof(frame), frame, "no molten material has this look");
        return ((frame - 1) % Levels + 1, material.Ramp, material.Hot);
    }

    /// <summary>A ramp from its JSON numbers; throws unless it has <see cref="Shades"/> colors of three components.</summary>
    internal static IReadOnlyList<Rgba> ParseRamp(float[][] ramp, string path)
    {
        if (ramp.Length != Shades || ramp.Any(c => c is not { Length: 3 } || c.Any(v => !(v >= 0f && v <= 255f))))
            throw new InvalidOperationException($"'{path}' has a bad ramp: expected {Shades} colors of 3 components in 0..255, darkest first.");
        return [.. ramp.Select(c => new Rgba((byte)c[0], (byte)c[1], (byte)c[2]))];
    }
}
