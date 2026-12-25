using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Map;
using VoxelEngine.UI;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Draws the maps from the <see cref="MapTracker"/>'s tiles (uploaded per region by <see cref="MapRegionTextures"/>):
/// <list type="bullet">
/// <item>the minimap under the top-right corner, north-up around the player, square (scissored) or round (clipped by
/// the ui shader's <c>uClipCircle</c>), with the pins over it: arrows for players, hostile and neutral mobs, an icon
/// per tamed animal, discovered waystone and place marked with a map (each kind's icon), another player's name under their
/// arrow, a far player, place or own tamed
/// animal held to the rim and any other far mob left out. When the layer changes, the new one grows over the old as a
/// bright-rimmed circle from the player (<see cref="MapReveal"/>);</item>
/// <item>the [M] map screen over the whole canvas, panned and zoomed by its <see cref="MapScreenView"/>, with the same
/// pins (those the minimap holds to its rim are held to the screen's edge too), the name and distance of the pin under the
/// pointer (a player's distance alone, their name always stands), the pointer's block coordinates (only in creative or with a compass on the hotbar), the layer it shows and the
/// CENTER and minimap shape buttons.</item>
/// </list>
/// Owns the pin sprites and the region textures. Render thread only.
/// </summary>
internal sealed class MapRenderer : IDisposable
{
    private static readonly Rgba PlayerColor = new(90, 200, 255);
    private static readonly Rgba HostileColor = new(240, 72, 60);
    private static readonly Rgba NeutralColor = new(250, 214, 80);
    private static readonly Rgba NorthColor = new(255, 92, 92);
    // What shows where nothing has been explored, and the minimap's frame
    private static readonly Rgba Unexplored = new(14, 16, 20);
    private static readonly Rgba FrameColor = new(58, 62, 72);
    // The rim of a layer's growing circle
    private static readonly Rgba RevealRimColor = Rgba.FromFloat(0.86f, 0.93f, 1f, MapConfig.RevealRimOpacity);
    private const float NorthInset = 11f;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint _arrowTexture;
    private readonly uint _waystoneTexture;
    private readonly uint _tamedTexture;
    // A dungeon kind's map icon, loaded the first time one of its pins draws
    private readonly Dictionary<string, uint> _icons = [];
    private readonly MapRegionTextures _regions;
    private readonly int _locClipCircle;
    private int _readoutX = int.MinValue, _readoutZ = int.MinValue;
    private string _readout = "";

    internal MapRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _arrowTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/map/pin_arrow.png");
        _waystoneTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/map/waystone.png");
        _tamedTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/map/tamed.png");
        _regions = new MapRegionTextures(gl);
        _locClipCircle = ui.UiShader.GetUniformLocation("uClipCircle");
    }

    /// <summary>Takes the tracker's rescanned tiles; once a frame, after its update and before either map draws.</summary>
    internal void Sync(MapTracker tracker) => _regions.Sync(tracker);

    /// <summary>The minimap around world XZ <paramref name="focus"/> (the player).</summary>
    internal void DrawMinimap(MapTracker tracker, IReadOnlyList<MapPin> pins, Vector2 focus, bool round)
    {
        var box = MapLayout.Minimap(_ui.ScreenSize);
        var inner = box.Inset(MapConfig.MinimapFrame);
        var reveal = tracker.Reveal;
        if (round)
        {
            ClipToCircle(box.Center, box.Size.X * 0.5f);
            _ui.DrawRect(box.Center, box.Size, FrameColor);
            ClipToCircle(inner.Center, inner.Size.X * 0.5f);
        }
        else
        {
            _ui.Bevel.Raised(box, Bevels.Panel with { Chamfer = 1 });
            ScissorTo(inner);
        }
        try
        {
            DrawPicture(tracker, 0, focus, inner);
            for (var i = 1; i < reveal.Count; i++)
            {
                var radius = MapLayout.RevealRadius(inner, round, reveal.ShareOf(i));
                if (radius <= 0f) continue;
                // Both circles share the round map's center, so the smaller radius is the two clips in one
                var edge = round ? inner.Size.X * 0.5f : float.MaxValue;
                ClipToCircle(inner.Center, MathF.Min(radius, edge));
                _ui.DrawRect(inner.Center, inner.Size, RevealRimColor);
                if (radius <= MapConfig.RevealRim) continue;
                ClipToCircle(inner.Center, MathF.Min(radius - MapConfig.RevealRim, edge));
                DrawPicture(tracker, i, focus, inner);
            }
        }
        finally
        {
            Unclip();
        }

        foreach (var pin in pins)
        {
            if (pin.Kind == MapPinKind.Self) continue;
            var at = MapLayout.ToCanvas(pin.Position, focus, MapConfig.MinimapScale, inner.Center);
            var size = SizeOf(pin.Kind);
            if (MapLayout.ClampToRim(ref at, inner, round, size * 0.5f) && !pin.HoldsToRim) continue;
            DrawPin(pin, at, size);
            DrawPlayerName(pin, at, inner);
        }
        if (pins.Count > 0 && pins[^1] is { Kind: MapPinKind.Self } self)
            DrawPin(self, inner.Center, SizeOf(MapPinKind.Self));

        _ui.DrawTextMiddle("N", new Vector2(inner.Center.X, inner.Top + NorthInset), _ui.CountScale, NorthColor);
    }

    /// <summary>The [M] map screen over the whole canvas.</summary>
    internal void DrawScreen(MapScreenView view, MapTracker tracker, IReadOnlyList<MapPin> pins, bool showCoordinates, float time)
    {
        var canvas = _ui.ScreenSize;
        var whole = new UiRect(canvas * 0.5f, canvas);
        // This map switches its layer at once, and the minimap it covers has nothing left to change when it is back
        tracker.Reveal.Finish();
        _ui.DrawRect(whole.Center, whole.Size, Unexplored);
        DrawRegions(tracker, tracker.Reveal.CurrentId, view.Center, view.Zoom, whole);

        (MapPin Pin, Vector2 At)? hovered = null;
        foreach (var pin in pins)
        {
            var at = MapLayout.ToCanvas(pin.Position, view.Center, view.Zoom, whole.Center);
            if (pin.HoldsToRim) at = MapLayout.HeldOnScreen(at, canvas);
            else if (!whole.Inset(-MapConfig.PlayerPinSize).Contains(at)) continue;
            DrawPin(pin, at, SizeOf(pin.Kind));
            DrawPlayerName(pin, at, whole);
            if ((pin.IsIcon || pin.Kind == MapPinKind.Player) && view.Hover is { } pointer
                && Vector2.Distance(pointer, at) <= MapConfig.PlaceHoverRadius)
                hovered = (pin, at);
        }
        // The local player's own pin is always the last
        if (hovered is var (place, over) && pins[^1] is { Kind: MapPinKind.Self } self)
        {
            var text = MapLayout.HoverText(place.IsIcon ? place.Label : null, self.Position, place.Position);
            var x = MapLayout.SlidInside(over.X, _ui.TextWidth(text, _ui.CountScale), whole);
            _ui.DrawTextMiddle(text, new Vector2(x, over.Y - SizeOf(place.Kind) - 4f), _ui.CountScale, AccentAmber);
        }

        var header = MapLayout.Header;
        _ui.DrawTextCenteredY("MAP", header.X, header.Y, _ui.HeadScale, AccentAmber);
        _ui.DrawTextCenteredY(LayerName(tracker.Layer), header.X + _ui.TextWidth("MAP", _ui.HeadScale) + 20f, header.Y,
            _ui.CountScale, TextDim);
        var hint = MapLayout.Hint(canvas);
        _ui.DrawTextCenteredY(view.Teleports
                ? "Drag to pan   Wheel to zoom   Right-click to teleport   M or Esc to close"
                : "Drag to pan   Wheel to zoom   M or Esc to close",
            hint.X, hint.Y, _ui.CountScale, TextDim);
        if (showCoordinates && view.Hover is { } point)
        {
            var (x, z) = MapLayout.BlockAt(point, view.Center, view.Zoom, canvas);
            var readout = Readout(x, z);
            var right = MapLayout.Readout(canvas);
            _ui.DrawTextCenteredY(readout, right.X - _ui.TextWidth(readout, _ui.CountScale), right.Y, _ui.CountScale, Rgba.White);
        }

        _ui.DrawButton(MapLayout.ShapeButton(canvas), GameSettings.MinimapRound ? "MINIMAP: ROUND" : "MINIMAP: SQUARE",
            true, AccentAmber);
        _ui.DrawButton(MapLayout.CenterButton(canvas), "CENTER", !view.Following, ReadyGreen);
        if (view.Group is { } group)
            _ui.Groups.Draw(group, time);
    }

    private static string LayerName(MapLayer layer) => layer.Kind switch
    {
        MapLayerKind.Sky => "Sky islands",
        MapLayerKind.Cave => $"Caves, from Y {layer.TopY}",
        _ => "Surface",
    };

    // The pointer's block, formatted only when it moves to another one
    private string Readout(int x, int z)
    {
        if (x == _readoutX && z == _readoutZ) return _readout;
        _readoutX = x;
        _readoutZ = z;
        _readout = $"X {x}   Z {z}";
        return _readout;
    }

    // One layer's picture of the minimap, opaque: a place it has not explored covers the layer under it too
    private void DrawPicture(MapTracker tracker, int index, Vector2 focus, UiRect inner)
    {
        _ui.DrawRect(inner.Center, inner.Size, Unexplored);
        DrawRegions(tracker, tracker.Reveal.IdOf(index), focus, MapConfig.MinimapScale, inner, MapConfig.RevealAheadBlocks);
    }

    // Every region texture of a picture overlapping a view of world XZ center and zoom drawn into `view`; those within
    // `ahead` blocks of it are only made
    private void DrawRegions(MapTracker tracker, int picture, Vector2 center, float zoom, UiRect view, float ahead = 0f)
    {
        var half = view.Size / (2f * zoom) + new Vector2(ahead);
        const float region = MapRegionTextures.RegionBlocks;
        var rx0 = (int)MathF.Floor((center.X - half.X) / region);
        var rx1 = (int)MathF.Floor((center.X + half.X) / region);
        var rz0 = (int)MathF.Floor((center.Y - half.Y) / region);
        var rz1 = (int)MathF.Floor((center.Y + half.Y) / region);
        var size = new Vector2(region * zoom);
        for (var rz = rz0; rz <= rz1; rz++)
        for (var rx = rx0; rx <= rx1; rx++)
        {
            var texture = _regions.TextureFor(picture, rx, rz, tracker);
            if (texture == 0) continue;
            var topLeft = MapLayout.ToCanvas(new Vector2(rx * region, rz * region), center, zoom, view.Center);
            if (topLeft.X >= view.Right || topLeft.Y >= view.Bottom || topLeft.X + size.X <= view.Left || topLeft.Y + size.Y <= view.Top)
                continue;
            _ui.DrawTexture(topLeft + size * 0.5f, size, texture);
        }
    }

    private static float SizeOf(MapPinKind kind) => kind switch
    {
        MapPinKind.Self or MapPinKind.Player => MapConfig.PlayerPinSize,
        MapPinKind.Waystone or MapPinKind.Marked or MapPinKind.Dungeon or MapPinKind.Tamed => MapConfig.PlacePinSize,
        _ => MapConfig.MobPinSize,
    };

    // Another player's name under their arrow; no other pin has one drawn all the time
    private void DrawPlayerName(MapPin pin, Vector2 at, UiRect box)
    {
        if (pin is not { Kind: MapPinKind.Player, Label: { } name }) return;
        var scale = _ui.CountScale * MapConfig.PinNameScale;
        var size = new Vector2(_ui.TextWidth(name, scale), MapConfig.PinNameHeight);
        _ui.DrawTextMiddle(name, MapLayout.PinName(at, SizeOf(pin.Kind), size, box), scale, Rgba.White);
    }

    // An arrow turned to its heading and tinted by kind, or an icon upright
    private void DrawPin(MapPin pin, Vector2 at, float size)
    {
        if (pin.IsIcon)
        {
            _ui.DrawTexture(at, new Vector2(size), IconTexture(pin));
            return;
        }
        var color = pin.Kind switch
        {
            MapPinKind.Hostile => HostileColor,
            MapPinKind.Neutral => NeutralColor,
            _ => PlayerColor,
        };
        // The flip into the Y-down canvas comes first, so a positive turn is clockwise on screen, like a heading
        var model = Matrix4x4.CreateScale(size, -size, 1f)
                    * Matrix4x4.CreateRotationZ(pin.Heading * (MathF.PI / 180f))
                    * Matrix4x4.CreateTranslation(at.X, at.Y, 0f);
        _ui.DrawMesh(_ui.UnitSquare, model, color, _arrowTexture);
    }

    // Drops every fragment outside a canvas circle: the shader compares against gl_FragCoord, in framebuffer pixels
    // with y up, so the circle is carried over from canvas units the way UiCanvas.ScissorRect carries a rect
    private void ClipToCircle(Vector2 canvasCenter, float canvasRadius)
    {
        var kx = _ui.WindowSize.X > 0f ? _ui.FramebufferSize.X / _ui.WindowSize.X : 1f;
        var ky = _ui.WindowSize.Y > 0f ? _ui.FramebufferSize.Y / _ui.WindowSize.Y : 1f;
        var center = canvasCenter + _ui.OverlayOffset;
        var clip = new Vector3(center.X * _ui.Scale * kx, _ui.FramebufferSize.Y - center.Y * _ui.Scale * ky,
            canvasRadius * _ui.Scale * kx);
        _ui.UiShader.Use();
        _ui.UiShader.SetUniform(_locClipCircle, clip);
    }

    private void ScissorTo(UiRect rect)
    {
        var (x, y, width, height) = UiCanvas.ScissorRect(new Vector2(rect.Left, rect.Top) + _ui.OverlayOffset, rect.Size,
            _ui.Scale, _ui.WindowSize, _ui.FramebufferSize);
        _gl.Enable(EnableCap.ScissorTest);
        _gl.Scissor(x, y, (uint)width, (uint)height);
    }

    private void Unclip()
    {
        _gl.Disable(EnableCap.ScissorTest);
        _ui.UiShader.Use();
        _ui.UiShader.SetUniform(_locClipCircle, Vector3.Zero);
    }

    private uint IconTexture(MapPin pin)
    {
        if (pin.Kind == MapPinKind.Tamed) return _tamedTexture;
        if (pin.Kind is not (MapPinKind.Marked or MapPinKind.Dungeon) || pin.Icon is not { } icon) return _waystoneTexture;
        if (!_icons.TryGetValue(icon, out var texture))
            _icons[icon] = texture = TextureLoader.LoadFromFile(_gl, $"assets/textures/ui/map/{icon}.png");
        return texture;
    }

    public void Dispose()
    {
        foreach (var texture in _icons.Values) _gl.DeleteTexture(texture);
        _icons.Clear();
        _gl.DeleteTexture(_arrowTexture);
        _gl.DeleteTexture(_waystoneTexture);
        _gl.DeleteTexture(_tamedTexture);
        _regions.Dispose();
    }
}
