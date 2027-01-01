using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One character as it is drawn: the body's texture painted for its <see cref="PlayerLook"/>, once more with the lids half
/// down and once shut from its first blink on, and the texture of every style that has a model. The meshes are shared by every figure
/// (<see cref="PlayerFigures"/>). Render thread only.</summary>
internal sealed class PlayerFigure : IDisposable
{
    /// <summary>The alpha under which a texel of a character is a hole. Above it, it is blended: a lens is clearer than the world's
    /// cutout textures may be.</summary>
    internal const float HoleAlpha = 0.1f;

    /// <summary>The meshes of a style's model by body part, the hair or eyewear that shows under a cap, and the cloth that hangs
    /// over the legs as it is worn.</summary>
    internal sealed record StyleMeshes(Dictionary<string, Mesh> Parts, Mesh? UnderCap, PlayerRig.RigPart? Cloth);

    /// <summary>A style's model in the look's color, with the mask its texture glows through (0 for one that does not).</summary>
    internal readonly record struct Layer(LookSlot Slot, StyleMeshes Meshes, uint Texture, uint GlowMask);

    private readonly GL _gl;
    private readonly PlayerRig _body;
    private readonly TorsoShape _shape;
    private readonly Mesh _torso;
    private readonly List<SkirtMesh> _skirts = [];
    private readonly bool _srgb;
    private readonly int _wearer;
    private readonly bool _blinks;
    private readonly Action? _glStateChanged;

    // The body's texture by its lids, 0 for those not painted yet
    private readonly uint[] _skins = new uint[Enum.GetValues<EyeLids>().Length];
    private EyeLids _lids;

    // What the figure was built from
    private readonly PlayerLook _look;
    private readonly string? _eyewear;

    /// <summary>What the figure shows: the character's look, with what is worn on the eyes over it.</summary>
    internal PlayerLook Look { get; }

    /// <summary>Whether this is the figure of <paramref name="look"/> with <paramref name="eyewear"/> worn on its eyes.</summary>
    internal bool Is(PlayerLook look, string? eyewear) => _look.Equals(look) && _eyewear == eyewear;

    /// <summary>The body's texture, clothes included, with the eyes as <see cref="Drape"/> last left them.</summary>
    internal uint Skin => _skins[(int)_lids];

    /// <summary>The styles with a model of their own.</summary>
    internal Layer[] Layers { get; }

    /// <summary>The head and the hanging parts (<see cref="PlayerModel.HeadParts"/>) this character's styles have.</summary>
    internal string[] HeadParts { get; }

    /// <param name="wearer">The wearer's key, which its blinks come from.</param>
    /// <param name="eyewear">What it wears on its eyes in place of its own eyewear (<see cref="ArmorLook.Eyewear"/>), or null.</param>
    /// <param name="glStateChanged">Called after a blink's texture was made, which binds it on whatever unit is live.</param>
    internal PlayerFigure(GL gl, PlayerRig body, int wearer, PlayerLook look, string? eyewear, Func<TorsoShape, Mesh> torsoOf,
        Func<LookStyle, PlayerLook, StyleMeshes> meshesOf, bool srgb, Action? glStateChanged)
    {
        _gl = gl;
        _body = body;
        _look = look;
        _eyewear = eyewear;
        look = look.WearingEyewear(eyewear);
        _shape = TorsoShape.Of(look);
        _torso = torsoOf(_shape);
        Look = look;
        _srgb = srgb;
        _wearer = wearer;
        _blinks = LookStyles.Of(look, LookSlot.Eyes).Lids != null;
        _glStateChanged = glStateChanged;
        _skins[(int)EyeLids.Open] = PaintSkin(EyeLids.Open);
        var layers = new List<Layer>();
        var scars = ScarPaint.Of(look);
        foreach (var slot in PlayerLook.Slots)
        {
            var style = LookStyles.Of(look, slot);
            if (style.Model is not { } model) continue;
            var meshes = meshesOf(style, look);
            if (meshes.Parts.Count == 0) continue;
            var (color, accent) = LookStyles.ColorsOf(look, slot);
            var texture = LookTint.Apply(model.TexturePixels, color, accent);
            if (slot == LookSlot.Nose) texture = scars?.CarryOnto(model, texture) ?? texture;
            var uploaded = TextureLoader.Upload(gl, texture, model.TextureWidth, model.TextureHeight, srgb);
            var mask = 0u;
            if (style.Glow > 0f)
            {
                mask = TextureLoader.Upload(gl, LookTint.AccentMask(model.TexturePixels), model.TextureWidth, model.TextureHeight, srgb: false);
                EmissiveTextures.Register(uploaded, mask, style.Glow);
            }
            layers.Add(new Layer(slot, WithOwnSkirt(meshes), uploaded, mask));
        }
        Layers = [.. layers];
        HeadParts = Array.FindAll(PlayerModel.HeadParts, part => part == "Head" || layers.Exists(layer => layer.Meshes.Parts.ContainsKey(part)));
    }

    private uint PaintSkin(EyeLids lids) =>
        TextureLoader.Upload(_gl, LookSkin.Paint(_body, Look, lids), _body.TextureWidth, _body.TextureHeight, _srgb);

    // The eyes at the moment of the pose; those of the dead do not blink
    private void Blink(PlayerModel model)
    {
        _lids = _blinks && model.DeathFall <= 0f ? EyeBlink.At(model.PoseTime, _wearer) : EyeLids.Open;
        if (Skin != 0) return;
        _skins[(int)_lids] = PaintSkin(_lids);
        _glStateChanged?.Invoke();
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
    /// <paramref name="armor"/>, over the body (a skirt over the legs, hair and a beard before the chest) and
    /// sets the eyes of that moment. Every pass calls it before it binds <see cref="Skin"/> and draws the parts; one that does not shows the
    /// cloth and the lids as they last were, at first over straight legs.</summary>
    internal void Drape(PlayerModel model, float pitchDeg, ArmorLook armor)
    {
        Blink(model);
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
        foreach (var skin in _skins)
            if (skin != 0) _gl.DeleteTexture(skin);
        foreach (var layer in Layers)
        {
            EmissiveTextures.Forget(layer.Texture);
            _gl.DeleteTexture(layer.Texture);
            if (layer.GlowMask != 0) _gl.DeleteTexture(layer.GlowMask);
        }
    }
}
