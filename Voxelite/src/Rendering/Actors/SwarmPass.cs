using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Particles.Swarms;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation.Swarms;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// Draws the insects of the called swarms (<see cref="SwarmFlock"/>) into the entity pass, from the two models under
/// <c>models/swarm/</c> (<c>tools/generate-swarm-art.py</c>): one instanced draw for all scarabs and three for all locusts,
/// whose wings beat here. A swarm is lit as one, where its middle is. They cast no shadow. Render thread only.
/// </summary>
internal sealed class SwarmPass : IDisposable
{
    private const string BodyPart = "Body";
    private const string RightWing = "WingR";
    private const string LeftWing = "WingL";

    private readonly RenderManager _owner;
    private readonly GL _gl;
    private readonly PlayerRig _locust;
    private readonly PlayerRig _scarab;
    private readonly Dictionary<string, Mesh> _locustMeshes;
    private readonly Dictionary<string, Mesh> _scarabMeshes;
    private readonly uint _locustSkin;
    private readonly uint _scarabSkin;
    private readonly EntityInstanceBatch _batch = new();

    internal SwarmPass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        (_locust, _locustMeshes, _locustSkin) = Load("locust", [BodyPart, RightWing, LeftWing]);
        (_scarab, _scarabMeshes, _scarabSkin) = Load("scarab", [BodyPart]);
    }

    private (PlayerRig Rig, Dictionary<string, Mesh> Meshes, uint Skin) Load(string name, string[] parts)
    {
        var rig = PlayerRig.FromBbmodel(BbmodelLoader.Load(
            Path.Combine(ContentRegistry.AssetsRoot, "models", "swarm", name + ".bbmodel"), parts));
        return (rig, PlayerRig.BuildMeshes(_gl, rig),
            TextureLoader.Upload(_gl, rig.TexturePixels, rig.TextureWidth, rig.TextureHeight, srgb: true));
    }

    /// <summary>Draws every insect <paramref name="camera"/> can see, its wings where they are at <paramref name="now"/>.</summary>
    internal void Render(Camera camera, SwarmFlock? flock, double now)
    {
        if (flock == null || flock.Clouds.Count == 0) return;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        foreach (var cloud in flock.Clouds)
        {
            var light = _owner.LightAt(cloud.View.Position);
            foreach (var insect in cloud.Insects)
            {
                var reach = new Vector3(SwarmConfig.LocustSize);
                if (insect.Size <= 0f || !frustum.IntersectsAABB(insect.Position - reach, insect.Position + reach)) continue;
                if (cloud.View.Kind == SwarmKind.Scarab)
                {
                    AddPart(_scarab, _scarabMeshes, _scarabSkin, BodyPart, 0f, insect.Model(SwarmConfig.ScarabSize * insect.Size),
                        viewProj, light);
                    continue;
                }
                var model = insect.Model(SwarmConfig.LocustSize * insect.Size);
                var beat = (float)((now * SwarmConfig.LocustWingBeatsPerSecond + insect.Phase) % 1.0) * MathF.Tau;
                // They beat about a little above level
                var lift = 0.25f + MathF.Sin(beat) * SwarmConfig.LocustWingSwing;
                AddPart(_locust, _locustMeshes, _locustSkin, BodyPart, 0f, model, viewProj, light);
                AddPart(_locust, _locustMeshes, _locustSkin, RightWing, lift, model, viewProj, light);
                AddPart(_locust, _locustMeshes, _locustSkin, LeftWing, -lift, model, viewProj, light);
            }
        }
        _batch.DrawOnSkins(_owner);
    }

    // One part turned about its hinge along the body
    private void AddPart(PlayerRig rig, Dictionary<string, Mesh> meshes, uint skin, string part, float roll, in Matrix4x4 body,
        in Matrix4x4 viewProj, EntityLightSample light)
    {
        var model = Matrix4x4.CreateRotationZ(roll) * Matrix4x4.CreateTranslation(rig.Parts[part].Pivot) * body;
        _batch.Add(meshes[part], skin, glows: false, new EntityInstance
        {
            Model = model, Mvp = model * viewProj, LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f),
        });
    }

    /// <summary>Frees the meshes and the skins.</summary>
    public void Dispose()
    {
        foreach (var mesh in _locustMeshes.Values) mesh.Dispose();
        foreach (var mesh in _scarabMeshes.Values) mesh.Dispose();
        _gl.DeleteTexture(_locustSkin);
        _gl.DeleteTexture(_scarabSkin);
    }
}
