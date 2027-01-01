using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// Draws every glider held open overhead, the local player's and the remote ones alike, as its item's model
/// (<see cref="GlideProfile.Model"/>) in the frame the pose gives it (<see cref="PlayerModel.GetGliderMatrix"/>), and the
/// local one's shadow. Built and owned by <see cref="PlayerPasses"/>; render thread only.
/// </summary>
internal sealed class GliderPass(ModelMeshes models, RenderManager owner)
{
    /// <summary>One glider to draw: its model's matrix, the eye of the body under it (whose light it takes) and what it
    /// is.</summary>
    internal readonly record struct DrawnGlider(Matrix4x4 Frame, Vector3 Eye, GlideProfile Wing);

    /// <summary>Draws <paramref name="gliders"/>.</summary>
    internal void Render(Camera camera, IReadOnlyList<DrawnGlider> gliders)
    {
        if (camera == null || gliders.Count == 0) return;
        owner.WorldShader.Use();
        owner.BindWorldTextures();
        var viewProj = camera.GetViewProjection();
        foreach (var (frame, eye, wing) in gliders)
        {
            var leaf = models.Get(wing.Model);
            owner.Units.BindUnit(0, TextureTarget.Texture2DArray, leaf.Texture);
            owner.SetDrawUniforms(frame, frame * viewProj, 1f, owner.LightAt(eye));
            leaf.Mesh.Render();
        }
        owner.BindWorldTextures();
    }

    /// <summary>Draws the local player's open glider into the near shadow map, the shadow program bound. It leaves the
    /// glider's skin on unit 0, and draws nothing before the glider was first seen.</summary>
    internal void RenderShadow(Camera camera, PlayerModel player)
    {
        if (!player.Glide.IsShown || camera.Glide.Profile is not { } wing || !models.TryGet(wing.Model, out var leaf)) return;
        var frame = player.GetGliderMatrix(camera.Position, camera.PlayerYaw, 0f, camera.Pitch);
        owner.Units.BindUnit(0, TextureTarget.Texture2DArray, leaf.Texture);
        owner.ShadowShader.SetUniform("uModel", frame);
        owner.ShadowShader.SetUniform("uLightMVP", frame * owner.NearShadow.ViewProj);
        leaf.Mesh.Render();
    }
}
