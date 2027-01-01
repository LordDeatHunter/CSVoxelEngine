using System.Collections.Generic;
using Silk.NET.OpenGL;
using VoxelEngine.Player;
using VoxelEngine.Whips;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// Draws the lash of every whip in hand (<see cref="WhipLashes"/>), the local player's and the remote ones' alike, as the
/// models its item names laid along it (<see cref="WhipShape"/>), and the local one's shadow; the handle is the held item
/// itself. Built and owned by <see cref="PlayerPasses"/>; render thread only.
/// </summary>
internal sealed class WhipPass(ModelMeshes models, RenderManager owner)
{
    private readonly List<WhipPiece> _pieces = [];

    /// <summary>Draws <paramref name="lashes"/>.</summary>
    internal void Render(Camera camera, IReadOnlyCollection<WhipLash> lashes)
    {
        if (camera == null || lashes.Count == 0) return;
        owner.WorldShader.Use();
        owner.BindWorldTextures();
        var viewProj = camera.GetViewProjection();
        foreach (var lash in lashes)
        {
            var light = owner.LightAt(lash.Eye);
            WhipShape.Lay(lash.Chain.Points, lash.Whip, camera.RenderEye, _pieces);
            string? bound = null;
            foreach (var (model, frame) in _pieces)
            {
                var drawn = models.Get(model);
                if (bound != model) owner.Units.BindUnit(0, TextureTarget.Texture2DArray, drawn.Texture);
                bound = model;
                owner.SetDrawUniforms(frame, frame * viewProj, 1f, light);
                drawn.Mesh.Render();
            }
        }
        owner.BindWorldTextures();
    }

    /// <summary>Draws the local player's <paramref name="lash"/> into the near shadow map, the shadow program bound. It
    /// leaves the lash's skin on unit 0, and draws nothing of a whip not seen before.</summary>
    internal void RenderShadow(Camera camera, WhipLash? lash)
    {
        if (lash == null) return;
        WhipShape.Lay(lash.Chain.Points, lash.Whip, camera.RenderEye, _pieces);
        string? bound = null;
        foreach (var (model, frame) in _pieces)
        {
            if (!models.TryGet(model, out var drawn)) continue;
            if (bound != model) owner.Units.BindUnit(0, TextureTarget.Texture2DArray, drawn.Texture);
            bound = model;
            owner.ShadowShader.SetUniform("uModel", frame);
            owner.ShadowShader.SetUniform("uLightMVP", frame * owner.NearShadow.ViewProj);
            drawn.Mesh.Render();
        }
    }
}
