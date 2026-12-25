using System;

namespace VoxelEngine.Map;

/// <summary>
/// What the minimap shows while its layer changes: a stack of pictures, one per layer, the oldest filling the map and
/// each newer one growing over it as a circle from the player at the center (<see cref="ShareOf"/>).
/// <list type="bullet">
/// <item>A new layer's picture stays shut until the tiles near the player are scanned, for
/// <see cref="MapConfig.RevealMaxWaitSeconds"/> at most, so the circle never opens onto a blank map.</item>
/// <item>A change while a circle still grows adds one more from the center; those under it grow on, so nothing on the map
/// ever jumps. One that has not opened yet was never seen: the newer layer takes its place (and the wait it has had).</item>
/// <item>A circle that fills the map drops every picture under it.</item>
/// </list>
/// The first layer of a world, and any change across a cut (<see cref="Update"/>), shows at once. GL-free; main thread only.
/// </summary>
public sealed class MapReveal
{
    /// <summary>The most pictures kept at once; one more drops the oldest, whose rim is nearly covered by then.</summary>
    public const int MaxPictures = 6;

    private struct Picture
    {
        public int Id;
        public MapLayer Layer;
        public bool IsOpen;
        // Since it came while shut, since it opened after
        public float Seconds;
    }

    private readonly Picture[] _pictures = new Picture[MaxPictures];
    private int _nextId;

    /// <summary>How many pictures there are; more than one only while the layer changes, none before the first update.</summary>
    public int Count { get; private set; }

    /// <summary>Moves whenever a picture is added or dropped.</summary>
    public int Version { get; private set; }

    /// <summary>The id of the current layer's picture, the newest.</summary>
    public int CurrentId => _pictures[Count - 1].Id;

    /// <summary>The layer of the newest picture that has opened: the mobs on the map follow a new layer from the moment
    /// its circle starts to grow.</summary>
    public MapLayer ShownLayer
    {
        get
        {
            var top = Count - 1;
            return _pictures[_pictures[top].IsOpen ? top : top - 1].Layer;
        }
    }

    /// <summary>The id of picture <paramref name="index"/> (0 the oldest), its own for as long as it is kept.</summary>
    public int IdOf(int index) => _pictures[index].Id;

    /// <summary>Whether a picture with this id is still kept.</summary>
    public bool Holds(int id)
    {
        for (var i = 0; i < Count; i++)
            if (_pictures[i].Id == id) return true;
        return false;
    }

    /// <summary>How far picture <paramref name="index"/> has grown, eased: 0 shut, 1 over the whole map (always, for the
    /// oldest).</summary>
    public float ShareOf(int index)
    {
        if (index == 0) return 1f;
        ref readonly var picture = ref _pictures[index];
        return picture.IsOpen ? MathUtils.SmoothStep(picture.Seconds / MapConfig.RevealSeconds) : 0f;
    }

    /// <summary>The frame's step with the map on <paramref name="layer"/>. <paramref name="tilesReady"/> says the layer's
    /// tiles near the player are scanned; a <paramref name="cut"/> (the player jumped elsewhere, the map was not shown for
    /// a while) shows the layer at once.</summary>
    public void Update(MapLayer layer, float deltaTime, bool tilesReady, bool cut)
    {
        for (var i = 1; i < Count; i++)
            _pictures[i].Seconds += deltaTime;

        if (Count == 0 || _pictures[Count - 1].Layer != layer)
            Push(layer);
        if (cut)
        {
            Finish();
            return;
        }
        if (Count == 1) return;

        ref var top = ref _pictures[Count - 1];
        if (!top.IsOpen && (tilesReady || top.Seconds >= MapConfig.RevealMaxWaitSeconds))
        {
            top.IsOpen = true;
            top.Seconds = 0f;
        }
        for (var i = Count - 1; i > 0; i--)
        {
            if (!_pictures[i].IsOpen || _pictures[i].Seconds < MapConfig.RevealSeconds) continue;
            DropOldest(i);
            return;
        }
    }

    /// <summary>Ends every change under way: the current layer's picture alone is left, whole.</summary>
    public void Finish()
    {
        if (Count > 1) DropOldest(Count - 1);
        _pictures[0].IsOpen = true;
    }

    private void Push(MapLayer layer)
    {
        Version++;
        var waited = 0f;
        if (Count > 1 && !_pictures[Count - 1].IsOpen)
        {
            waited = _pictures[Count - 1].Seconds;
            Count--;
            // Back on the layer still shown: there is nothing to change to
            if (_pictures[Count - 1].Layer == layer) return;
        }
        if (Count == MaxPictures) DropOldest(1);
        _pictures[Count] = new Picture { Id = _nextId++, Layer = layer, IsOpen = Count == 0, Seconds = waited };
        Count++;
    }

    private void DropOldest(int count)
    {
        Version++;
        Count -= count;
        Array.Copy(_pictures, count, _pictures, 0, Count);
    }
}
