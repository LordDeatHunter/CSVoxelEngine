using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Map;
using VoxelEngine.Map.Waypoints;

namespace VoxelEngine.Rendering.Overlays.Navigation;

/// <summary>The map's pin sprites (<c>assets/textures/ui/map/&lt;name&gt;.png</c>) as UI textures, shared by the maps, the
/// compass bar and its panel, the waypoint list and a shared waypoint's card. Each is loaded the first time it draws and
/// kept until <see cref="Dispose"/>. Render thread only.</summary>
internal sealed class MapIconTextures(GL gl, UIRenderer ui) : IDisposable
{
    /// <summary>The color of a player's arrow.</summary>
    internal static readonly Rgba PlayerColor = new(90, 200, 255);

    private readonly Dictionary<string, uint> _textures = new(StringComparer.Ordinal);

    internal uint Of(string sprite)
    {
        if (!_textures.TryGetValue(sprite, out var texture))
            _textures[sprite] = texture = TextureLoader.LoadFromFile(gl, $"assets/textures/ui/map/{sprite}.png");
        return texture;
    }

    /// <summary>Draws a pin's icon upright, a waypoint's in its color, faded by <paramref name="alpha"/>.</summary>
    internal void Draw(in MapPin pin, Vector2 at, float size, float alpha = 1f) =>
        ui.DrawTexture(at, new Vector2(size), Of(pin.Sprite),
            (pin.Kind == MapPinKind.Waypoint ? WaypointPalette.Of(pin.Color) : Rgba.White).WithAlpha(alpha));

    /// <summary>Draws a waypoint's icon.</summary>
    internal void DrawWaypoint(byte color, bool isDeath, Vector2 at, float size, float alpha = 1f) =>
        Draw(new MapPin(isDeath ? MapPinKind.Death : MapPinKind.Waypoint, default, 0f, Color: color), at, size, alpha);

    /// <summary>Draws a pin of a compass kind: its icon, or another player's arrow turned to <paramref name="heading"/>.</summary>
    internal void DrawMarker(in MapPin pin, Vector2 at, float size, float heading, float alpha = 1f)
    {
        if (pin.IsIcon) Draw(pin, at, size, alpha);
        else DrawArrow(at, size, heading, PlayerColor.WithAlpha(alpha));
    }

    /// <summary>Draws the pin arrow turned to <paramref name="heading"/> (degrees, clockwise from up).</summary>
    internal void DrawArrow(Vector2 at, float size, float heading, Rgba color)
    {
        // The flip into the Y-down canvas comes first, so a positive turn is clockwise on screen, like a heading
        var model = Matrix4x4.CreateScale(size, -size, 1f)
                    * Matrix4x4.CreateRotationZ(heading * (MathF.PI / 180f))
                    * Matrix4x4.CreateTranslation(at.X, at.Y, 0f);
        ui.DrawMesh(ui.UnitSquare, model, color, Of("pin_arrow"));
    }

    public void Dispose()
    {
        foreach (var texture in _textures.Values) gl.DeleteTexture(texture);
        _textures.Clear();
    }
}
