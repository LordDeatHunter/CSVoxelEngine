using System.Collections.Generic;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.UI.Menus.Character;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The figures on the character page's tiles, each what that tile shows (<see cref="CharacterView.OnTile"/>). A figure's textures are
/// painted and uploaded when its look changes, and a dragged color changes every tile's at once, so only a few are rebuilt a
/// frame, the ones with nothing to show first; the rest keep the look they had. Render thread only.
/// </summary>
internal sealed class CharacterTiles
{
    private const int BuildsPerFrame = 2;

    // Tiles take the wearer keys under the preview's
    private const int FirstKey = PlayerFigures.Preview - 1;

    private readonly List<PlayerLook?> _shown = [];
    private IReadOnlyList<CharacterOption> _options = [];
    private int _next;

    /// <summary>The figure tile <paramref name="index"/> shows; null while it has none yet.</summary>
    internal PlayerFigure? Of(PlayerFigures figures, int index) =>
        _shown[index] is { } look ? figures.Of(FirstKey - index, look) : null;

    /// <summary>Once a frame: brings a few of the tiles from <paramref name="first"/> to before <paramref name="end"/> up to
    /// date with <paramref name="view"/>.</summary>
    internal void Update(PlayerFigures figures, CharacterView view, int first, int end)
    {
        if (!ReferenceEquals(_options, view.Options))
        {
            Clear(figures);
            _options = view.Options;
            for (var i = 0; i < _options.Count; i++) _shown.Add(null);
        }

        var builds = 0;
        for (var i = first; i < end && builds < BuildsPerFrame; i++)
        {
            if (_shown[i] != null) continue;
            _shown[i] = view.OnTile(_options[i]);
            builds++;
        }

        // The stale ones in turn, so a drag reaches every tile
        for (var step = 0; step < end - first && builds < BuildsPerFrame; step++)
        {
            var i = first + (_next + step) % (end - first);
            var look = view.OnTile(_options[i]);
            if (look.Equals(_shown[i])) continue;
            _shown[i] = look;
            _next = i - first + 1;
            builds++;
        }
    }

    /// <summary>Frees every tile's figure.</summary>
    internal void Clear(PlayerFigures figures)
    {
        for (var i = 0; i < _shown.Count; i++) figures.Drop(FirstKey - i);
        _shown.Clear();
        _options = [];
        _next = 0;
    }
}
