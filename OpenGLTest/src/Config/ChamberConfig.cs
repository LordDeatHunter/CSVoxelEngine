namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the chamber caves (<see cref="VoxelEngine.WorldGen.Chambers.ChamberCaves"/>, Dynamic only): domed rooms
/// from signed distances on a jittered 3D grid, joined to their neighbors by passages and furnished with landforms.
/// </summary>
public static class ChamberConfig
{
    /// <summary>Whether worldgen digs chambers at all (Dynamic worlds only).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("ChamberCaves");

    /// <summary>The site grid: one candidate per cell, this wide and this tall.</summary>
    public const int CellBlocks = 96;
    public const int CellHeight = 64;

    /// <summary>How far a site's center may stray from its cell's center, as a share of the cell.</summary>
    public const float Jitter = 0.6f;

    /// <summary>The chance a cell holds a chamber, from the shallowest band to the deep one (by floor y).</summary>
    public const float ChanceShallow = 0.42f;
    public const float ChanceDeep = 0.66f;
    public const float ChanceShallowY = -60f;
    public const float ChanceDeepY = -300f;

    /// <summary>A chamber's horizontal radius: skewed toward the small end, so the biggest are rare.</summary>
    public const float MinRadius = 6f;
    public const float MaxRadius = 30f;
    public const float RadiusSkew = 1.7f;

    /// <summary>A rare great hall (only below <see cref="GreatHallMaxY"/>), its chance rising with depth.</summary>
    public const float GreatHallChanceShallow = 0.02f;
    public const float GreatHallChanceDeep = 0.07f;
    public const float GreatHallMaxY = -150f;
    public const float GreatHallMinRadius = 32f;
    public const float GreatHallMaxRadius = 44f;

    /// <summary>The second horizontal axis as a share of the first, and the dome's height as a share of the radius.</summary>
    public const float MinAspect = 0.6f;
    public const float MinHeightShare = 0.42f;
    public const float MaxHeightShare = 0.8f;
    public const float MaxHeight = 30f;

    /// <summary>How far the dome's apex leans off its floor center, as a share of the radius.</summary>
    public const float MaxLean = 0.35f;

    /// <summary>How much the floor tilts (blocks of rise per block) and how high scree climbs at the foot of a wall.</summary>
    public const float MaxFloorTilt = 0.12f;
    public const float MaxScree = 4f;

    /// <summary>Satellite domes beside the main one: their count, size as a share of the main radius and floor offset.</summary>
    public const int MaxSatellites = 2;
    public const float SatelliteMinShare = 0.35f;
    public const float SatelliteMaxShare = 0.7f;
    public const float SatelliteMaxDrop = 9f;

    /// <summary>The rock a chamber keeps over its top under the lowest ground round it, and the rock over the barrier.</summary>
    public const int MinCover = 22;
    public const int BarrierMargin = 14;

    /// <summary>A cell is never carved this close under its own column's top, whatever the site's check said.</summary>
    public const int MinCellCover = 10;

    /// <summary>Links: neighbors at most this far apart (horizontally, as a share of the cell, and vertically, blocks)
    /// may join; a pair joins when its roll is under the chance, and every chamber joins its nearest neighbor.</summary>
    public const float LinkMaxReach = 1.5f;
    public const int LinkMaxRise = 48;
    public const float LinkChance = 0.25f;

    /// <summary>Passage widths (half, across) and heights over the floor per kind.</summary>
    public const float ArchMinWidth = 4.5f;
    public const float ArchMaxWidth = 8f;
    public const float ArchMinHeight = 6f;
    public const float ArchMaxHeight = 11f;
    public const float SqueezeMinWidth = 1.6f;
    public const float SqueezeMaxWidth = 2.4f;
    public const float SqueezeMinHeight = 2.6f;
    public const float SqueezeMaxHeight = 3.6f;
    public const float TunnelMinWidth = 2.6f;
    public const float TunnelMaxWidth = 4.2f;
    public const float TunnelMinHeight = 3.8f;
    public const float TunnelMaxHeight = 6f;

    /// <summary>Floors this far apart or more join by a drop (a level run ending in a lip) rather than a slope.</summary>
    public const float DropMinRise = 7f;

    /// <summary>How far a passage bows sideways, as a share of its length.</summary>
    public const float MaxBend = 0.22f;

    /// <summary>A passage's mouths: how much wider and taller the bore flares where it meets a room, over what share of
    /// its length at each end.</summary>
    public const float MouthFlare = 0.7f;
    public const float MouthLength = 0.22f;

    /// <summary>A passage's swells between the mouths: how far the width swings either way (the roof half as far), one
    /// swell per this many blocks of run.</summary>
    public const float PassageSwell = 0.22f;
    public const float PassageSwellLength = 26f;

    /// <summary>A passage's node room: runs from this many blocks get one at this chance, its radius this share of the
    /// run within the bounds, its dome this share of the radius tall.</summary>
    public const float NodeMinRun = 40f;
    public const float NodeChance = 0.75f;
    public const float NodeRunShare = 0.13f;
    public const float NodeMinRadius = 5f;
    public const float NodeMaxRadius = 11f;
    public const float NodeHeightShare = 0.85f;

    /// <summary>The lobes a dome's outline swells into: two to four, this share of the radius deep.</summary>
    public const float MinLobe = 0.06f;
    public const float MaxLobe = 0.18f;

    /// <summary>The smooth minimum's blend width: how softly rooms and passages run into each other.</summary>
    public const float Blend = 5f;

    /// <summary>The low-frequency warp of the whole shape: its lattice spacing and amplitude across and up.</summary>
    public const float WarpSpacing = 36f;
    public const float WarpAcross = 6f;
    public const float WarpUp = 1.5f;

    /// <summary>The finer wall and roof noise: its spacing and amplitude (none on the floor).</summary>
    public const float DetailSpacing = 11f;
    public const float DetailAmplitude = 2.4f;

    /// <summary>The floor's gentle roll: its spacing and amplitude.</summary>
    public const float RollSpacing = 19f;
    public const float RollAmplitude = 1.6f;

    /// <summary>The site and its satellites' caches.</summary>
    public const int CacheCapacity = 8192;
    public const int CacheGenerations = 4;

    /// <summary>Landforms: a chamber this wide (radius) or more takes a second theme, this wide a third.</summary>
    public const float SecondThemeRadius = 16f;
    public const float ThirdThemeRadius = 26f;

    /// <summary>Forms per theme: one per this much floor area (blocks squared), at least one.</summary>
    public const float FormArea = 220f;
    public const int MaxFormsPerTheme = 14;

    /// <summary>Pillar waist radius (the brief's 3 to 12 blocks through) and how much it flares into floor and roof.</summary>
    public const float PillarMinWaist = 1.5f;
    public const float PillarMaxWaist = 6f;
    public const float PillarMinFlare = 0.6f;
    public const float PillarMaxFlare = 1.4f;
    public const float PillarMaxLean = 0.18f;

    /// <summary>A great hall or any chamber this wide always takes a row or ring of pillars.</summary>
    public const float AlwaysPillarRadius = 24f;
}
