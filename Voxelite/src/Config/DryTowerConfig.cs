namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the dry towers (<c>WorldGen/DryTowers/</c>, Dynamic worlds only): rare landmark rows of two to four colossal,
/// sheer rock towers in the steppe, the savanna and the desert, parted by clefts down to their feet and standing on the
/// shoulder of a long scree slope, like the Tre Cime.
/// </summary>
public static class DryTowerConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("DryTowers");

    // --- Sites (DryTowerSites): one group per CellBlocks cell, rolled with Chance. Of up to SpotTries spots the first
    // MaxCandidates whose land fits are laid out, and the first of those clear of every other landform is the group ---
    public const int CellBlocks = 1536;
    public const float Chance = 1f;
    public const int SpotTries = 1200;
    public const int MaxCandidates = 24;
    // The farthest a column of a group may lie from its center: the longest row and the longest scree slope. A center keeps
    // it off its cell's edges, so two groups never overlap
    public const int Reach = 310;
    // A ring of points whose climate is judged before a spot's group is laid out
    public const float OuterRing = 150f;
    // The whole slope is sampled every SampleStep blocks. It is a rise over the land, so it may run over hills
    // (MaxGroundSpread), across a ravine and, thinning to nothing, down to a river; from the feet out to InnerSlope of its
    // length the ground is dry, uncut and within MaxInnerSpread, and within MaxTowerGroundSpread under one tower
    public const int SampleStep = 16;
    public const float MaxGroundSpread = 76f;
    public const float InnerSlope = 0.4f;
    public const float MaxInnerSpread = 31f;
    public const float MaxTowerGroundSpread = 17f;
    public const int MinGroundAboveSea = 1;
    // The slope is held against the other landforms in square tiles of this side, the landmarks LandmarkGap blocks wider.
    // None may lie within CoreClear blocks of a tower; farther out the scree banks down to nothing before them, at most
    // BankSlope steep
    public const int ClearTile = 8;
    public const int LandmarkGap = 4;
    public const float CoreClear = 5f;
    public const float BankSlope = 0.75f;
    // The highest cell a tower may reach (under the clouds), and the least height worth building once it is cut to that
    public const int MaxTopY = 154;
    public const float MinTallest = 66f;

    // --- The row ---
    public const float TwoShare = 0.24f;
    public const float ThreeShare = 0.5f;
    // Four towers are each this much smaller, so the row stays within Reach
    public const float FourScale = 0.74f;
    public const float MinScale = 0.86f;
    public const float MaxScale = 1.06f;
    // Clefts: the least gap between two towers' feet, now and then a wide one
    public const float MinCleft = 3.5f;
    public const float MaxCleft = 6.5f;
    public const float WideCleftChance = 0.18f;
    public const float MinWideCleft = 12f;
    public const float MaxWideCleft = 20f;
    // How far a tower stands off the row's line, and how far it is turned off it (radians)
    public const float MaxStagger = 9f;
    public const float MaxTurn = 0.24f;

    // --- One tower ---
    public const float MinHeight = 84f;
    public const float MaxHeight = 112f;
    // A lesser tower's height as a share of the tallest
    public const float MinLesser = 0.62f;
    public const float MaxLesser = 0.94f;
    // Half the foot along the row and across it
    public const float MinHalfLength = 25f;
    public const float MaxHalfLength = 38f;
    public const float MinHalfWidth = 21f;
    public const float MaxHalfWidth = 30f;
    // Corners cut off the plan: how many, and how deep (the cut's distance as a share of the corner's)
    public const int MaxCorners = 4;
    public const float MinCornerCut = 0.7f;
    public const float MaxCornerCut = 0.88f;
    public const float FaceTurn = 0.14f;

    // --- Faces ---
    // The lean of a face: blocks it steps back per block of height
    public const float MinBatter = 0.018f;
    public const float MaxBatter = 0.05f;
    // The foot splays out over FootWidth blocks up to a share of the height
    public const float MinFootWidth = 1.5f;
    public const float MaxFootWidth = 4f;
    public const float MinFootShare = 0.08f;
    public const float MaxFootShare = 0.2f;
    // A ledge where the face steps back: chance, width, height share
    public const float LedgeChance = 0.55f;
    public const float MaxLedge = 3.4f;
    // Buttresses: upright strips this wide standing up to this far in or out, some ending in a bench below the crown
    public const float ButtressWidth = 11f;
    public const float ButtressDepth = 5.5f;
    public const float BenchChance = 0.42f;
    public const float MinBench = 2.5f;
    public const float MaxBench = 5.5f;
    // Columns and flutes within a buttress
    public const float ColumnWidth = 4.2f;
    public const float ColumnDepth = 2f;
    public const float FluteWidth = 1.7f;
    public const float FluteShare = 0.35f;
    // Cracks between two buttresses
    public const float CrackChance = 0.62f;
    public const float MinCrackHalf = 0.6f;
    public const float MaxCrackHalf = 1.25f;
    public const float MinCrackDepth = 3f;
    public const float MaxCrackDepth = 7.5f;

    // --- Crowns ---
    // Every crown is broken in blocks this wide, up to this deep, and again in small ones
    public const float CrownBlock = 5.5f;
    public const float CrownJag = 5f;
    public const float CrownChip = 2f;
    public const float MinTooth = 10f;
    public const float MaxTooth = 17f;
    public const float MinBladeSlope = 0.8f;
    public const float MaxBladeSlope = 1.3f;
    public const float BladeBack = 3.6f;
    public const float RoundedDrop = 0.44f;

    // --- The scree slope ---
    // How high the towers' feet stand over the land, and how much of that is left at the row's low end
    public const float MinShoulder = 27f;
    public const float MaxShoulder = 38f;
    public const float MinLowEnd = 0.5f;
    public const float MaxLowEnd = 0.85f;
    // The slope's length in front of and behind the row, stretched past the row's high end
    public const float MinFront = 94f;
    public const float MaxFront = 128f;
    public const float MinBack = 66f;
    public const float MaxBack = 90f;
    public const float HighEndStretch = 0.2f;
    public const float MinSag = 1.7f;
    public const float MaxSag = 2.15f;
    // The cone of debris out of every cleft, and the slope's swells
    public const float FanHeight = 3f;
    public const float FanWidth = 7f;
    public const float FanSpread = 0.35f;
    public const float SwellSpacing = 32f;
    public const float SwellHeight = 2.2f;
    public const float RoughSpacing = 8f;
    public const float RoughHeight = 1.3f;
    // The slope's cover: whole up to a share of its length, thinning in patches to the land's own at its foot
    public const float WholeScree = 0.38f;
    public const float ScreeEnd = 1.06f;
    public const float ScreePatch = 4.5f;
    public const int ScreeDepth = 3;
    // The two-tone slopes (buff, sand): rubble where the streaks and the debris add up past RubbleLine, FaceDebris blocks
    // the reach of what lies under the faces
    public const float RubbleLine = 0.8f;
    public const float DebrisWeight = 0.6f;
    public const float FaceDebris = 7f;

    // --- Boulders off the faces: one candidate per BoulderCell, most in the lower half of the slope and just past it ---
    public const int BoulderCell = 15;
    public const float BoulderChance = 0.6f;
    public const float MinBoulder = 1.2f;
    public const float MaxBoulder = 5.6f;
    public const float BoulderEnd = 1.18f;

    // --- What grows and lies round it ---
    // No tree on the slope up to this share of its length; past it only TreeKeep of them out to TreeMargin blocks
    public const float TreeFree = 0.92f;
    public const float TreeKeep = 0.3f;
    public const float TreeMargin = 26f;
    public const float ScatterClearance = 4f;

    // --- Cache ---
    public const int CacheCapacity = 128;
    public const int CacheGenerations = 4;
}
