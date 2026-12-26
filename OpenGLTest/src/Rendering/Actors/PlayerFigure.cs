using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One character as it is drawn: the body's texture painted for its <see cref="PlayerLook"/>, and the texture of every
/// style that has a model. The meshes are shared by every figure (<see cref="PlayerFigures"/>). Render thread only.</summary>
internal sealed class PlayerFigure : IDisposable
{
    /// <summary>The meshes of a style's model by body part, and the hair that shows under a cap.</summary>
    internal sealed record StyleMeshes(Dictionary<string, Mesh> Parts, Mesh? UnderCap);

    /// <summary>A style's model in the look's color.</summary>
    internal readonly record struct Layer(LookSlot Slot, StyleMeshes Meshes, uint Texture);

    private readonly GL _gl;

    /// <summary>What the figure was built from.</summary>
    internal PlayerLook Look { get; }

    /// <summary>The body's texture, clothes included.</summary>
    internal uint Skin { get; }

    /// <summary>The styles with a model of their own.</summary>
    internal Layer[] Layers { get; }

    internal PlayerFigure(GL gl, PlayerRig body, PlayerLook look, Func<LookStyle, StyleMeshes> meshesOf, bool srgb)
    {
        _gl = gl;
        Look = look;
        Skin = TextureLoader.Upload(gl, LookSkin.Paint(body, look), body.TextureWidth, body.TextureHeight, srgb);
        var layers = new List<Layer>();
        foreach (var slot in PlayerLook.Slots)
        {
            var style = LookStyles.Of(look, slot);
            if (style.Model is not { } model) continue;
            layers.Add(new Layer(slot, meshesOf(style), TextureLoader.Upload(gl,
                LookTint.Apply(model.TexturePixels, look.ColorOf(slot)), model.TextureWidth, model.TextureHeight, srgb)));
        }
        Layers = [.. layers];
    }

    /// <summary>What <paramref name="layer"/> shows on <paramref name="part"/> under <paramref name="armor"/>, null for nothing: a
    /// worn piece hides the clothes of the parts it covers and the hair but for what hangs out under it, never a beard.</summary>
    internal static Mesh? Shown(in Layer layer, string part, ArmorLook armor)
    {
        if (!layer.Meshes.Parts.TryGetValue(part, out var mesh)) return null;
        if (layer.Slot == LookSlot.Beard || !armor.Covers(part)) return mesh;
        return part == "Head" ? layer.Meshes.UnderCap : null;
    }

    public void Dispose()
    {
        _gl.DeleteTexture(Skin);
        foreach (var layer in Layers) _gl.DeleteTexture(layer.Texture);
    }
}
