using System.Collections.Generic;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Milking;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The jets of milk under every animal being milked (<see cref="MilkStream.Jets"/>), each the station pass's liquid stream
/// (<see cref="StationPasses.DrawPourStream"/>) drawn thin. Owns no GL resource. Render thread only.
/// </summary>
internal sealed class MilkJetPass(RenderManager owner, StationPasses stations)
{
    /// <summary>Draws <paramref name="jets"/>, swaying with <paramref name="time"/>.</summary>
    internal void Render(Camera camera, IReadOnlyList<MilkJet> jets, float time)
    {
        if (jets.Count == 0) return;

        owner.WorldShader.Use();
        owner.BindWorldTextures();
        var viewProj = camera.GetViewProjection();
        foreach (var jet in jets)
            stations.DrawPourStream(jet.From, jet.To, jet.Share, jet.Flowing, jet.Material, time, viewProj,
                MilkingConfig.SquirtWidth);
        owner.SetDrawAlpha(1f);
    }
}
