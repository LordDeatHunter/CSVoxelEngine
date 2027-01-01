using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The chest draws. A chest has no geometry in its chunk's mesh: every chest cell a mesh recorded
/// (<see cref="Chunk.ChestCells"/>) is drawn here from its block's chest model, the shared one or its own
/// (<see cref="ChestModel.RigOf"/>), its base and its lid posed by what that chest's lid is doing (<see cref="ChestLids"/>)
/// and wearing the skin its block names (<c>chest.skin</c>), for the entity pass and the near shadow cascade. Owns the two
/// part meshes of each model and one texture per skin, built at load; content without a chest model means no meshes and no-op passes. Render
/// thread only.
/// </summary>
internal sealed class ChestPasses : IDisposable
{
    // How far past its chunk a chest can reach: an open lid swings out of its cell by less than this
    private const float ChunkMargin = 1f;

    private readonly GL _gl;
    private readonly RenderManager _owner;
    // What a chest block is drawn from
    private sealed record Look(PlayerRig Rig, Mesh Base, Mesh Lid, uint Skin);

    private readonly List<Mesh> _meshes = [];
    private readonly Dictionary<string, uint> _skins = new(StringComparer.Ordinal);
    // The look of each chest block by block id; null for every other block
    private readonly Look?[] _lookOfBlock = [];
    private readonly List<(Matrix4x4 Base, Matrix4x4 Lid, Look Look, Vector3 LightAt)> _draws = [];
    // The magnifying glass's gold (ChestConfig.FilterGold), decoded once: the world program blends in linear light
    private static readonly Vector3 Gold = ColorSpace.SrgbToLinear(ChestConfig.FilterGold);

    private TextureUnits Units => _owner.Units;

    internal ChestPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        if (!ChestModel.IsLoaded) return;

        var types = BlockType.ById;
        var models = new Dictionary<PlayerRig, Dictionary<string, Mesh>>(ReferenceEqualityComparer.Instance);
        _lookOfBlock = new Look?[types.Length];
        for (var id = 1; id < types.Length; id++)
        {
            if (types[id]?.Chest is not { } chest) continue;
            if (!_skins.TryGetValue(chest.Skin, out var texture))
            {
                // The block loader already checked the file exists (BlockSchemaParser.ParseChest)
                texture = TextureLoader.LoadFromFile(gl, ChestModel.SkinPath(ContentRegistry.AssetsRoot, chest.Skin),
                    srgb: true);
                _skins[chest.Skin] = texture;
            }
            var rig = ChestModel.RigOf(chest.Model);
            if (!models.TryGetValue(rig, out var parts))
            {
                models[rig] = parts = PlayerRig.BuildMeshes(gl, rig);
                _meshes.AddRange(parts.Values);
            }
            _lookOfBlock[id] = new Look(rig, parts[ChestModel.BasePart], parts[ChestModel.LidPart], texture);
        }
    }

    /// <summary>Draws the chests the camera can see into the entity pass, lid and all: those holding a match for a
    /// magnifying glass's <paramref name="filter"/> in its light-free gold, the others near it dimmed.</summary>
    internal void RenderChests(Camera camera, IReadOnlyList<Chunk> chestChunks, ChestLids lids, ChestFilter filter)
    {
        if (camera == null || _lookOfBlock.Length == 0) return;
        var viewProj = camera.GetViewProjection();
        if (Gather(chestChunks, lids, new Frustum(viewProj)) == 0) return;

        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror: false);
        // The eye adaptation brightens the finished frame in the dark; divided out, the gold stays the same there
        var gold = Gold / _owner.Lighting.EyeExposure;
        var bound = 0u;
        foreach (var (baseMatrix, lidMatrix, look, lightAt) in _draws)
        {
            if (look.Skin != bound)
            {
                Units.BindUnit(0, TextureTarget.Texture2DArray, look.Skin);
                bound = look.Skin;
            }
            // One sample per chest, shared by the base and the lid
            var light = _owner.LightAt(lightAt);
            var cell = lightAt.BlockCell();
            _owner.SetDrawFilter(new Vector4(gold, filter.GoldOf(cell, camera.Position)), filter.LitShareOf(cell, camera.Position));
            _owner.SetDrawUniforms(baseMatrix, baseMatrix * viewProj, 1f, light);
            look.Base.Render();
            _owner.SetDrawUniforms(lidMatrix, lidMatrix * viewProj, 1f, light);
            look.Lid.Render();
        }
        _owner.SetDrawFilter(Vector4.Zero, 1f);
        _owner.BindEntityTextures(mirror: false);
    }

    /// <summary>
    /// Draws the chests inside the near light box as shadow casters, each on its own skin (its texels would
    /// otherwise be alpha-tested against the atlas); the shadow program is already in use and the atlas goes back
    /// on unit 0 after them.
    /// </summary>
    internal void DrawCasters(IReadOnlyList<Chunk> chestChunks, ChestLids lids, Frustum lightFrustum,
        in Matrix4x4 lightViewProj)
    {
        if (_lookOfBlock.Length == 0) return;
        if (Gather(chestChunks, lids, lightFrustum) == 0) return;

        var bound = 0u;
        foreach (var (baseMatrix, lidMatrix, look, _) in _draws)
        {
            if (look.Skin != bound)
            {
                Units.BindUnit(0, TextureTarget.Texture2DArray, look.Skin);
                bound = look.Skin;
            }
            _owner.ShadowShader.SetUniform("uModel", baseMatrix);
            _owner.ShadowShader.SetUniform("uLightMVP", baseMatrix * lightViewProj);
            look.Base.Render();
            _owner.ShadowShader.SetUniform("uModel", lidMatrix);
            _owner.ShadowShader.SetUniform("uLightMVP", lidMatrix * lightViewProj);
            look.Lid.Render();
        }
        Units.BindUnit(0, TextureTarget.Texture2DArray, _owner.AtlasTexture);
    }

    // Fills _draws with every chest of the chunks that reach into the frustum: its two part matrices, its look
    // and the point its light is sampled at (the middle of its cell). A recorded cell that no longer holds a
    // chest (broken a moment ago, its chunk not yet remeshed) is skipped. Returns how many there are.
    private int Gather(IReadOnlyList<Chunk> chestChunks, ChestLids lids, Frustum frustum)
    {
        _draws.Clear();
        var margin = new Vector3(ChunkMargin);
        foreach (var chunk in chestChunks)
        {
            if (chunk.ChestCells is not { } cells) continue;
            var origin = chunk.Position * Chunk.Size;
            if (!frustum.IntersectsAABB(origin - margin, origin + new Vector3(Chunk.Size) + margin)) continue;

            foreach (var index in cells)
            {
                var local = Chunk.LocalOfIdx(index);
                int x = (int)local.X, y = (int)local.Y, z = (int)local.Z;
                var id = chunk.GetLocalBlock(x, y, z);
                if (id >= _lookOfBlock.Length || _lookOfBlock[id] is not { } look) continue;

                var cell = origin + local;
                var root = ChestModel.Root(cell, chunk.GetLocalState(x, y, z));
                var pose = lids.PoseAt((int)cell.X, (int)cell.Y, (int)cell.Z);
                _draws.Add((ChestModel.PartMatrix(look.Rig, ChestModel.BasePart, root, pose),
                    ChestModel.PartMatrix(look.Rig, ChestModel.LidPart, root, pose), look, cell + new Vector3(0.5f)));
            }
        }
        return _draws.Count;
    }

    /// <summary>Frees the part meshes and the skins.</summary>
    public void Dispose()
    {
        foreach (var mesh in _meshes)
            mesh.Dispose();
        foreach (var texture in _skins.Values)
            _gl.DeleteTexture(texture);
    }
}
