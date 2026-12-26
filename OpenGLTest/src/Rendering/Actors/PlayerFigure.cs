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
    /// <summary>A style's model in the look's color.</summary>
    internal readonly record struct Layer(LookSlot Slot, Dictionary<string, Mesh> Parts, uint Texture);

    private readonly GL _gl;

    /// <summary>What the figure was built from.</summary>
    internal PlayerLook Look { get; }

    /// <summary>The body's texture, clothes included.</summary>
    internal uint Skin { get; }

    /// <summary>The styles with a model of their own.</summary>
    internal Layer[] Layers { get; }

    /// <summary>The head and the hanging hair parts (<see cref="PlayerModel.HeadParts"/>) this character's styles have.</summary>
    internal string[] HeadParts { get; }

    internal PlayerFigure(GL gl, PlayerRig body, PlayerLook look, Func<LookStyle, Dictionary<string, Mesh>> meshesOf, bool srgb)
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
        HeadParts = Array.FindAll(PlayerModel.HeadParts, part => part == "Head" || layers.Exists(layer => layer.Parts.ContainsKey(part)));
    }

    /// <summary>Whether <paramref name="layer"/> shows on <paramref name="part"/> under <paramref name="armor"/>: a worn piece hides
    /// the clothes and the hair of the parts it covers, never a beard.</summary>
    internal static bool Shows(in Layer layer, string part, ArmorLook armor) => layer.Slot == LookSlot.Beard || !armor.Covers(part);

    public void Dispose()
    {
        _gl.DeleteTexture(Skin);
        foreach (var layer in Layers) _gl.DeleteTexture(layer.Texture);
    }
}
