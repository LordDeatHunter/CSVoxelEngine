using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The figures (<see cref="PlayerFigure"/>) being drawn, one per wearer, and the meshes they share: the body's, its torso's and
/// each style's on every <see cref="TorsoShape"/>, built on first use. A wearer's figure is rebuilt when its look or what it wears on its eyes changes. Render thread only.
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
    private readonly Dictionary<(LookStyle Style, bool Mirrored, float FreeFrom, WaistFit Fit, TorsoShape Shape), PlayerFigure.StyleMeshes> _styles = [];
    private readonly Dictionary<TorsoShape, Mesh> _torsos = [];

    /// <summary>Raised after a figure was made or freed or first blinked, which binds and unbinds textures on whatever unit is live (see
    /// <see cref="TextureUnits.InvalidateTextureUnits"/>).</summary>
    internal Action? GlStateChanged { get; init; }

    // The body's own meshes, by part, as they were modeled
    private readonly Dictionary<string, Mesh> _body = PlayerRig.BuildMeshes(gl, body);

    /// <summary>The body's own mesh of <paramref name="part"/> as <paramref name="figure"/> has it under
    /// <paramref name="armor"/>, null for a part that is no body part (a skirt).</summary>
    internal Mesh? BodyOf(PlayerFigure figure, string part, ArmorLook armor)
    {
        if (!_body.TryGetValue(part, out var mesh)) return null;
        return part == "Torso" ? figure.Torso(armor, mesh) : mesh;
    }

    /// <summary>The figure of <paramref name="wearer"/> in <paramref name="look"/>, with the <paramref name="eyewear"/> of a worn
    /// accessory (<see cref="ArmorLook.Eyewear"/>) in place of its own.</summary>
    internal PlayerFigure Of(int wearer, PlayerLook look, string? eyewear = null)
    {
        if (_figures.TryGetValue(wearer, out var figure))
        {
            if (figure.Is(look, eyewear)) return figure;
            figure.Dispose();
        }
        _figures[wearer] = figure = new PlayerFigure(gl, body, wearer, look, eyewear, TorsoOf, MeshesOf, srgb, GlStateChanged);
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
        // Only what is worn on the torso differs from one shape to the next
        var shape = style.Model!.Parts.ContainsKey("Torso") ? TorsoShape.Of(look) : default;
        var key = (style, Mirrored: style.OneEye && look.EyewearSide == LookSide.Left,
            FreeFrom: style.Slot == LookSlot.Socks ? SockFit.FreeFrom(look) : 0f,
            Fit: style.Slot == LookSlot.Waist ? WaistFit.Of(look) : default, shape);
        if (_styles.TryGetValue(key, out var meshes)) return meshes;
        // Socks go without what the shoes and the pants of the look cover, and a belt lies over its shirt and pants, so both have
        // their own meshes with each of those
        var parts = style.Slot switch
        {
            LookSlot.Socks => SockFit.Shown(style.Model, key.FreeFrom),
            LookSlot.Waist => key.Fit.Worn(style.Model),
            _ => style.Model.Parts,
        };
        return _styles[key] = new PlayerFigure.StyleMeshes(
            parts.ToDictionary(part => part.Key, part => key.Mirrored ? MirroredMesh(part.Value) : ShapedMesh(part.Key, part.Value, shape)),
            style.UnderCap is not { } shown ? null : key.Mirrored ? MirroredMesh(shown) : PlayerRig.BuildMesh(gl, shown),
            parts.GetValueOrDefault(SkirtDrape.Part));
    }

    private Mesh TorsoOf(TorsoShape shape)
    {
        if (shape.IsPlain) return _body["Torso"];
        if (!_torsos.TryGetValue(shape, out var mesh)) _torsos[shape] = mesh = PlayerRig.BuildMesh(gl, shape.Lay(body.Parts["Torso"]));
        return mesh;
    }

    private Mesh ShapedMesh(string name, PlayerRig.RigPart part, TorsoShape shape) =>
        PlayerRig.BuildMesh(gl, name == "Torso" && !shape.IsPlain ? shape.Lay(part) : part);

    // One-eyed eyewear hangs on the head, whose joint lies in the body's middle, so it mirrors about its own
    private Mesh MirroredMesh(PlayerRig.RigPart part) => PlayerRig.BuildTransformedMesh(gl, part, Mirror);

    public void Dispose()
    {
        foreach (var figure in _figures.Values) figure.Dispose();
        foreach (var mesh in _styles.Values.Select(style => style.Parts).Append(_body).SelectMany(parts => parts.Values)) mesh.Dispose();
        foreach (var mesh in _torsos.Values) mesh.Dispose();
        foreach (var style in _styles.Values) style.UnderCap?.Dispose();
        _figures.Clear();
        _styles.Clear();
        _torsos.Clear();
        _body.Clear();
    }
}
