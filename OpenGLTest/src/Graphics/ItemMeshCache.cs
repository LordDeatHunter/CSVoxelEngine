using System;
using System.Collections.Generic;
using System.IO;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Rendering;
using VoxelEngine.UI;

namespace VoxelEngine.Graphics;

/// <summary>
/// Lazily built extruded-sprite meshes plus their GL textures, one per <see cref="Item"/>.
/// Mirrors <see cref="BlockCubeCache"/>: the world drop pass and (later) any other item draw
/// share one copy. Everything here is created on first sight from the main thread, where GL
/// calls are legal.
/// </summary>
public class ItemMeshCache : IDisposable
{
    private readonly GL _gl;
    private readonly Dictionary<ushort, (Mesh Mesh, Dictionary<int, uint> Textures)> _entries = new();
    private readonly Dictionary<ushort, (Mesh Mesh, uint Texture)> _models = new();
    // The flight models of the items that fly as one (Item.ThrowModel)
    private readonly Dictionary<ushort, (Mesh Mesh, uint Texture)> _throwModels = new();
    // The burning looks of the items a throw lights (ExplosiveProfile.LitTexture)
    private readonly Dictionary<ushort, (Mesh Mesh, uint Texture)> _lit = new();
    // The held models with a blossom, taken apart: the stem and each petal, sharing the whole model's skin
    private readonly Dictionary<ushort, (Mesh Stem, Mesh[] Petals)> _blossoms = new();
    // The block models of the items carried as one (Item.HandModel), which sample the block atlas
    private readonly Dictionary<ushort, Mesh> _blockModels = new();
    private readonly uint _blockAtlas;
    // The emissive masks this cache uploaded beside its glowing items' textures (RegisterGlow)
    private readonly List<uint> _masks = [];
    private static readonly byte[] WhiteTexel = [255, 255, 255, 255];

    /// <param name="gl">The GL context the meshes and textures are created on.</param>
    /// <param name="srgb">Upload every texture this cache builds as <c>SRGB8_ALPHA8</c>, for
    /// item meshes drawn in the lit (tonemapped) world; the UI reads <see cref="IsSrgb"/> to
    /// re-encode them for the gamma framebuffer.</param>
    /// <param name="blockAtlas">The block texture array a block model samples, which <see cref="TryGetShape"/> hands
    /// back for an item carried as a block model (<see cref="Item.HandModel"/>); 0 where nothing draws one in a
    /// hand (the UI's icons), which keeps such an item its sprite.</param>
    public ItemMeshCache(GL gl, bool srgb = false, uint blockAtlas = 0)
    {
        _gl = gl;
        IsSrgb = srgb;
        _blockAtlas = blockAtlas;
    }

    /// <summary>Whether every texture this cache builds is sRGB-encoded (decoded to linear on
    /// sampling). Per cache, since every texture it builds shares the flag.</summary>
    public bool IsSrgb { get; }

    /// <summary>
    /// Raised after this cache has uploaded a texture, i.e. after it has bound (and unbound) a
    /// Texture2DArray on whatever texture unit happened to be active. Textures are built lazily,
    /// on first sight of an item frame, which means this can fire in the middle of a render pass;
    /// <c>RenderManager</c> wires it to <c>TextureUnits.InvalidateTextureUnits</c>, the texture-unit
    /// cache's reset, so that clobbering is recorded rather than merely survived by luck
    /// (PERF_TODO R5). Null by default - nothing here needs it.
    /// </summary>
    internal Action? GlStateChanged { get; set; }

    /// <summary>The mesh and texture for an item id, or false for non-item ids.</summary>
    public bool TryGet(ushort itemId, out Mesh mesh, out uint texture) =>
        TryGetFrame(itemId, 0, out mesh, out texture);

    /// <summary>
    /// What an item is drawn as in the world (held, thrown, dropped): its <see cref="Item.HeldModel"/> with
    /// that model's skin when it has one, otherwise the sprite of <see cref="TryGetFrame"/>. Icons and the
    /// flat sprites lying in stations keep asking for the sprite, and so does the copy <paramref name="inHand"/>
    /// (carried in a player's hand) of an item that keeps its sprite there (<see cref="Item.DrawnAsModel"/>). The
    /// copy in hand of an item carried as a block model (<see cref="Item.HandModel"/>) is that model, centered on
    /// the origin like the sprite, with the block atlas as its texture.
    /// </summary>
    public bool TryGetShape(ushort itemId, out Mesh mesh, out uint texture, int frame = 0, bool inHand = false)
    {
        if (inHand && _blockAtlas != 0 && ItemRegistry.TryGet(itemId)?.HandModel is { } baked)
        {
            if (!_blockModels.TryGetValue(itemId, out mesh!))
                _blockModels[itemId] = mesh = Primitives.CreateBlockModel(_gl, baked);
            texture = _blockAtlas;
            return true;
        }
        if (ItemRegistry.TryGet(itemId) is not { HeldModel: { } model } item || !item.DrawnAsModel(inHand))
            return TryGetFrame(itemId, frame, out mesh, out texture);

        if (!_models.TryGetValue(itemId, out var entry))
            _models[itemId] = entry = BuildModel(item, model);

        (mesh, texture) = entry;
        return true;
    }

    /// <summary>
    /// What a flying projectile of an item is drawn as: its flight model (<see cref="Item.ThrowModel"/>) with that
    /// model's skin when it has one, built once and shared by every copy in the air, otherwise what the item is
    /// everywhere else in the world (<see cref="TryGetShape"/>).
    /// </summary>
    public bool TryGetThrown(ushort itemId, out Mesh mesh, out uint texture)
    {
        if (ItemRegistry.TryGet(itemId) is not { ThrowModel: { } thrown } item)
            return TryGetShape(itemId, out mesh, out texture);

        if (!_throwModels.TryGetValue(itemId, out var entry))
            _throwModels[itemId] = entry = BuildModel(item, thrown.Shape);

        (mesh, texture) = entry;
        return true;
    }

    /// <summary>What a thrown explosive is drawn as while its fuse burns: the sprite its <see cref="Item.Explosive"/>
    /// names, extruded, with the spark glowing by the mask of the same name (<c>items_emissive/</c>). False for an item
    /// that is none.</summary>
    public bool TryGetLit(ushort itemId, out Mesh mesh, out uint texture)
    {
        mesh = null!;
        texture = 0;
        if (ItemRegistry.TryGet(itemId)?.Explosive?.LitTexture is not { } path) return false;
        if (!_lit.TryGetValue(itemId, out var entry))
        {
            var sprite = Load(path);
            entry = (Primitives.CreateExtrudedSprite(_gl, sprite.Data, sprite.Width, sprite.Height),
                TextureLoader.Upload(_gl, sprite.Data, sprite.Width, sprite.Height, IsSrgb));
            GlStateChanged?.Invoke();
            var mask = Load(Path.Combine("assets", "textures", "items_emissive", Path.GetFileName(path)));
            RegisterGlow(entry.Texture, mask.Data, mask.Width, mask.Height, ExplosionConfig.StickGlow);
            _lit[itemId] = entry;
        }

        (mesh, texture) = entry;
        return true;
    }

    /// <summary>
    /// The held model of an item with a blossom in pieces, for a hand that opens it: the stem and a mesh for each of
    /// <see cref="HeldModel.Petals"/>, in the space and with the texture of <see cref="TryGetShape"/>. The item must have
    /// a <paramref name="model"/> with petals.
    /// </summary>
    internal (Mesh Stem, Mesh[] Petals) Blossom(ushort itemId, HeldModel model)
    {
        if (_blossoms.TryGetValue(itemId, out var known)) return known;
        var petals = new Mesh[model.Petals.Count];
        for (var i = 0; i < petals.Length; i++)
            petals[i] = PlayerRig.BuildTransformedMesh(_gl, model.Petals[i].Part, HeldModel.ToSpriteSpace);
        return _blossoms[itemId] = (PlayerRig.BuildTransformedMesh(_gl, model.Stem, HeldModel.ToSpriteSpace), petals);
    }

    // A model's mesh, turned into the sprite's space, and its skin
    private (Mesh Mesh, uint Texture) BuildModel(Item item, HeldModel model)
    {
        var entry = (PlayerRig.BuildTransformedMesh(_gl, model.Part, HeldModel.ToSpriteSpace),
            TextureLoader.Upload(_gl, model.TexturePixels, model.TextureWidth, model.TextureHeight, IsSrgb));
        GlStateChanged?.Invoke();
        if (HotMetals.IsHot(item.Id)) EmissiveTextures.RegisterHot(entry.Item2);
        else if (IsSrgb && item.Emissive > 0f)
            RegisterGlow(entry.Item2, model.GlowMask, model.TextureWidth, model.TextureHeight, item.Emissive);
        return entry;
    }

    /// <summary>
    /// The extruded mesh plus the texture of one spritesheet frame, for items whose look
    /// changes over time (the held compass tracks its heading) or with what it holds (<see cref="FluidLayer"/>). Geometry is identical for
    /// every frame, so one mesh is shared and only the per-frame texture is cached.
    /// </summary>
    public bool TryGetFrame(ushort itemId, int frame, out Mesh mesh, out uint texture)
    {
        mesh = null!;
        texture = 0;
        if (ItemRegistry.TryGet(itemId) is not { } type)
            return false;

        var frames = type.FluidLayer != null ? FluidLayer.FrameCount : type.FrameCount;
        frame = Math.Clamp(frame, 0, Math.Max(0, frames - 1));
        if (!_entries.TryGetValue(itemId, out var entry))
        {
            entry = (BuildMesh(type, frame), new Dictionary<int, uint>());
            _entries[itemId] = entry;
        }

        mesh = entry.Mesh;
        if (!entry.Textures.TryGetValue(frame, out texture))
        {
            texture = BuildTexture(type, frame);
            entry.Textures[frame] = texture;
        }
        return true;
    }

    private Mesh BuildMesh(Item type, int frame)
    {
        var (pixels, width, height) = FramePixels(type, frame);
        return Primitives.CreateExtrudedSprite(_gl, pixels, width, height);
    }

    private uint BuildTexture(Item type, int frame)
    {
        var (pixels, width, height) = FramePixels(type, frame);
        var texture = TextureLoader.Upload(_gl, pixels, width, height, IsSrgb);
        // Upload bound and unbound a Texture2DArray on the live active unit; tell whoever is
        // tracking unit state. Only the texture path needs this - BuildMesh touches no unit.
        GlStateChanged?.Invoke();
        // A hot piece has a texture of its own beside its cold one's, which is what tells the world program apart the two
        if (HotMetals.IsHot(type.Id))
        {
            EmissiveTextures.RegisterHot(texture);
        }
        else if (type.Emissive > 0f)
        {
            var (mask, maskWidth, maskHeight) = type.FluidLayer != null
                ? FluidLayerSprites.Glow(type, frame)
                : type.EmissiveMaskPath is { } maskPath
                    ? FramePixels(type, frame, maskPath)
                    : (WhiteTexel, 1, 1);
            RegisterGlow(texture, mask, maskWidth, maskHeight, type.Emissive);
        }
        return texture;
    }

    // Uploads a glowing item's mask and registers its texture with EmissiveTextures, so a world draw
    // that binds the texture glows (RenderManager.SetDrawUniforms). Only the world's cache (the lit,
    // sRGB one) is drawn by the world program; the UI's icons never glow.
    private void RegisterGlow(uint texture, byte[] mask, int width, int height, float strength)
    {
        if (!IsSrgb || strength <= 0f) return;
        var maskTexture = TextureLoader.Upload(_gl, mask, width, height, srgb: false);
        GlStateChanged?.Invoke();
        _masks.Add(maskTexture);
        EmissiveTextures.Register(texture, maskTexture, strength);
    }

    // One cell of a spritesheet, or the whole texture for a plain sprite. The mesh it
    // extrudes is identical for every frame, so callers share it and vary only the texture.
    private static (byte[] Pixels, int Width, int Height) FramePixels(Item type, int frame) =>
        type.FluidLayer != null ? FluidLayerSprites.Compose(type, frame) : FramePixels(type, frame, type.TexturePath);

    // The same cell of another file laid out like the sprite (its emissive mask)
    private static (byte[] Pixels, int Width, int Height) FramePixels(Item type, int frame, string path)
    {
        var image = Load(path);
        if (type.Animation == ItemAnimationMode.None)
            return (image.Data, image.Width, image.Height);

        if (image.Width % type.SpriteCols != 0 || image.Height % type.SpriteRows != 0)
            throw new InvalidOperationException(
                $"Item '{type.TexturePath}' is {image.Width}x{image.Height} but its spritesheet is {type.SpriteCols}x{type.SpriteRows}: cells must divide the texture evenly.");
        var cellWidth = image.Width / type.SpriteCols;
        var cellHeight = image.Height / type.SpriteRows;
        return (TextureLoader.CropFrame(image.Data, image.Width, image.Height,
            type.SpriteCols, type.SpriteRows, frame), cellWidth, cellHeight);
    }

    private static ImageResult Load(string path)
    {
        using var stream = File.OpenRead(path);
        return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
    }

    public void Dispose()
    {
        foreach (var (mesh, textures) in _entries.Values)
        {
            mesh.Dispose();
            foreach (var texture in textures.Values)
            {
                EmissiveTextures.Forget(texture);
                _gl.DeleteTexture(texture);
            }
        }
        _entries.Clear();
        foreach (var models in new[] { _models, _throwModels, _lit })
        {
            foreach (var (mesh, texture) in models.Values)
            {
                mesh.Dispose();
                EmissiveTextures.Forget(texture);
                _gl.DeleteTexture(texture);
            }
            models.Clear();
        }
        foreach (var mesh in _blockModels.Values)
            mesh.Dispose();
        _blockModels.Clear();
        foreach (var (stem, petals) in _blossoms.Values)
        {
            stem.Dispose();
            foreach (var petal in petals) petal.Dispose();
        }
        _blossoms.Clear();
        foreach (var mask in _masks)
            _gl.DeleteTexture(mask);
        _masks.Clear();

        GC.SuppressFinalize(this);
    }
}
