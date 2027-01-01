using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Rendering.Overlays.Book;
using VoxelEngine.Simulation.Building;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The big machines being built (<see cref="BuildingSite"/>) and the ghost of one about to be set down
/// (<see cref="SiteGhost"/>): the parts that are in as an entity draw of the station pass, what is still missing see-through
/// after the clouds (<see cref="GhostSweeps"/>). The site looked at shows its part with a choice as the one in hand, before
/// it is put in. Each look is meshed once (<see cref="SitePartGeometry"/>). Render thread only.
/// </summary>
internal sealed class BuildingSitePass(GL gl, RenderManager owner) : IDisposable
{
    private readonly Dictionary<SiteLook, (Mesh? Solid, Mesh? Missing)> _meshes = new();
    private readonly List<(Vector3 Cell, SiteLook Look)> _shown = [];

    /// <summary>Draws the solid parts of every site in view and remembers their looks for <see cref="RenderMissing"/>.
    /// <paramref name="aimed"/> is the cell looked at, if any.</summary>
    internal void RenderSolid(Camera camera, BuildingSiteManager sites, SiteGhost ghost, (int X, int Y, int Z)? aimed,
        Inventory inventory, Func<int, int, int, (ushort Id, byte State)> blockAt)
    {
        _shown.Clear();
        if (sites.All.Count == 0 && ghost.Plan == null) return;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        foreach (var (cell, site) in sites.All)
        {
            var at = new Vector3(cell.X, cell.Y, cell.Z);
            if (!StationPasses.InView(frustum, at)) continue;
            var (id, state) = blockAt(cell.X, cell.Y, cell.Z);
            if (!BuildingSiteManager.IsSite(id)) continue;
            _shown.Add((at, LookOf(site, state, aimed == cell ? inventory : null)));
        }
        if (ghost is { Recipe: { } recipe, Plan: { } plan })
            _shown.Add((plan.Main.Cell, LookOf(new BuildingSite(recipe), plan.Main.State, inventory)));

        owner.WorldShader.Use();
        owner.BindWorldTextures();
        foreach (var (at, look) in _shown)
        {
            if (MeshesOf(look).Solid is not { } mesh) continue;
            var model = Matrix4x4.CreateTranslation(at + new Vector3(0.5f));
            owner.SetDrawUniforms(model, model * viewProj, 1f, owner.LightAt(at + new Vector3(0.5f)));
            mesh.Render();
        }
    }

    /// <summary>Draws the missing parts of what <see cref="RenderSolid"/> found, the farthest first.</summary>
    internal void RenderMissing(Camera camera)
    {
        if (_shown.Count == 0) return;
        _shown.Sort((a, b) => Vector3.DistanceSquared(b.Cell, camera.Position).CompareTo(Vector3.DistanceSquared(a.Cell, camera.Position)));
        var viewProj = camera.GetViewProjection();
        foreach (var (at, look) in _shown)
        {
            if (MeshesOf(look).Missing is not { } mesh) continue;
            var light = owner.LightAt(at + new Vector3(0.5f));
            if (light.Block < HudConfig.GhostBlockLightFloor) light = new EntityLightSample(light.Sun, HudConfig.GhostBlockLightFloor, light.Tint);
            GhostSweeps.Draw(gl, owner, mesh, Matrix4x4.CreateTranslation(at + new Vector3(0.5f)), viewProj, light, GhostSweepStyle.Unbuilt);
        }
    }

    // The holder's own choice shows on the site they look at, as missing until it is put in
    private static SiteLook LookOf(BuildingSite site, byte state, Inventory? holder)
    {
        var parts = site.Recipe.Ingredients;
        var (units, choiceUnits) = (0, 0);
        ushort choice = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            var isIn = Math.Min(site.CountIn(i), parts[i].Count);
            if (parts[i].HasAlternatives)
            {
                choice = site.MemberIn(i);
                if (holder != null && SiteFill.HeldMember(holder, parts[i]) is not 0 and var held && held != choice)
                    (choice, isIn) = (held, 0);
                choiceUnits = isIn;
            }
            units += isIn;
        }
        return new SiteLook(site.Recipe, state, units, choice, choiceUnits);
    }

    private (Mesh? Solid, Mesh? Missing) MeshesOf(in SiteLook look)
    {
        if (_meshes.TryGetValue(look, out var meshes)) return meshes;
        var (solid, missing) = SitePartGeometry.Cut(look);
        meshes = (solid.Count > 0 ? Primitives.CreateBlockModel(gl, solid) : null,
            missing.Count > 0 ? Primitives.CreateBlockModel(gl, missing) : null);
        return _meshes[look] = meshes;
    }

    public void Dispose()
    {
        foreach (var (solid, missing) in _meshes.Values)
        {
            solid?.Dispose();
            missing?.Dispose();
        }
        _meshes.Clear();
    }
}
