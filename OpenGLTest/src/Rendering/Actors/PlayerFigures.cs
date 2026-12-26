using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The figures (<see cref="PlayerFigure"/>) being drawn, one per wearer, and the meshes they share: the body's and each
/// style's, built on first use. A wearer's figure is rebuilt when its look changes. Render thread only.
/// </summary>
internal sealed class PlayerFigures(GL gl, PlayerRig body, bool srgb = true) : IDisposable
{
    /// <summary>The wearer key of the player at this machine (remote players use their ids, which start above it).</summary>
    internal const int Local = 0;

    /// <summary>The wearer key of the customization page's preview; its tiles use the keys below it.</summary>
    internal const int Preview = -1;

    /// <summary>Puts one-eyed eyewear on the left eye.</summary>
    internal static readonly Matrix4x4 Mirror = Matrix4x4.CreateScale(-1f, 1f, 1f);

    private readonly Dictionary<int, PlayerFigure> _figures = [];
    private readonly Dictionary<(LookStyle Style, bool Mirrored, float FreeFrom), PlayerFigure.StyleMeshes> _styles = [];

    /// <summary>Raised after a figure was made or freed, which binds and unbinds textures on whatever unit is live (see
    /// <see cref="TextureUnits.InvalidateTextureUnits"/>).</summary>
    internal Action? GlStateChanged { get; init; }

    /// <summary>The body's own meshes, by part.</summary>
    internal Dictionary<string, Mesh> Body { get; } = PlayerRig.BuildMeshes(gl, body);

    /// <summary>The figure of <paramref name="wearer"/> in <paramref name="look"/>.</summary>
    internal PlayerFigure Of(int wearer, PlayerLook look)
    {
        if (_figures.TryGetValue(wearer, out var figure))
        {
            if (figure.Look.Equals(look)) return figure;
            figure.Dispose();
        }
        _figures[wearer] = figure = new PlayerFigure(gl, body, look, MeshesOf, srgb);
        GlStateChanged?.Invoke();
        return figure;
    }

    /// <summary>Frees the figure of a remote player who is no longer among <paramref name="players"/>, one a call.</summary>
    internal void Prune(IReadOnlyList<RemotePlayer> players)
    {
        foreach (var (wearer, figure) in _figures)
        {
            if (wearer <= Local || IsAmong(players, wearer)) continue;
            figure.Dispose();
            _figures.Remove(wearer);
            GlStateChanged?.Invoke();
            return;
        }
    }

    /// <summary>Frees the figure of <paramref name="wearer"/>, if it has one.</summary>
    internal void Drop(int wearer)
    {
        if (!_figures.Remove(wearer, out var figure)) return;
        figure.Dispose();
        GlStateChanged?.Invoke();
    }

    private static bool IsAmong(IReadOnlyList<RemotePlayer> players, int id)
    {
        for (var i = 0; i < players.Count; i++)
            if (players[i].Id == id) return true;
        return false;
    }

    private PlayerFigure.StyleMeshes MeshesOf(LookStyle style, PlayerLook look)
    {
        var key = (style, Mirrored: style.OneEye && look.EyewearSide == LookSide.Left,
            FreeFrom: style.Slot == LookSlot.Socks ? SockFit.FreeFrom(look) : 0f);
        if (!_styles.TryGetValue(key, out var meshes))
            _styles[key] = meshes = new PlayerFigure.StyleMeshes(
                key.Mirrored ? style.Model!.Parts.ToDictionary(part => part.Key, part => MirroredMesh(part.Value))
                : style.Slot == LookSlot.Socks ? SockMeshes(style.Model!, key.FreeFrom)
                : PlayerRig.BuildMeshes(gl, style.Model!),
                style.UnderCap is not { } shown ? null : key.Mirrored ? MirroredMesh(shown) : PlayerRig.BuildMesh(gl, shown));
        return meshes;
    }

    // One-eyed eyewear hangs on the head, whose joint lies in the body's middle, so it mirrors about its own
    private Mesh MirroredMesh(PlayerRig.RigPart part) => PlayerRig.BuildTransformedMesh(gl, part, Mirror);

    // Without what the shoes and the pants of the look cover, so a pair has its own meshes with each height of shoe
    private Dictionary<string, Mesh> SockMeshes(PlayerRig socks, float freeFrom) =>
        SockFit.Shown(socks, freeFrom).ToDictionary(part => part.Key, part => PlayerRig.BuildMesh(gl, part.Value));

    public void Dispose()
    {
        foreach (var figure in _figures.Values) figure.Dispose();
        foreach (var mesh in _styles.Values.Select(style => style.Parts).Append(Body).SelectMany(parts => parts.Values)) mesh.Dispose();
        foreach (var style in _styles.Values) style.UnderCap?.Dispose();
        _figures.Clear();
        _styles.Clear();
        Body.Clear();
    }
}
