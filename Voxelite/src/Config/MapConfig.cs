namespace VoxelEngine.Config;

/// <summary>
/// Map tuning: which slice the map shows (the cave slice's probe, step and depth, the layer switch delay), how much
/// of the world it scans and keeps, the tile colors it shades with, the top-right minimap's size, scale and layer change, and the
/// [M] map screen's zoom range and pins.
/// </summary>
public static class MapConfig
{
    // --- Layer choice (MapLayer, MapLayerSelector) ---
    // Cells above the eye searched for an occluding block: one there means the player is under a roof (a cave, a
    // house) and the map shows the cave slice at head height instead of the surface. Taller than any hall of the
    // underground jungle (UnderJungleConfig.MaxHallHeight and its floor's hollows)
    public const int RoofProbeCells = 64;
    // The cave slice's top follows the eye in steps of this many cells, so walking a slope rescans it rarely
    public const int CaveSliceStep = 4;
    // Cells above the eye's cell the cave slice starts at (a floor one block up stays visible)
    public const int CaveSliceHeadroom = 2;
    // How deep the cave slice looks below its top for a floor before giving up (a pit)
    public const int CaveScanDepth = 32;
    // The sky layer takes over once the eye is this far below the lowest sky island cell
    public const int SkyLayerMargin = 24;
    // The sky map's tiers: each tier's top lies this far over the one below (MapLayer.SkyTier), and an eye takes the
    // lowest tier whose top is at least SkyTierHeadroom over it, so the island underfoot and its trees show
    public const int SkyTierStep = 120;
    public const int SkyTierHeadroom = 40;
    // How long a different layer must hold before the map switches to it, so a cave mouth or a doorway never flickers
    public const float LayerSwitchSeconds = 0.6f;

    // --- Scanning (MapTracker) ---
    // Chunk columns around the player kept scanned; the streaming radius, so the map shows everything loaded
    public const int ScanRadiusChunks = StreamingConfig.ChunkRadius;
    // Tiles (chunk columns) rescanned at most, nearest first: a second, and in one frame however long it was. Per second
    // because a column streaming in changes once for every chunk meshed in it, and a high framerate would scan it for each
    public const int TilesPerSecond = 720;
    public const int TilesPerFrame = 12;
    // The frame's scans stop once they took this long, after one at least: a tile is 0.1 ms on a desktop and 0.4 on a laptop
    // whose cores are all busy, so twelve of them were 5 ms there
    public const double ScanBudgetMs = 1.0;
    // Explored tiles kept for the session at most; past it the farthest go first
    public const int MaxTiles = 16384;

    // --- Tile colors (MapColumnScanner), sRGB ---
    // Brightness change per cell a column stands above (or below) its northern neighbor, and the step cap
    public const float ReliefStep = 0.07f;
    public const int ReliefMaxSteps = 3;
    // Fluid darkens per cell of depth to its floor, down to this share of its color, counting at most MaxFluidDepth
    public const float FluidDepthDarken = 0.06f;
    public const float FluidMinShade = 0.5f;
    public const int MaxFluidDepth = 8;
    // A cave slice that starts inside rock, and one that finds no floor within its depth
    public static readonly (byte R, byte G, byte B) RockColor = (34, 32, 30);
    public static readonly (byte R, byte G, byte B) PitColor = (8, 8, 10);
    // A cave floor darkens per cell it lies below the slice top, down to this share
    public const float CaveDepthDarken = 0.025f;
    public const float CaveMinShade = 0.45f;

    // --- Minimap (MinimapRenderer, MapLayout) ---
    // Side (square) or diameter (round) in canvas units, its gap from the top-right corner and its frame
    public const float MinimapSize = 200f;
    public const float MinimapMargin = 14f;
    public const float MinimapFrame = 3f;
    /// <summary>How far the minimap's cast rim reaches out of its box, into the margin.</summary>
    public const float MinimapRim = 13f;
    // Canvas units per block: 200 units show 100 blocks across
    public const float MinimapScale = 2f;

    // --- The minimap's layer change (MapReveal, MapRenderer) ---
    // How long the new layer's circle takes from the center to the whole minimap
    public const float RevealSeconds = 0.5f;
    // Chunk columns around the player that must have a tile before the circle opens, and how long that may hold it
    public const int RevealReadyChunks = 3;
    public const float RevealMaxWaitSeconds = 0.35f;
    // A map step longer than this, or one that moved the player farther than RevealCutBlocks (half the minimap's span),
    // is a cut: the HUD was hidden or the player teleported, and the layer changes with no circle
    public const float RevealCutSeconds = 0.5f;
    public const float RevealCutBlocks = MinimapSize * 0.5f / MinimapScale;
    // The bright rim of the growing circle, in canvas units, and its opacity
    public const float RevealRim = 2f;
    public const float RevealRimOpacity = 0.75f;
    // Blocks past the minimap's edge its textures are made ahead for, so the picture a layer leaves behind still covers
    // the map as the player moves on (a cave slice's tiles are gone by then)
    public const float RevealAheadBlocks = 32f;

    // --- Map screen (MapScreenRenderer, MapScreenView) ---
    // Canvas units per block: the zoom range, the default (CENTER) and the factor one wheel notch multiplies it by
    public const float MinZoom = 0.25f;
    public const float MaxZoom = 8f;
    public const float DefaultZoom = 2f;
    public const float ZoomStep = 1.2f;
    // Canvas units the pointer travels with the button down before a press becomes a pan
    public const float DragThreshold = 6f;

    // --- Pins ---
    // Arrow and icon (waystone, tower, tamed animal) sizes in canvas units, on the minimap and on the map screen
    public const float PlayerPinSize = 16f;
    public const float MobPinSize = 11f;
    public const float PlacePinSize = 16f;
    // Gap from the map screen's edge (and from its title row and hint line) to the pins held there
    public const float RimInset = 18f;
    // Another player's name under their pin: its size against the UI's small text, the height kept for it, and the gap
    // between the two
    public const float PinNameScale = 0.8f;
    public const float PinNameHeight = 10f;
    public const float PinNameGap = 1f;
    // A pointer within this many canvas units of an icon pin names it on the map screen
    public const float PlaceHoverRadius = 12f;
}
