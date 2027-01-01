using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Hell.BasaltRuins;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Sky.Caves;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;
using VoxelEngine.WorldGen.UnderJungle;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Structures;

/// <summary>
/// Finds structures from worldgen alone (<c>/locate</c>): a site is a pure function of its cell and the seed, so no chunk has
/// to be loaded. Only a world holding the real seed may call it, which is singleplayer or a server, never a client (it
/// streams its terrain and holds no seed). Runs on the main thread on demand, never per frame: a candidate's site verdict
/// may build on a cache miss.
/// </summary>
public static class StructureLocator
{
    /// <summary>
    /// The battle tower nearest column (<paramref name="x"/>, <paramref name="z"/>) among the tower cells within
    /// <paramref name="maxRings"/> Chebyshev rings of that column's own cell, or false when none of them holds one. Rolling
    /// every spot of every cell of the window is only a hash; the rolled spots are then judged nearest first, so only the
    /// cells with one nearer than the answer pay their cached site verdict. A site <paramref name="skip"/> reports true for (its center column) is
    /// passed over: a tower whose king fell is a ruin, no longer a tower to find, and one already on a map is not found again.
    /// </summary>
    public static bool TryFindTower(int x, int z, int maxRings, out StructureLocation location,
        Func<int, int, bool>? skip = null, IWorldSource? source = null)
    {
        location = default;
        if (!WorldGenerationConfig.TowersEnabled || maxRings < 0) return false;

        var homeX = TowerPlacement.CellOf(x);
        var homeZ = TowerPlacement.CellOf(z);
        var candidates = new List<(double DistanceSquared, int CellX, int CellZ, int CenterX, int CenterZ)>();
        for (var cellX = homeX - maxRings; cellX <= homeX + maxRings; cellX++)
        for (var cellZ = homeZ - maxRings; cellZ <= homeZ + maxRings; cellZ++)
        for (var attempt = 0; attempt < WorldGenerationConfig.TowerSiteTries; attempt++)
        {
            if (!TowerPlacement.TryRoll(cellX, cellZ, attempt, out _, out var cx, out var cz, out _)) continue;
            var dx = (double)cx - x;
            var dz = (double)cz - z;
            candidates.Add((dx * dx + dz * dz, cellX, cellZ, cx, cz));
        }

        // Exact, not a heuristic: a site's center is the center of the spot that suited, so ascending spot distance is
        // ascending site distance once a cell's other spots are passed over, and the first accepted site is the nearest.
        // The tuple order is lexicographic, so ties break by cell and the answer is deterministic.
        candidates.Sort();
        foreach (var (_, cellX, cellZ, cx, cz) in candidates)
        {
            if (!TowerPlacement.TryGetSite(cellX, cellZ, out var site)) continue;
            if (site.CenterX != cx || site.CenterZ != cz) continue;
            if (skip != null && skip(site.CenterX, site.CenterZ)) continue;
            // An imported map that covers any of the footprint holds its own terrain there, not the generated tower
            if (Covers(source, site.MinX, site.MinZ, site.MaxX, site.MaxZ)) continue;
            location = LocationOf(site, x, z);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The volcano nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/> rings of
    /// volcano cells (<see cref="VolcanoSites.TryFindNearest"/>; only the Dynamic profile raises volcanoes): its center at
    /// the crater's lava floor, and a landing on the cone's rim west of the crater, just past the top of the caldera wall
    /// (<see cref="WorldGenerationConfig.VolcanoWallWidth"/>), overlooking the lava from outside the owned caldera. The
    /// location's column is the volcano's axis, the way down into its dungeon. A volcano <paramref name="skip"/> reports
    /// true for (that column) is passed over, as is one an imported map in <paramref name="source"/> covers.
    /// </summary>
    public static bool TryFindVolcano(int x, int z, int maxRings, out StructureLocation location,
        IWorldSource? source = null, Func<int, int, bool>? skip = null)
    {
        location = default;
        if (!VolcanoSites.TryFindNearest(x, z, maxRings, out var site,
                source == null && skip == null ? null : s =>
                    skip?.Invoke((int)MathF.Floor(s.X), (int)MathF.Floor(s.Z)) == true
                    || Covers(source, (int)MathF.Floor(s.X - s.Radius), (int)MathF.Floor(s.Z - s.Radius),
                        (int)MathF.Ceiling(s.X + s.Radius), (int)MathF.Ceiling(s.Z + s.Radius))))
            return false;
        var landX = (int)MathF.Floor(site.X - site.CraterRadius - WorldGenerationConfig.VolcanoWallWidth
            - WorldGenerationConfig.VolcanoLocateLandingGapBlocks);
        var landZ = (int)MathF.Floor(site.Z);
        var dx = (double)site.X - x;
        var dz = (double)site.Z - z;
        location = new StructureLocation((int)MathF.Floor(site.X), site.Floor + 1, landZ,
            landX, RuinPlacement.HeightAt(landX, landZ) + 1, landZ, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>Whether <paramref name="source"/> supplies any chunk column the block box touches itself (an imported
    /// map), where no generated structure stands; false for a null source or worldgen.</summary>
    internal static bool Covers(IWorldSource? source, int minX, int minZ, int maxX, int maxZ)
    {
        if (source == null) return false;
        for (var cx = VoxelCoords.WorldToChunk(minX); cx <= VoxelCoords.WorldToChunk(maxX); cx++)
        for (var cz = VoxelCoords.WorldToChunk(minZ); cz <= VoxelCoords.WorldToChunk(maxZ); cz++)
            if (source.Supplies(cx, cz)) return true;
        return false;
    }

    /// <summary>
    /// The spider den nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/> den
    /// cells (<see cref="Dens.SpiderDenSites.TryFindNearest"/>): its heart, and a landing on its floor two blocks east of
    /// the heart chest, inside the cavern. A den <paramref name="skip"/> reports true for (its heart's column) is passed
    /// over, as is one an imported map in <paramref name="source"/> covers.
    /// </summary>
    public static bool TryFindDen(int x, int z, int maxRings, out StructureLocation location, IWorldSource? source = null,
        Func<int, int, bool>? skip = null)
    {
        location = default;
        if (!Dens.SpiderDenSites.TryFindNearest(x, z, maxRings, out var site,
                source == null && skip == null ? null : s => skip?.Invoke(s.Heart.X, s.Heart.Z) == true
                    || Covers(source, (int)MathF.Floor(s.CenterX - s.RadiusX), (int)MathF.Floor(s.CenterZ - s.RadiusZ),
                    (int)MathF.Ceiling(s.CenterX + s.RadiusX), (int)MathF.Ceiling(s.CenterZ + s.RadiusZ))))
            return false;
        var (heartX, heartY, heartZ) = site.Heart;
        var dx = (double)heartX - x;
        var dz = (double)heartZ - z;
        location = new StructureLocation(heartX, heartY, heartZ, heartX + 2, heartY, heartZ, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The igloo nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/> igloo
    /// cells (<see cref="Igloos.IglooSites.TryFindNearest"/>): its fire pit, and a landing on the doorstep outside its
    /// crawl tunnel.
    /// </summary>
    public static bool TryFindIgloo(int x, int z, int maxRings, out StructureLocation location)
    {
        location = default;
        if (!Igloos.IglooSites.TryFindNearest(x, z, maxRings, out var site)) return false;
        var (doorX, doorY, doorZ) = site.Doorstep;
        var dx = (double)site.CenterX - x;
        var dz = (double)site.CenterZ - z;
        location = new StructureLocation(site.CenterX, site.Ground + 1, site.CenterZ, doorX, doorY, doorZ,
            Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The shipwreck nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/> of its
    /// cells (<see cref="Coast.Wrecks.ShipwreckSites.TryFindNearest"/>): its chest, and a landing on the sand before its broken
    /// end. One an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static bool TryFindShipwreck(int x, int z, int maxRings, out StructureLocation location, IWorldSource? source = null)
    {
        location = default;
        const int reach = ShipwreckConfig.Reach;
        if (!Coast.Wrecks.ShipwreckSites.TryFindNearest(x, z, maxRings, out var site, source == null ? null : s =>
                Covers(source, s.CenterX - reach, s.CenterZ - reach, s.CenterX + reach, s.CenterZ + reach))) return false;
        var (stepX, stepZ) = Coast.Wrecks.ShipwreckSite.StepOf(site.Inland);
        var landX = site.CenterX - stepX * (reach - 2);
        var landZ = site.CenterZ - stepZ * (reach - 2);
        var chest = site.Blueprint.ChestCell;
        var dx = (double)site.CenterX - x;
        var dz = (double)site.CenterZ - z;
        location = new StructureLocation(site.CenterX + chest.X, site.Ground + chest.Y, site.CenterZ + chest.Z, landX,
            Math.Max(RuinPlacement.HeightAt(landX, landZ), WorldGenerationConfig.SeaLevel) + 1, landZ, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The wide beach nearest column (<paramref name="x"/>, <paramref name="z"/>) within
    /// <see cref="BeachConfig.LocateBlocks"/> (<see cref="Coast.WideBeaches.TryFindNearest"/>), a landing on its sand. A column
    /// an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static bool TryFindBeach(int x, int z, out StructureLocation location, IWorldSource? source = null)
    {
        location = default;
        if (!Coast.WideBeaches.TryFindNearest(x, z, source == null ? null : (bx, bz) => Covers(source, bx, bz, bx, bz),
                out var beachX, out var beachZ)) return false;
        var y = Math.Max(RuinPlacement.HeightAt(beachX, beachZ), WorldGenerationConfig.SeaLevel) + 1;
        var dx = (double)beachX - x;
        var dz = (double)beachZ - z;
        location = new StructureLocation(beachX, y, beachZ, beachX, y, beachZ, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The sky people's site of <paramref name="kind"/> nearest column (<paramref name="x"/>, <paramref name="z"/>) within
    /// <paramref name="maxRings"/> of its cells (<see cref="SkyHomes.TryFindNearest"/>; only the Dynamic profile has them):
    /// where its path begins, which is the landing too. One an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static bool TryFindSkyHome(SkyHomeSiteKind kind, int x, int z, int maxRings, out StructureLocation location,
        IWorldSource? source = null)
    {
        location = default;
        if (!SkyHomes.TryFindNearest(kind, x, z, maxRings, out var site,
                source == null ? null : s => Covers(source, s.MinX, s.MinZ, s.MaxX, s.MaxZ))) return false;
        var dx = (double)site.X - x;
        var dz = (double)site.Z - z;
        location = new StructureLocation(site.X, site.Y + 1, site.Z, site.X, site.Y + 1, site.Z, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The sky island carrying <paramref name="feature"/> nearest the point (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>), height counted in, within <see cref="SkyWonderConfig.LocateBlocks"/>
    /// (<see cref="SkyWonderSites.TryFindNearest"/>; only the Dynamic profile has them): the spot to look at it from, which
    /// is the landing too. One an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    internal static bool TryFindSkyWonder(SkyIslandFeature feature, int x, int y, int z, out StructureLocation location,
        IWorldSource? source = null)
    {
        location = default;
        if (SkyWonderSites.TryFindNearest(feature, x, y, z, SkyWonderConfig.LocateBlocks, source == null ? null
                : p => Covers(source, p.X - p.Radius, p.Z - p.Radius, p.X + p.Radius, p.Z + p.Radius)) is not { } plan
            || SkyWonderSites.LandingOn(plan) is not { } at) return false;
        location = SkyLocation(at, x, y, z);
        return true;
    }

    /// <summary><see cref="TryFindSkyWonder"/> for the nearest sky island with caves in it (<see cref="SkyCaveSites.TryFindNearest"/>),
    /// landing just inside a mouth.</summary>
    internal static bool TryFindSkyCave(int x, int y, int z, out StructureLocation location, IWorldSource? source = null)
    {
        location = default;
        if (SkyCaveSites.TryFindNearest(x, y, z, source == null ? null
                : p => Covers(source, p.X - p.Radius, p.Z - p.Radius, p.X + p.Radius, p.Z + p.Radius)) is not { } plan) return false;
        location = SkyLocation(plan.Body.Caves!.Landing, x, y, z);
        return true;
    }

    // A spot in the sky that is its own landing, its distance counted in height too
    private static StructureLocation SkyLocation((int X, int Y, int Z) at, int x, int y, int z)
    {
        double dx = at.X - x, dy = at.Y - y, dz = at.Z - z;
        return new StructureLocation(at.X, at.Y, at.Z, at.X, at.Y, at.Z, Math.Sqrt(dx * dx + dy * dy + dz * dz));
    }

    /// <summary>
    /// The sleeping forest ent nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/>
    /// ent cells (<see cref="Ents.EntSites.TryFindNearest"/>; only the Dynamic profile has them): the foot of its trunk, and
    /// a landing before its face. One <paramref name="slain"/> reports true for (its cell) is passed over, as is one an
    /// imported map in <paramref name="source"/> covers.
    /// </summary>
    public static bool TryFindEnt(int x, int z, int maxRings, out StructureLocation location,
        Func<int, int, bool>? slain = null, IWorldSource? source = null)
    {
        location = default;
        if (!Ents.EntSites.TryFindNearest(x, z, maxRings, out var site,
                s => slain?.Invoke(s.CellX, s.CellZ) == true || Covers(source, s.X, s.Z, s.X, s.Z))) return false;
        var (frontX, frontZ) = site.Front;
        var landX = site.X + frontX * ForestEntConfig.LocateLandingBlocks;
        var landZ = site.Z + frontZ * ForestEntConfig.LocateLandingBlocks;
        var dx = (double)site.X - x;
        var dz = (double)site.Z - z;
        location = new StructureLocation(site.X, site.Ground + 1, site.Z,
            landX, RuinPlacement.HeightAt(landX, landZ) + 1, landZ, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The desert pyramid nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/>
    /// pyramid cells (<see cref="PyramidPlacement.TryFindNearest"/>), or false when there is none (every world but a
    /// Dynamic one): the mouth of its entrance tunnel on its base row (the column a pyramid map marks, and the one
    /// <paramref name="skip"/> is asked about), and a landing a few blocks out down its approach. A
    /// pyramid an imported map in <paramref name="source"/> covers is skipped. Pure and thread-safe.
    /// </summary>
    public static bool TryFindPyramid(int x, int z, int maxRings, out StructureLocation location,
        IWorldSource? source = null, Func<int, int, bool>? skip = null)
    {
        location = default;
        if (!PyramidPlacement.TryFindNearest(x, z, maxRings, out var site,
                source == null && skip == null ? null : s =>
                    skip?.Invoke(s.EntranceMouth.X, s.EntranceMouth.Z) == true
                    || Covers(source, s.MinX, s.MinZ, s.MaxX, s.MaxZ)))
            return false;
        var (mouthX, mouthZ) = site.EntranceMouth;
        var (landX, landZ) = site.ToWorld(-site.HalfWidth - PyramidShape.PorchDepth - PyramidConfig.LocateLandingGapBlocks, 0);
        var column = ColumnCache.Get(landX >> Chunk.SizeShift, landZ >> Chunk.SizeShift);
        var ground = column.Heights[((landX & Chunk.SizeMask) << Chunk.SizeShift) | (landZ & Chunk.SizeMask)];
        var dx = (double)mouthX - x;
        var dz = (double)mouthZ - z;
        location = new StructureLocation(mouthX, site.BaseY, mouthZ, landX, ground + 1, landZ, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The jungle shrine nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/> of its
    /// placement cells (<see cref="JungleShrinePlacement.TryFindNearest"/>), or false when there is none: the ground before
    /// its front stairs, where the teleport lands too. One an imported map in <paramref name="source"/> covers is skipped.
    /// Pure and thread-safe.
    /// </summary>
    public static bool TryFindShrine(int x, int z, int maxRings, out StructureLocation location, IWorldSource? source = null)
    {
        location = default;
        if (!JungleShrinePlacement.TryFindNearest(x, z, maxRings, out var site,
                source == null ? null : s => Covers(source, s.Bounds.MinX, s.Bounds.MinZ, s.Bounds.MaxX, s.Bounds.MaxZ)))
            return false;
        var (frontX, frontY, frontZ) = site.Front;
        var (dx, dz) = ((double)frontX - x, (double)frontZ - z);
        location = new StructureLocation(frontX, frontY, frontZ, frontX, RuinPlacement.HeightAt(frontX, frontZ) + 1, frontZ,
            Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The Lost Garden nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="maxRings"/> sky
    /// landmass cells (<see cref="GardenPlacement.TryFindNearest"/>), or false when there is none (every world but a
    /// Dynamic one): the column before the mouth of its hill on its ground row (the one a lost garden map marks, and the
    /// one <paramref name="skip"/> is asked about), and a landing a few blocks out on its path. A garden an imported map in
    /// <paramref name="source"/> covers is skipped. Pure and thread-safe.
    /// </summary>
    public static bool TryFindGarden(int x, int z, int maxRings, out StructureLocation location,
        IWorldSource? source = null, Func<int, int, bool>? skip = null)
    {
        location = default;
        if (!GardenPlacement.TryFindNearest(x, z, maxRings, out var site,
                source == null && skip == null ? null : s =>
                    skip?.Invoke(s.Mouth.X, s.Mouth.Z) == true || Covers(source, s.MinX, s.MinZ, s.MaxX, s.MaxZ)))
            return false;
        var (mouthX, mouthZ) = site.Mouth;
        var (landX, landZ) = site.ToWorld(GardenMouth.FaceU - GardenConfig.LocateLandingGapBlocks, 0);
        var dx = (double)mouthX - x;
        var dz = (double)mouthZ - z;
        location = new StructureLocation(mouthX, site.BaseY + 1, mouthZ, landX, site.BaseY + 1, landZ,
            Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The desert oil pool nearest column (<paramref name="x"/>, <paramref name="z"/>) among the pool cells within
    /// <paramref name="maxRings"/> rings of its own (<see cref="Desert.OilPools.TryFindNearest"/>), or false when none of
    /// them holds one (every world but a Dynamic one): its center on the oil's surface, and a landing on the first dry
    /// column of its shore walking out along +X.
    /// </summary>
    public static bool TryFindOilPool(int x, int z, int maxRings, out StructureLocation location)
    {
        location = default;
        if (!Desert.OilPools.TryFindNearest(x, z, maxRings, out var site)) return false;
        var landX = site.X;
        while (site.IsFluid(landX, site.Z)) landX++;
        var column = ColumnCache.Get(landX >> Chunk.SizeShift, site.Z >> Chunk.SizeShift);
        var ground = column.Heights[((landX & Chunk.SizeMask) << Chunk.SizeShift) | (site.Z & Chunk.SizeMask)];
        var dx = (double)site.X - x;
        var dz = (double)site.Z - z;
        location = new StructureLocation(site.X, site.Level, site.Z, landX, ground + 1, site.Z, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The desert salt flat nearest column (<paramref name="x"/>, <paramref name="z"/>) among the cells within
    /// <paramref name="maxRings"/> rings of its own (<see cref="Desert.SaltFlats.TryFindNearest"/>), or false when none of them
    /// holds one (every world but a Dynamic one): the middle of its pan, which is also the landing.
    /// </summary>
    public static bool TryFindSaltFlat(int x, int z, int maxRings, out StructureLocation location)
    {
        location = default;
        if (!Desert.SaltFlats.TryFindNearest(x, z, maxRings, out var site)) return false;
        var dx = (double)site.X - x;
        var dz = (double)site.Z - z;
        location = new StructureLocation(site.X, site.Level + 1, site.Z, site.X, site.Level + 1, site.Z, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The pit of quicksand or deep mud nearest column (<paramref name="x"/>, <paramref name="z"/>) within
    /// <paramref name="maxRings"/> chunk columns (<see cref="Mires.MirePits.TryFindNearest"/>), or false when there is none
    /// (every world but a Dynamic one): its middle on its surface, and a landing on the ground beside it along +X.
    /// </summary>
    public static bool TryFindMire(Mires.MireKind kind, int x, int z, int maxRings, out StructureLocation location)
    {
        location = default;
        if (!Mires.MirePits.TryFindNearest(kind, x, z, maxRings, out var pit)) return false;
        var landX = pit.X;
        while (pit.DepthAt(landX & Chunk.SizeMask, pit.Z & Chunk.SizeMask) > 0) landX++;
        var ground = ColumnCache.GetHeights(landX >> Chunk.SizeShift, pit.Z >> Chunk.SizeShift)
            [VoxelCoords.ColumnIndex(landX & Chunk.SizeMask, pit.Z & Chunk.SizeMask)];
        var (dx, dz) = ((double)pit.X - x, (double)pit.Z - z);
        location = new StructureLocation(pit.X, pit.Level + 1, pit.Z, landX, ground + 1, pit.Z, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// Open floor of the underground jungle in its hall nearest column (<paramref name="x"/>, <paramref name="z"/>), among
    /// the hall cells within <paramref name="maxRings"/> rings of that column's own, or false when none of them holds one
    /// (every world but a Dynamic one). A spot an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static bool TryFindUnderJungle(int x, int z, int maxRings, out StructureLocation location, IWorldSource? source = null)
    {
        location = default;
        if (!UnderJungleLand.TryFindNearest(x, z, maxRings, out var floor,
                source == null ? null : (fx, fz) => Covers(source, fx, fz, fx, fz)))
            return false;
        double dx = floor.X - x, dz = floor.Z - z;
        location = new StructureLocation(floor.X, floor.Y, floor.Z, floor.X, floor.Y + 1, floor.Z, Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The abandoned outpost nearest column (<paramref name="x"/>, <paramref name="z"/>) among the outpost cells within
    /// <paramref name="maxRings"/> rings of that column's own, or false when none of them holds one. The location is
    /// the hall's center on its floor, where the gallery lanes cross and no prop or hut stands. An outpost an imported
    /// map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static bool TryFindOutpost(int x, int z, int maxRings, out StructureLocation location, IWorldSource? source = null)
    {
        location = default;
        if (!Outposts.OutpostSites.TryFindNearest(x, z, maxRings, out var site,
                source == null ? null : s => Covers(source, (int)MathF.Floor(s.CenterX - s.RadiusX), (int)MathF.Floor(s.CenterZ - s.RadiusZ),
                    (int)MathF.Ceiling(s.CenterX + s.RadiusX), (int)MathF.Ceiling(s.CenterZ + s.RadiusZ))))
            return false;
        var dx = (double)site.CenterX - x;
        var dz = (double)site.CenterZ - z;
        location = new StructureLocation(site.CenterX, site.FloorY, site.CenterZ, site.CenterX, site.FloorY, site.CenterZ,
            Math.Sqrt(dx * dx + dz * dz));
        return true;
    }

    /// <summary>
    /// The railway station nearest column (<paramref name="x"/>, <paramref name="z"/>) among the railway cells within
    /// <paramref name="maxRings"/> rings of that column's own (<see cref="RailTunnels.RailNodes"/>), or false when none
    /// of them builds one. The location is the station's center on its track; the landing is the middle of its platform.
    /// A station an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static bool TryFindRailway(int x, int z, int maxRings, out StructureLocation location, IWorldSource? source = null)
    {
        location = default;
        var best = double.MaxValue;
        foreach (var station in RailTunnels.RailNodes.StationsNear(x, z, maxRings))
        {
            var (minX, minZ, maxX, maxZ) = RailTunnels.StationLayout.Footprint(station);
            if (source != null && Covers(source, minX, minZ, maxX, maxZ)) continue;
            var dx = (double)station.X - x;
            var dz = (double)station.Z - z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance >= best) continue;
            best = distance;
            var (landX, landZ) = station.Column(0, -3);
            location = new StructureLocation(station.X, station.BedY, station.Z, landX, station.BedY + 1, landZ, distance);
        }
        return best < double.MaxValue;
    }

    /// <summary>
    /// The basalt ruin nearest column (<paramref name="x"/>, <paramref name="z"/>) in hell <paramref name="layer"/> among the
    /// ruin cells within <paramref name="maxRings"/> rings of that column's own (<see cref="BasaltRuinPlacement"/>), or false
    /// when none holds one. Rolling a cell is only a hash; the rolled candidates are judged nearest first, so only those
    /// nearer than the answer build their site (a site's center is its roll's center, so the first accepted is the
    /// nearest). The landing is the inside of the ruin's first room, on its ground floor, on a cell the collapse left clear
    /// two high over a standing floor (<see cref="BasaltRuinLanding"/>). A ruin an imported map in
    /// <paramref name="source"/> covers is skipped.
    /// </summary>
    public static bool TryFindBasaltRuin(int x, int z, int layer, int maxRings, out StructureLocation location,
        IWorldSource? source = null)
    {
        location = default;
        if (!WorldFeatureConfig.BasaltRuinsEnabled || maxRings < 0 || layer < 0) return false;

        var homeX = BasaltRuinPlacement.CellOf(x);
        var homeZ = BasaltRuinPlacement.CellOf(z);
        var candidates = new List<(double DistanceSquared, int CellX, int CellZ)>();
        for (var cellX = homeX - maxRings; cellX <= homeX + maxRings; cellX++)
        for (var cellZ = homeZ - maxRings; cellZ <= homeZ + maxRings; cellZ++)
        {
            if (!BasaltRuinPlacement.TryRoll(cellX, cellZ, layer, out _, out var cx, out var cz)) continue;
            var dx = (double)cx - x;
            var dz = (double)cz - z;
            candidates.Add((dx * dx + dz * dz, cellX, cellZ));
        }

        candidates.Sort();
        foreach (var (distanceSquared, cellX, cellZ) in candidates)
        {
            if (BasaltRuinPlacement.SiteOf(cellX, cellZ, layer) is not { } site) continue;
            if (Covers(source, site.MinX, site.MinZ, site.MaxX, site.MaxZ)) continue;
            var (landX, landY, landZ) = BasaltRuinLanding.Of(site);
            location = new StructureLocation(site.CenterX, site.FloorY + 1, site.CenterZ, landX, landY, landZ,
                Math.Sqrt(distanceSquared));
            return true;
        }
        return false;
    }

    private static StructureLocation LocationOf(TowerSite site, int x, int z)
    {
        // West of the footprint box at the center row, inside the ring the site rules judged dry and level. It stays inside
        // the tower's own cell (the center keeps its margin from the cell's edges), so it never meets another tower.
        var landX = site.MinX - WorldGenerationConfig.TowerLocateLandingGapBlocks;
        var landZ = site.CenterZ;
        var dx = (double)site.CenterX - x;
        var dz = (double)site.CenterZ - z;
        return new StructureLocation(site.CenterX, site.GroundY + 1, site.CenterZ,
            landX, RuinPlacement.HeightAt(landX, landZ) + 1, landZ, Math.Sqrt(dx * dx + dz * dz));
    }
}
