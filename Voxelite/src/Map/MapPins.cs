using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Networking.Client;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Map;

/// <summary>What a map pin stands for, which picks its icon and color.</summary>
public enum MapPinKind : byte
{
    /// <summary>The local player: the arrow the map is centered on.</summary>
    Self,
    Player,
    Hostile,
    Neutral,

    /// <summary>A tamed animal, anybody's (<see cref="Animal.IsTamed"/>).</summary>
    Tamed,
    Waystone,

    /// <summary>A place the player marked with a map (<see cref="PlaceMarks"/>: a battle tower, a volcano), drawn with its
    /// kind's own icon.</summary>
    Marked,

    /// <summary>A dungeon the player came near (<see cref="DungeonMarks"/>), drawn with its kind's own icon.</summary>
    Dungeon,

    /// <summary>One of the player's waypoints (<see cref="WaypointBook"/>), in its color.</summary>
    Waypoint,

    /// <summary>The waypoint their last death left.</summary>
    Death,

    /// <summary>The world spawn, on the HUD compass alone (<see cref="Markers.CompassMarkers"/>).</summary>
    Spawn,
}

/// <summary>One pin: its kind, world XZ, compass heading in degrees (0 north, clockwise; arrows only), the name an
/// icon shows under the pointer, for a marked place or a dungeon the map icon it is drawn with
/// (<c>assets/textures/ui/map/&lt;Icon&gt;.png</c>), whether a tamed animal is the local player's own, and a waypoint's
/// color (<see cref="WaypointPalette"/>).</summary>
public readonly record struct MapPin(MapPinKind Kind, Vector2 Position, float Heading, string? Label = null,
    string? Icon = null, bool Own = false, byte Color = 0)
{
    /// <summary>The sprite it is drawn with, under <c>assets/textures/ui/map/</c>. A place's is also its kind in the compass
    /// bar (<see cref="Markers.CompassKinds"/>).</summary>
    public string Sprite => Kind switch
    {
        MapPinKind.Waystone => "waystone",
        MapPinKind.Tamed => "tamed",
        MapPinKind.Waypoint => "waypoint",
        MapPinKind.Death => "death",
        MapPinKind.Spawn => "spawn",
        MapPinKind.Marked or MapPinKind.Dungeon => Icon ?? "waystone",
        _ => "pin_arrow",
    };

    /// <summary>Whether it is drawn upright with its own icon and names itself under the pointer (a waystone, a marked
    /// place, a dungeon, a tamed animal, a waypoint, the spawn), not an arrow.</summary>
    public bool IsIcon => Kind is MapPinKind.Waystone or MapPinKind.Marked or MapPinKind.Dungeon or MapPinKind.Tamed
        or MapPinKind.Waypoint or MapPinKind.Death or MapPinKind.Spawn;

    /// <summary>Whether a map holds it to its rim when it is farther off, pointing the way: players, places and the
    /// player's own tamed animals, never another mob.</summary>
    public bool HoldsToRim => Own || Kind is not (MapPinKind.Hostile or MapPinKind.Neutral or MapPinKind.Tamed);
}

/// <summary>
/// Builds the frame's map pins: the local player, every other player, every live mob (hostile or neutral by its kind's
/// <see cref="EntityType.Attitude"/>, or an icon of its own once tamed), every waystone the player has discovered, every place they marked with
/// a map (<see cref="PlaceMarks"/>: battle towers and volcanoes, each kind's icon and label), every mapped dungeon they came near (<see cref="DungeonMarks"/>, its kind's
/// icon and label) and every waypoint of theirs (<see cref="WaypointBook"/>). On a cave slice only the mobs in the
/// slice's height band show (<see cref="ShowsMobAt"/>), so the surface's animals never crowd a cave. The place pins are
/// rebuilt only when one of their lists' versions moves. GL-free; main thread only.
/// </summary>
public sealed class MapPins
{
    private readonly List<MapPin> _pins = [];
    private readonly List<MapPin> _places = [];
    private DiscoveredWaystones? _waystoneSource;
    private int _waystoneVersion = -1;
    private readonly PlaceMarks?[] _placeSources = new PlaceMarks?[MapPlaces.All.Count];
    private readonly int[] _placeVersions = new int[MapPlaces.All.Count];
    private DungeonMarks? _dungeonSource;
    private int _dungeonVersion = -1;
    private WaypointBook? _waypointSource;
    private int _waypointVersion = -1;

    /// <summary>The pins of the last <see cref="Collect"/>: the waystones and marked places first, then the mobs, the other players and
    /// the local player last, so the arrows draw over the icons and the player's own over everything.</summary>
    public IReadOnlyList<MapPin> Pins => _pins;

    /// <summary>The pin kind of a mob of kind <paramref name="type"/>.</summary>
    public static MapPinKind KindOf(EntityType type) =>
        type.Attitude == EntityAttitude.Neutral ? MapPinKind.Neutral : MapPinKind.Hostile;

    /// <summary>A mob's compass heading from its <see cref="Mob.Facing"/> (radians, the model facing -Z at 0 and
    /// turning toward -X): north is 0 and east is 90.</summary>
    public static float HeadingOfFacing(float facing) => (-facing * (180f / System.MathF.PI) % 360f + 360f) % 360f;

    /// <summary>Whether a mob at height <paramref name="y"/> belongs on <paramref name="layer"/>: anywhere over the
    /// surface or the sky band, but on a cave slice only from its floor to a little above its top.</summary>
    public static bool ShowsMobAt(MapLayer layer, float y) =>
        layer.Kind != MapLayerKind.Cave || (y >= layer.BottomY && y <= layer.TopY + MapConfig.CaveSliceStep);

    /// <summary>Rebuilds <see cref="Pins"/> for this frame. <paramref name="ownerKey"/> is the key the local player's tamed
    /// animals know it by (<see cref="Entities.Taming.TameBond.IsOwnedBy"/>), and <paramref name="marks"/> gives the
    /// player's marks of each kind of place (<see cref="UI.InventoryPanel.Inventory.MarksOf"/>). A ridden animal has no
    /// pin: its rider's arrow is there; nor has a mob that passes for something else (<see cref="Mob.IsConcealed"/>).</summary>
    public void Collect(MapLayer layer, Vector3 eye, float yaw, IReadOnlyList<RemotePlayer> players,
        IReadOnlyList<Mob> mobs, DiscoveredWaystones waystones, System.Func<MapPlace, PlaceMarks> marks,
        DungeonMarks dungeons, string ownerKey = "", WaypointBook? waypoints = null)
    {
        _pins.Clear();
        RefreshPlaces(waystones, marks, dungeons, waypoints);
        _pins.AddRange(_places);
        foreach (var mob in mobs)
        {
            if (mob.IsDead || mob.IsConcealed || !ShowsMobAt(layer, mob.Position.Y)) continue;
            var at = new Vector2(mob.Position.X, mob.Position.Z);
            if (mob is Animal { Bond: { } bond })
            {
                if (!bond.Ridden)
                    _pins.Add(new MapPin(MapPinKind.Tamed, at, 0f, mob.LabelName, Own: bond.IsOwnedBy(ownerKey)));
                continue;
            }
            _pins.Add(new MapPin(KindOf(mob.Type), at, HeadingOfFacing(mob.Facing)));
        }
        foreach (var player in players)
            _pins.Add(new MapPin(MapPinKind.Player, new Vector2(player.Eye.X, player.Eye.Z),
                Compass.HeadingFromYaw(player.Yaw), player.Name));
        _pins.Add(new MapPin(MapPinKind.Self, new Vector2(eye.X, eye.Z), Compass.HeadingFromYaw(yaw)));
    }

    // The pins that only move when a list does: the discovered waystones, the marked places, the discovered dungeons and the
    // waypoints
    private void RefreshPlaces(DiscoveredWaystones waystones, System.Func<MapPlace, PlaceMarks> marks, DungeonMarks dungeons,
        WaypointBook? waypoints)
    {
        var placesMoved = !ReferenceEquals(waypoints, _waypointSource) || (waypoints != null && waypoints.Version != _waypointVersion);
        _waypointSource = waypoints;
        _waypointVersion = waypoints?.Version ?? -1;
        foreach (var place in MapPlaces.All)
        {
            var set = marks(place);
            var i = (int)place;
            if (ReferenceEquals(set, _placeSources[i]) && set.Version == _placeVersions[i]) continue;
            _placeSources[i] = set;
            _placeVersions[i] = set.Version;
            placesMoved = true;
        }
        if (!placesMoved && ReferenceEquals(waystones, _waystoneSource) && waystones.Version == _waystoneVersion
            && ReferenceEquals(dungeons, _dungeonSource) && dungeons.Version == _dungeonVersion) return;
        _waystoneSource = waystones;
        _waystoneVersion = waystones.Version;
        _dungeonSource = dungeons;
        _dungeonVersion = dungeons.Version;
        _places.Clear();
        // A pin sits on the middle of the stone's cell, or of the marked place's column
        _places.AddRange(waystones.Entries.Select(e =>
            new MapPin(MapPinKind.Waystone, new Vector2(e.X + 0.5f, e.Z + 0.5f), 0f, e.Name)));
        foreach (var place in MapPlaces.All)
        foreach (var (x, z) in marks(place).Places)
            _places.Add(new MapPin(MapPinKind.Marked, new Vector2(x + 0.5f, z + 0.5f), 0f, MapPlaces.LabelOf(place),
                MapPlaces.NameOf(place)));
        // A dungeon of a kind no longer loaded (or no longer mapped) has no icon to show
        foreach (var mark in dungeons.Items)
        {
            if (mark.Dungeon == DungeonDiscovery.PyramidMark)
                _places.Add(new MapPin(MapPinKind.Dungeon, new Vector2(mark.X + 0.5f, mark.Z + 0.5f), 0f,
                    DungeonDiscovery.PyramidLabel, DungeonDiscovery.PyramidIcon));
            else if (mark.Dungeon == DungeonDiscovery.GardenMark)
                _places.Add(new MapPin(MapPinKind.Dungeon, new Vector2(mark.X + 0.5f, mark.Z + 0.5f), 0f,
                    DungeonDiscovery.GardenLabel, DungeonDiscovery.GardenMark));
            else if (mark.Dungeon == DungeonDiscovery.ShrineMark)
                _places.Add(new MapPin(MapPinKind.Dungeon, new Vector2(mark.X + 0.5f, mark.Z + 0.5f), 0f,
                    DungeonDiscovery.ShrineLabel, DungeonDiscovery.ShrineMark));
            else if (DungeonRegistry.All.FirstOrDefault(s => s.Name == mark.Dungeon) is { MapIcon: { } icon } spec)
                _places.Add(new MapPin(MapPinKind.Dungeon, new Vector2(mark.X + 0.5f, mark.Z + 0.5f), 0f, spec.MapLabel, icon));
        }
        // Last, so a waypoint set on a place draws over its icon
        if (waypoints == null) return;
        _places.AddRange(waypoints.Items.Select(w =>
            new MapPin(w.IsDeath ? MapPinKind.Death : MapPinKind.Waypoint, w.Middle, 0f, w.Name, Color: w.Color)));
    }
}
