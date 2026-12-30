using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// What stands in an open barrel, an entity draw of the station pass: its liquid at the height it fills, the liquid a recipe
/// is making fading in over the one it soaks in, the soaking things afloat (the finished ones too, or on the floor of a dry
/// barrel) and the surface of a powder that rises with its count. Owns the eight-sided surface meshes; render thread only.
/// </summary>
internal sealed class BarrelPass(GL gl, RenderManager owner, StationPasses stations) : IDisposable
{
    private const float PieceSize = 0.34f;
    // How far off the middle a piece lies, and the most pieces drawn: four show there is a load of them
    private const float PieceSpread = 0.13f;
    private const int MaxPieces = 4;
    // One surface over another, so far apart that neither flickers through
    private const float SurfaceGap = 0.002f;

    private const int StainSteps = 8;

    private readonly Dictionary<(ushort Tile, Rgba Color, float Width), Mesh> _surfaces = [];

    /// <summary>Draws what is in the barrel standing in the cell.</summary>
    internal void Draw(Vector3 cell, BarrelManager.BarrelState state, Matrix4x4 viewProj, ref bool atlasBound)
    {
        var contents = state.Contents;
        if (contents.IsEmpty || state.Profile is not { } profile) return;
        var light = owner.LightAt(cell + new Vector3(0.5f, 1.2f, 0.5f));
        var top = profile.FloorY;
        if (contents.LiquidMl > 0)
        {
            top = HeightAt(profile, contents.LiquidMl / (float)profile.CapacityMl);
            DrawLiquids(cell, contents, profile, top, light, viewProj, ref atlasBound);
        }
        foreach (var stack in contents.Items)
            if (profile.StoreOf(stack.Id) is { FillTile: { } tile } store)
            {
                top = HeightAt(profile, stack.Count / (float)store.Cap);
                DrawSurface(TextureAtlas.TileOf(tile), Rgba.White, cell, profile.Width, top, 1f, light, viewProj, ref atlasBound);
            }

        var piece = 0;
        foreach (var stack in contents.Items)
            if (profile.StoreOf(stack.Id) is not { FillTile: not null })
                for (var i = 0; i < stack.Count && piece < MaxPieces; i++, piece++)
                    DrawPiece(stack.Id, piece, cell + new Vector3(0.5f, top + 2f * SurfaceGap, 0.5f), light, viewProj, ref atlasBound);
    }

    private static float HeightAt(BarrelProfile profile, float fill01) =>
        profile.FloorY + (profile.BrimY - profile.FloorY) * Math.Clamp(fill01, 0f, 1f);

    // Each liquid over the ones before it, as opaque as its share of them all. One that another takes over is stained its
    // color first: blue under a half clear brown would read as purple
    private void DrawLiquids(Vector3 cell, in BarrelContents contents, BarrelProfile profile, float height, EntityLightSample light,
        Matrix4x4 viewProj, ref bool atlasBound)
    {
        var liquids = new List<BarrelLiquid>(contents.Liquids.Count + 1);
        foreach (var fill in contents.Liquids) liquids.Add(fill.Liquid);
        if (BarrelRules.Running(contents) is { ResultId: 0 } making && !liquids.Contains(making.ResultLiquid)) liquids.Add(making.ResultLiquid);

        var under = 0f;
        for (var i = 0; i < liquids.Count; i++)
        {
            var share = BarrelRules.Look01(contents, liquids[i]);
            if (share <= 0f) continue;
            var lift = under > 0f ? SurfaceGap : 0f;
            under += share;
            var over = i + 1 < liquids.Count ? liquids[i + 1] : default;
            var tint = Tint(liquids[i]) * Stain(over, BarrelRules.Look01(contents, over));
            DrawSurface(liquids[i].Molten?.Tile ?? TextureAtlas.TileOf("water_still"), Rgba.FromFloat(tint.X, tint.Y, tint.Z), cell,
                profile.Width, height + lift, share / under, light, viewProj, ref atlasBound);
        }
    }

    // The tint is authored in sRGB and multiplies the decoded tile, so decode it too
    private static Vector3 Tint(BarrelLiquid liquid)
    {
        if (liquid.Molten is not { } molten) return Vector3.One;
        var color = molten.Color.ToVector4();
        return ColorSpace.SrgbToLinear(new Vector3(color.X, color.Y, color.Z));
    }

    // In steps, as every tint is a mesh of its own
    private static Vector3 Stain(BarrelLiquid by, float share)
    {
        if (by.Molten is not { Ramp: { Count: > 0 } ramp }) return Vector3.One;
        var color = ramp[^1].ToVector4();
        var hue = ColorSpace.SrgbToLinear(new Vector3(color.X, color.Y, color.Z) / MathF.Max(color.X, MathF.Max(color.Y, color.Z)));
        return Vector3.Lerp(Vector3.One, hue, MathF.Ceiling(MathF.Min(1f, 2f * share) * StainSteps) / StainSteps);
    }

    private void DrawSurface(ushort tile, Rgba color, Vector3 cell, float width, float height, float alpha, EntityLightSample light,
        Matrix4x4 viewProj, ref bool atlasBound)
    {
        stations.BindAtlas(ref atlasBound);
        if (!_surfaces.TryGetValue((tile, color, width), out var mesh))
            _surfaces[(tile, color, width)] = mesh = Primitives.CreateFlatOctagon(gl, width, color, tile);
        var model = Matrix4x4.CreateTranslation(cell + new Vector3(0.5f, height, 0.5f));
        owner.SetDrawUniforms(model, model * viewProj, alpha, light);
        mesh.Render();
    }

    // The pieces lie round the middle, each turned its own way
    private void DrawPiece(ushort id, int piece, Vector3 middle, EntityLightSample light, Matrix4x4 viewProj, ref bool atlasBound)
    {
        if (stations.BindStationMesh(id, ref atlasBound) is not { } mesh) return;
        var around = MathF.PI * (0.25f + 0.5f * piece + (piece % 2 == 0 ? 0f : 0.12f));
        var at = middle + new Vector3(MathF.Cos(around) * PieceSpread, piece * SurfaceGap, MathF.Sin(around) * PieceSpread);
        var turn = 0.7f + 2.1f * piece;
        var pose = ItemRegistry.IsItem(id)
            ? SpritePose.LyingFaceUp(turn) * Matrix4x4.CreateTranslation(at + new Vector3(0f, SpritePose.RestingLift(PieceSize), 0f))
            : Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(at + new Vector3(0f, PieceSize * 0.5f, 0f));
        var placed = Matrix4x4.CreateScale(PieceSize) * pose;
        owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
        mesh.Render();
    }

    public void Dispose()
    {
        foreach (var mesh in _surfaces.Values) mesh.Dispose();
        _surfaces.Clear();
    }
}
