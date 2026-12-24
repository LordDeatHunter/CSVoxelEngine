using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Draws every other player's name over their head as world-space text (<see cref="WorldTextBatch"/>), far names first.
/// A name keeps its size on screen past <see cref="PlayerConfig.NameTagFullSizeBlocks"/>, so it stays readable, and fades
/// out toward <see cref="PlayerConfig.NameTagRangeBlocks"/>; terrain hides it, and a dead player shows none.
/// Main thread only.
/// </summary>
internal sealed class NameTagRenderer(GL gl, BitmapFont font) : IDisposable
{
    private static readonly Rgba Face = WorldTextBatch.Face(Vector3.One);

    private readonly WorldTextBatch _texts = new(gl, font, PlayerConfig.NameTagCapacity, PlayerNames.MaxLength);
    private readonly List<(float Distance, RemotePlayer Player)> _shown = [];

    internal void Render(List<RemotePlayer> players, Matrix4x4 viewProj, Vector3 cameraPos, Vector3 forward,
        Vector3 fogColor, float fogNear, float fogFar)
    {
        _shown.Clear();
        foreach (var player in players)
        {
            var distance = Vector3.Distance(player.Eye, cameraPos);
            if (!player.IsDead && distance < PlayerConfig.NameTagRangeBlocks) _shown.Add((distance, player));
        }
        if (_shown.Count == 0) return;
        _shown.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));
        // In a crowd too big for the buffers the nearest names are the ones that show
        if (_shown.Count > PlayerConfig.NameTagCapacity)
            _shown.RemoveRange(0, _shown.Count - PlayerConfig.NameTagCapacity);

        _texts.Begin(forward);
        foreach (var (distance, player) in _shown)
        {
            var grow = MathF.Max(1f, distance / PlayerConfig.NameTagFullSizeBlocks);
            var capHeight = PlayerConfig.NameTagCapHeightBlocks * grow;
            var alpha = MathUtils.Clamp01((PlayerConfig.NameTagRangeBlocks - distance) / PlayerConfig.NameTagFadeBlocks);
            // The gap over the head is to the text's foot, so a grown name does not sink into the head
            var anchor = player.Eye + Vector3.UnitY * (PlayerConfig.NameTagLiftBlocks + capHeight * 0.5f);
            _texts.Add(player.Name, anchor, capHeight, Face, alpha);
        }
        _texts.Draw(viewProj, cameraPos, fogColor, fogNear, fogFar);
    }

    public void Dispose() => _texts.Dispose();
}
