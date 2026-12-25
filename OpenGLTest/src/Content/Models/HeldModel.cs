using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using StbImageSharp;
using VoxelEngine.Player;

namespace VoxelEngine.Content.Models;

/// <summary>
/// The 3D shape an item is drawn as in the world (in a hand, thrown, dropped) while its sprite stays the
/// inventory icon: the elements of the Blockbench project its JSON <c>heldModel</c> names, with that
/// project's embedded skin. GL-free; <c>ItemMeshCache</c> builds the mesh.
///
/// The model stands in for the sprite in the sprite's own space, so everything that poses a sprite (the
/// item's <c>display</c>, a mob's held transform, a point-first throw) poses the model unchanged. It is
/// authored upright in Blockbench, tip toward +Y and centered on the origin, at 16 units to the block (one
/// block being the sprite's side), and <see cref="ToSpriteSpace"/> lays its +Y axis on the sprite's
/// (1, 1) diagonal, where every blade sprite has its tip.
/// </summary>
public sealed class HeldModel
{
    /// <summary>The turn from the authored model (tip toward +Y) to the sprite's space (tip toward +X+Y).</summary>
    public static readonly Matrix4x4 ToSpriteSpace = Matrix4x4.CreateRotationZ(-MathF.PI / 4f);

    /// <summary>Every element of the project, in model space (blocks), as one pivotless part.</summary>
    public PlayerRig.RigPart Part { get; private init; } = new();

    /// <summary>What the name of a group starts with whose elements are one petal of a blossom.</summary>
    public const string PetalPrefix = "petal_";

    /// <summary>The petals of the model's blossom, which open in the hand while the staff casts; empty for a model
    /// without one. <see cref="Part"/> has them too, closed.</summary>
    public IReadOnlyList<HeldPetal> Petals { get; private init; } = [];

    /// <summary>What <see cref="Part"/> has besides the <see cref="Petals"/>.</summary>
    public PlayerRig.RigPart Stem { get; private init; } = new();

    /// <summary>The name of the locator that marks a model's tip.</summary>
    public const string TipLocator = "tip";

    /// <summary>
    /// The model's tip in model space (blocks): where a fishing rod's line and a staff's magic leave it. It is the
    /// project's locator named <see cref="TipLocator"/>; a model without one has its tip on its own axis at its
    /// highest element top.
    /// </summary>
    public Vector3 Tip { get; private set; }

    /// <summary><see cref="Tip"/> in the sprite's space, the one a held item's matrix places
    /// (<see cref="HeldItemPose.SpriteMatrix"/>).</summary>
    public Vector3 TipInSpriteSpace => Vector3.Transform(Tip, ToSpriteSpace);

    /// <summary>Top-first RGBA skin the element faces sample.</summary>
    public byte[] TexturePixels { get; private init; } = [];
    public int TextureWidth { get; private init; }
    public int TextureHeight { get; private init; }

    /// <summary>What ends the name of a model's glow mask, in place of <c>.bbmodel</c>.</summary>
    public const string GlowMaskExtension = ".glow.png";

    /// <summary>
    /// Where the skin of a glowing item glows (RGBA, laid out like the skin, red channel): the project's namesake
    /// ending in <see cref="GlowMaskExtension"/> beside it. Without one, by its skin's brightness, squared, so its
    /// bright texels (an ember shard's core) glow fully and its dark ones (the crust) stay dark.
    /// </summary>
    public byte[] GlowMask { get; private init; } = [];

    /// <summary>
    /// Reads the project at <paramref name="path"/> (relative to the working directory, like an item's
    /// texture). It needs at least one element and an embedded or relative skin; groups only organize the
    /// file, their elements are flattened into one rigid shape, but for a blossom's petals (<see cref="PetalPrefix"/>),
    /// which are kept apart as well.
    /// </summary>
    public static HeldModel Load(string path)
    {
        var data = BbmodelLoader.Load(path, []);
        if (data.TexturePixels == null)
            throw new InvalidOperationException($"Model '{path}' has no texture: a held model needs its skin.");

        var stem = new PlayerRig.RigPart();
        var petals = new List<HeldPetal>();
        foreach (var (name, group) in data.Parts)
        {
            if (!name.StartsWith(PetalPrefix, StringComparison.Ordinal))
            {
                stem.Append(group, group.Pivot);
                continue;
            }
            var petal = new PlayerRig.RigPart();
            petal.Append(group, group.Pivot);
            petals.Add(new HeldPetal(petal, group.Pivot));
        }

        var model = new HeldModel
        {
            Stem = stem,
            Petals = petals,
            TexturePixels = data.TexturePixels,
            TextureWidth = data.TextureWidth,
            TextureHeight = data.TextureHeight,
            GlowMask = LoadGlowMask(path, data.TextureWidth, data.TextureHeight) ?? BrightnessMask(data.TexturePixels),
            Part = PlayerRig.Flatten(data),
        };
        if (model.Part.Cubes.Count == 0)
            throw new InvalidOperationException($"Model '{path}' has no elements.");
        var top = 0f;
        foreach (var element in model.Part.Cubes)
            top = MathF.Max(top, element.Max.Y);
        model.Tip = data.Locators.TryGetValue(TipLocator, out var tip) ? tip : new Vector3(0f, top, 0f);
        return model;
    }

    private static byte[]? LoadGlowMask(string modelPath, int width, int height)
    {
        var path = Path.ChangeExtension(modelPath, null) + GlowMaskExtension;
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        var mask = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        if (mask.Width != width || mask.Height != height)
            throw new InvalidOperationException(
                $"Glow mask '{path}' is {mask.Width}x{mask.Height} but its model's skin is {width}x{height}.");
        return mask.Data;
    }

    private static byte[] BrightnessMask(byte[] skin)
    {
        var mask = new byte[skin.Length];
        for (var i = 0; i < skin.Length; i += 4)
        {
            var brightest = Math.Max(skin[i], Math.Max(skin[i + 1], skin[i + 2]));
            mask[i] = mask[i + 1] = mask[i + 2] = (byte)(brightest * brightest / 255);
            mask[i + 3] = 255;
        }
        return mask;
    }
}
