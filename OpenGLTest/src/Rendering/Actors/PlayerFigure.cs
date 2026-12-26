using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One character as it is drawn: the body's texture painted for its <see cref="PlayerLook"/>, and the texture of every
/// style that has a model. The meshes are shared by every figure (<see cref="PlayerFigures"/>). Render thread only.</summary>
internal sealed class PlayerFigure : IDisposable
{
    /// <summary>The alpha under which a texel of a character is a hole. Above it, it is blended: a lens is clearer than the world's
    /// cutout textures may be.</summary>
    internal const float HoleAlpha = 0.1f;

    /// <summary>The meshes of a style's model by body part, the hair or eyewear that shows under a cap, and the cloth that hangs
    /// over the legs as it is worn.</summary>
    internal sealed record StyleMeshes(Dictionary<string, Mesh> Parts, Mesh? UnderCap, PlayerRig.RigPart? Cloth);

    /// <summary>A style's model in the look's color.</summary>
    internal readonly record struct Layer(LookSlot Slot, StyleMeshes Meshes, uint Texture);

    private readonly GL _gl;
    private readonly PlayerRig _body;
    private readonly TorsoShape _shape;
    private readonly Mesh _torso;
    private readonly List<SkirtMesh> _skirts = [];

    /// <summary>What the figure was built from.</summary>
    internal PlayerLook Look { get; }

    /// <summary>The body's texture, clothes included.</summary>
    internal uint Skin { get; }

    /// <summary>The styles with a model of their own.</summary>
    internal Layer[] Layers { get; }

    /// <summary>The head and the hanging parts (<see cref="PlayerModel.HeadParts"/>) this character's styles have.</summary>
    internal string[] HeadParts { get; }

    internal PlayerFigure(GL gl, PlayerRig body, PlayerLook look, Func<TorsoShape, Mesh> torsoOf,
        Func<LookStyle, PlayerLook, StyleMeshes> meshesOf, bool srgb)
    {
        _gl = gl;
        _body = body;
        _shape = TorsoShape.Of(look);
        _torso = torsoOf(_shape);
        Look = look;
        Skin = TextureLoader.Upload(gl, LookSkin.Paint(body, look), body.TextureWidth, body.TextureHeight, srgb);
        var layers = new List<Layer>();
        foreach (var slot in PlayerLook.Slots)
        {
            var style = LookStyles.Of(look, slot);
            if (style.Model is not { } model) continue;
            var meshes = meshesOf(style, look);
            if (meshes.Parts.Count == 0) continue;
            var (color, accent) = LookStyles.ColorsOf(look, slot);
            layers.Add(new Layer(slot, WithOwnSkirt(meshes), TextureLoader.Upload(gl,
                LookTint.Apply(model.TexturePixels, color, accent), model.TextureWidth, model.TextureHeight, srgb)));
        }
        Layers = [.. layers];
        HeadParts = Array.FindAll(PlayerModel.HeadParts, part => part == "Head" || layers.Exists(layer => layer.Meshes.Parts.ContainsKey(part)));
    }

    // A skirt's cloth follows its wearer's legs, so it is the one mesh a figure does not share
    private StyleMeshes WithOwnSkirt(StyleMeshes shared)
    {
        if (shared.Cloth is not { } cloth) return shared;
        var skirt = new SkirtMesh(_gl, cloth);
        _skirts.Add(skirt);
        return shared with { Parts = new Dictionary<string, Mesh>(shared.Parts) { [SkirtDrape.Part] = skirt.Mesh } };
    }

    /// <summary>Lays what hangs loose on <paramref name="model"/>, looking at <paramref name="pitchDeg"/> in
    /// <paramref name="armor"/>, over the body: a skirt over the legs, hair and a beard before the chest. Every pass calls it
    /// before it draws the parts; one that does not shows the cloth as it was last laid, at first over straight legs.</summary>
    internal void Drape(PlayerModel model, float pitchDeg, ArmorLook armor)
    {
        model.TorsoShape = armor.Covers("Torso") ? default : _shape;
        if (_skirts.Count == 0) return;
        var drape = model.GetSkirtDrape(pitchDeg);
        foreach (var skirt in _skirts) skirt.Lay(_body, drape);
    }

    /// <summary>The torso under <paramref name="armor"/>: this character's own, or under a chest piece the one every piece is made
    /// to fit.</summary>
    internal Mesh Torso(ArmorLook armor, Mesh modeled) => armor.Covers("Torso") ? modeled : _torso;

    /// <summary>What <paramref name="layer"/> shows on <paramref name="part"/> under <paramref name="armor"/>, null for nothing:
    /// what <see cref="Shows"/>, and under a cap what of the hair hangs out below it, unless it is a hood, and what of the
    /// eyewear lies before the face, unless it hides that.</summary>
    internal static Mesh? Shown(in Layer layer, string part, ArmorLook armor)
    {
        if (!layer.Meshes.Parts.TryGetValue(part, out var mesh)) return null;
        if (Shows(layer.Slot, part, armor)) return mesh;
        var hidden = layer.Slot == LookSlot.Eyewear ? armor.HidesFace : armor.HidesHair;
        return part == "Head" && !hidden ? layer.Meshes.UnderCap : null;
    }

    /// <summary>Whether a style of <paramref name="slot"/> shows whole on <paramref name="part"/> under <paramref name="armor"/>: a
    /// worn piece hides the clothes, the hair and the eyewear of the parts it covers, never the features of the face, unless
    /// it hides the face (<see cref="ArmorLook.HidesFace"/>), and never a beard. Armor on the legs hides a skirt and the
    /// waistband that goes with the pants, and armor on the chest or the legs all that is worn round the waist. A hood (<see cref="ArmorLook.HidesHair"/>) hides hanging hair too.</summary>
    internal static bool Shows(LookSlot slot, string part, ArmorLook armor)
    {
        if (slot == LookSlot.Beard) return true;
        if (slot is LookSlot.Eyes or LookSlot.Nose or LookSlot.Mouth) return !armor.HidesFace;
        if (slot == LookSlot.Hair && armor.HidesHair) return false;
        if (slot == LookSlot.Waist) return !armor.Covers("Torso") && !armor.Covers("ThighL");
        var ofTheLegs = part == SkirtDrape.Part || slot == LookSlot.Pants && part == "Torso";
        return !armor.Covers(part) && !(ofTheLegs && armor.Covers("ThighL"));
    }

    public void Dispose()
    {
        foreach (var skirt in _skirts) skirt.Dispose();
        _gl.DeleteTexture(Skin);
        foreach (var layer in Layers) _gl.DeleteTexture(layer.Texture);
    }
}
