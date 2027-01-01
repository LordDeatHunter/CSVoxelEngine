using System;
using System.Globalization;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.Hud;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Mires;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Commands.Definitions;

/// <summary>
/// <c>/locate tower</c>, <c>/locate volcano</c>, <c>/locate pyramid</c>, <c>/locate den</c> (or <c>spider_den</c>), <c>/locate igloo</c>,
/// <c>/locate beach</c>, <c>/locate shipwreck</c>,
/// <c>/locate ent</c>, <c>/locate underground_jungle</c>, <c>/locate jungle_shrine</c>, <c>/locate oil</c>, <c>/locate salt_flat</c>, <c>/locate quicksand</c>, <c>/locate deep_mud</c>, <c>/locate basalt_ruin</c>, <c>/locate lost_garden</c>,
/// <c>/locate sky_home</c>, <c>/locate sky_hamlet</c>, <c>/locate hollow_island</c>, <c>/locate sky_cave</c>, <c>/locate hanging_grove</c>,
/// <c>/locate hanging_platform</c>, <c>/locate waystone_terrace</c> and
/// <c>/locate sky_waterfall</c>: the nearest battle tower, volcano, desert
/// pyramid, jungle shrine, spider den, igloo, wide beach, shipwreck, sleeping forest ent, desert oil pool, desert salt flat, basalt ruin, Lost Garden, sky home, sky hamlet, strange sky island or cave in one, its coordinates a link whose click suggests a <c>/tp</c> to the ground beside
/// it (<see cref="Tower"/>, <see cref="Volcano"/>, <see cref="Pyramid"/>, <see cref="Den"/>, <see cref="BasaltRuin"/>). Reads worldgen, so
/// it runs where the seed is: singleplayer, or the server for a connected player, searched from that player's eye.
/// </summary>
public static class LocateCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("locate").Requires(CommandPermission.Operator).Describe("Find the nearest battle tower, volcano, desert pyramid, jungle shrine, spider den, igloo, wide beach, shipwreck, sleeping forest ent, underground jungle, oil pool, salt flat, basalt ruin, Lost Garden, sky home, sky hamlet, hollow island, sky cave, hanging grove, hanging platform, waystone terrace or sky waterfall")
            .Then(Cmd.Literal("tower").Executes(c =>
            {
                var (text, link) = Tower(c.Self.Feet, c.Source.Host.Towers, c.Source.Host.WorldSource);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("volcano").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingVolcano, () => Volcano(feet, source));
            }))
            .Then(Cmd.Literal("pyramid").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingPyramid, () => Pyramid(feet, source));
            }))
            .Then(Cmd.Literal("jungle_shrine").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingShrine, () => Shrine(feet, source));
            }))
            .Then(Cmd.Literal("lost_garden").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingGarden, () => Garden(feet, source));
            }))
            .Then(Cmd.Literal("sky_home").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingSkyHome, () => SkyHome(feet, source));
            }))
            .Then(Cmd.Literal("sky_hamlet").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingSkyHamlet, () => SkyHamlet(feet, source));
            }))
            .Then(Cmd.Literal("hollow_island").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingHollow, () => HollowIsland(feet, source));
            }))
            .Then(Cmd.Literal("sky_cave").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingSkyCave, () => SkyCave(feet, source));
            }))
            .Then(Cmd.Literal("hanging_grove").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingHangingGrove, () => HangingGrove(feet, source));
            }))
            .Then(Cmd.Literal("hanging_platform").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingHangingPlatform, () => HangingPlatform(feet, source));
            }))
            .Then(Cmd.Literal("waystone_terrace").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingWaystoneTerrace, () => WaystoneTerrace(feet, source));
            }))
            .Then(Cmd.Literal("sky_waterfall").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingWaterfall, () => SkyWaterfall(feet, source));
            }))
            .Then(Cmd.Literal("den").Executes(AnswerDen))
            .Then(Cmd.Literal("spider_den").Executes(AnswerDen))
            .Then(Cmd.Literal("igloo").Executes(c =>
            {
                var (text, link) = Igloo(c.Self.Feet);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("beach").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingBeach, () => Beach(feet, source));
            }))
            .Then(Cmd.Literal("shipwreck").Executes(c =>
            {
                var feet = c.Self.Feet;
                var source = c.Source.Host.WorldSource;
                InBackground(c, SearchingShipwreck, () => Shipwreck(feet, source));
            }))
            .Then(Cmd.Literal("ent").Executes(c =>
            {
                var (text, link) = Ent(c.Self.Feet, c.Source.Host.Ents, c.Source.Host.WorldSource);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("underground_jungle").Executes(c =>
            {
                var (text, link) = UndergroundJungle(c.Self.Feet, c.Source.Host.WorldSource);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("outpost").Executes(c =>
            {
                var (text, link) = Outpost(c.Self.Feet, c.Source.Host.WorldSource);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("railway").Executes(c =>
            {
                var (text, link) = Railway(c.Self.Feet, c.Source.Host.WorldSource);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("oil").Executes(c =>
            {
                var (text, link) = OilPool(c.Self.Feet);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("salt_flat").Executes(c =>
            {
                var (text, link) = SaltFlat(c.Self.Feet);
                c.Reply(text, link);
            }))
            .Then(Cmd.Literal("quicksand").Executes(c =>
            {
                var feet = c.Self.Feet;
                InBackground(c, SearchingQuicksand, () => Mire(MireKind.Quicksand, "quicksand", feet));
            }))
            .Then(Cmd.Literal("deep_mud").Executes(c =>
            {
                var feet = c.Self.Feet;
                InBackground(c, SearchingDeepMud, () => Mire(MireKind.DeepMud, "deep mud", feet));
            }))
            .Then(Cmd.Literal("basalt_ruin").Executes(c =>
            {
                var (text, link) = BasaltRuin(c.Self.Feet, c.Source.Host.WorldSource);
                c.Reply(text, link);
            })));

    // Under both its names, "den" and "spider_den"
    private static void AnswerDen(CommandContext c)
    {
        var (text, link) = Den(c.Self.Feet, c.Source.Host.WorldSource);
        c.Reply(text, link);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest tower within
    /// <see cref="WorldGenerationConfig.TowerLocateRings"/> tower cells (<see cref="StructureLocator.TryFindTower"/>)
    /// that <paramref name="towers"/> does not record as conquered and an imported map in <paramref name="source"/> does
    /// not cover, its coordinates linked to a teleport onto its landing, or a line with no link when none is found.
    /// </summary>
    public static (string Text, ChatLink? Link) Tower(Vector3 feet, TowerManager? towers, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindTower((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z),
                WorldGenerationConfig.TowerLocateRings, out var found,
                (x, z) => towers?.RecordAt(x, z)?.BossDefeated == true, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No battle tower within {WorldGenerationConfig.TowerLocateRings * WorldGenerationConfig.TowerCellBlocks} blocks"), null);

        return Found("Nearest battle tower at ", found);
    }

    /// <summary>The line a background <c>/locate volcano</c> answers at once, before its search is done.</summary>
    public const string SearchingVolcano = "Searching for the nearest volcano...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest volcano within
    /// <see cref="WorldGenerationConfig.VolcanoLocateRings"/> volcano cells (<see cref="StructureLocator.TryFindVolcano"/>),
    /// its coordinates linked to a teleport onto its rim, or a line with no link when none is found (every world but a
    /// Dynamic one, which alone raises volcanoes); one an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) Volcano(Vector3 feet, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindVolcano((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z),
                WorldGenerationConfig.VolcanoLocateRings, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No volcano within {WorldGenerationConfig.VolcanoLocateRings * WorldGenerationConfig.VolcanoCellBlocks} blocks"), null);
        return Found("Nearest volcano at ", found);
    }

    /// <summary>The line a background <c>/locate pyramid</c> answers at once, before its search is done.</summary>
    public const string SearchingPyramid = "Searching for the nearest desert pyramid...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest desert pyramid within
    /// <see cref="PyramidConfig.LocateRings"/> pyramid cells (<see cref="StructureLocator.TryFindPyramid"/>), the mouth of
    /// its entrance tunnel linked to a teleport down its approach, or a line with no link when none is found; one an
    /// imported map in <paramref name="source"/> covers is skipped. A world that raises no pyramids (every one but a
    /// Dynamic one) says so instead.
    /// </summary>
    public static (string Text, ChatLink? Link) Pyramid(Vector3 feet, IWorldSource? source = null)
    {
        if (!MapPlaces.ExistsInWorld(MapPlace.Pyramid)) return (MapPlaces.RefusalText(MapPlace.Pyramid), null);
        if (!StructureLocator.TryFindPyramid((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), PyramidConfig.LocateRings,
                out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No desert pyramid within {MapPlaces.RangeBlocks(MapPlace.Pyramid)} blocks"), null);
        return Found("Nearest desert pyramid at ", found);
    }

    /// <summary>The line a background <c>/locate jungle_shrine</c> answers at once, before its search is done.</summary>
    public const string SearchingShrine = "Searching for the nearest jungle shrine...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest jungle shrine within
    /// <see cref="JungleShrineConfig.LocateRings"/> of its placement cells (<see cref="StructureLocator.TryFindShrine"/>), linked
    /// to a teleport before its front stairs, or a line with no link when none is found; one an imported map in
    /// <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) Shrine(Vector3 feet, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindShrine((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), JungleShrineConfig.LocateRings,
                out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No jungle shrine within {JungleShrineConfig.LocateRings * JungleShrineConfig.CellBlocks} blocks"), null);
        return Found("Nearest jungle shrine at ", found);
    }

    /// <summary>The line a background <c>/locate lost_garden</c> answers at once, before its search is done.</summary>
    public const string SearchingGarden = "Searching for the nearest Lost Garden...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest Lost Garden within
    /// <see cref="GardenConfig.LocateRings"/> sky landmass cells (<see cref="StructureLocator.TryFindGarden"/>), the mouth of
    /// its hill linked to a teleport onto the path before it, or a line with no link when none is found; one an imported
    /// map in <paramref name="source"/> covers is skipped. A world that raises none (every one but a Dynamic one) says so.
    /// </summary>
    public static (string Text, ChatLink? Link) Garden(Vector3 feet, IWorldSource? source = null)
    {
        if (!MapPlaces.ExistsInWorld(MapPlace.LostGarden)) return (MapPlaces.RefusalText(MapPlace.LostGarden), null);
        if (!StructureLocator.TryFindGarden((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), GardenConfig.LocateRings,
                out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No Lost Garden within {MapPlaces.RangeBlocks(MapPlace.LostGarden)} blocks"), null);
        return Found("Nearest Lost Garden at ", found);
    }

    /// <summary>The lines a background <c>/locate sky_home</c> and <c>/locate sky_hamlet</c> answer at once, before their search
    /// is done.</summary>
    public const string SearchingSkyHome = "Searching for the nearest sky home...";
    public const string SearchingSkyHamlet = "Searching for the nearest sky hamlet...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest lone home of the sky people within
    /// <see cref="SkyHomeConfig.HomeLocateRings"/> of its cells (<see cref="StructureLocator.TryFindSkyHome"/>), linked to a
    /// teleport onto its path, or a line with no link when none is found (every world but a Dynamic one); one an imported
    /// map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) SkyHome(Vector3 feet, IWorldSource? source = null) =>
        SkySite(SkyHomeSiteKind.Home, "sky home", SkyHomeConfig.HomeLocateRings, SkyHomeConfig.HomeCellBlocks, feet, source);

    /// <summary><see cref="SkyHome"/> for the nearest hamlet, linked to a teleport into its yard.</summary>
    public static (string Text, ChatLink? Link) SkyHamlet(Vector3 feet, IWorldSource? source = null) =>
        SkySite(SkyHomeSiteKind.Hamlet, "sky hamlet", SkyHomeConfig.HamletLocateRings, SkyHomeConfig.HamletCellBlocks, feet, source);

    private static (string Text, ChatLink? Link) SkySite(SkyHomeSiteKind kind, string name, int rings, int cellBlocks, Vector3 feet,
        IWorldSource? source)
    {
        if (!StructureLocator.TryFindSkyHome(kind, (int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), rings, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture, $"No {name} within {rings * cellBlocks} blocks"), null);
        return Found($"Nearest {name} at ", found);
    }

    /// <summary>The lines a background <c>/locate</c> of a strange sky island answers at once, before its search is done.</summary>
    public const string SearchingHollow = "Searching for the nearest hollow island...";
    public const string SearchingSkyCave = "Searching for the nearest sky cave...";
    public const string SearchingHangingGrove = "Searching for the nearest hanging grove...";
    public const string SearchingHangingPlatform = "Searching for the nearest hanging platform...";
    public const string SearchingWaystoneTerrace = "Searching for the nearest waystone terrace...";
    public const string SearchingWaterfall = "Searching for the nearest sky waterfall...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest hollow sky island
    /// (<see cref="StructureLocator.TryFindSkyWonder"/>), its mouth linked to a teleport into it, or a line with no link when
    /// none is found (every world but a Dynamic one); one an imported map in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) HollowIsland(Vector3 feet, IWorldSource? source = null) =>
        SkyWonder(SkyIslandFeature.Hollow, "hollow island", feet, source);

    /// <summary><see cref="HollowIsland"/> for the nearest hanging grove, linked to a teleport onto its first ledge.</summary>
    public static (string Text, ChatLink? Link) HangingGrove(Vector3 feet, IWorldSource? source = null) =>
        SkyWonder(SkyIslandFeature.Grove, "hanging grove", feet, source);

    /// <summary><see cref="HollowIsland"/> for the nearest platform hung under an island, linked to a teleport onto its floor.</summary>
    public static (string Text, ChatLink? Link) HangingPlatform(Vector3 feet, IWorldSource? source = null) =>
        SkyWonder(SkyIslandFeature.Platform, "hanging platform", feet, source);

    /// <summary><see cref="HollowIsland"/> for the nearest wide terrace hung under a large island, linked to a teleport into its
    /// shrine, before the waystone.</summary>
    public static (string Text, ChatLink? Link) WaystoneTerrace(Vector3 feet, IWorldSource? source = null) =>
        SkyWonder(SkyIslandFeature.Terrace, "waystone terrace", feet, source);

    /// <summary><see cref="HollowIsland"/> for the nearest waterfall over an island's rim, linked to a teleport onto the bank
    /// beside its lip.</summary>
    public static (string Text, ChatLink? Link) SkyWaterfall(Vector3 feet, IWorldSource? source = null) =>
        SkyWonder(SkyIslandFeature.Falls, "sky waterfall", feet, source);

    /// <summary><see cref="HollowIsland"/> for the nearest sky island with caves in it
    /// (<see cref="StructureLocator.TryFindSkyCave"/>), linked to a teleport just inside a mouth.</summary>
    public static (string Text, ChatLink? Link) SkyCave(Vector3 feet, IWorldSource? source = null)
    {
        var (x, y, z) = feet.BlockCell();
        if (!StructureLocator.TryFindSkyCave(x, y, z, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture, $"No sky cave within {SkyCaveConfig.LocateBlocks} blocks"), null);
        return Found("Nearest sky cave at ", found);
    }

    private static (string Text, ChatLink? Link) SkyWonder(SkyIslandFeature feature, string name, Vector3 feet, IWorldSource? source)
    {
        var (x, y, z) = feet.BlockCell();
        if (!StructureLocator.TryFindSkyWonder(feature, x, y, z, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture, $"No {name} within {SkyWonderConfig.LocateBlocks} blocks"), null);
        return Found($"Nearest {name} at ", found);
    }

    // A cold search that builds many site verdicts (a volcano's, a pyramid's, a garden's) runs in the background where the host can,
    // answering at once that it searches and again when done; elsewhere it answers in place
    private static void InBackground(CommandContext c, string searching, Func<(string Text, ChatLink? Link)> search)
    {
        if (c.Source.Host.Searches is not { } searches)
        {
            var (text, link) = search();
            c.Reply(text, link);
            return;
        }
        c.Reply(searching);
        searches.Run(search, answer => c.Reply(answer.Text, answer.Link));
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest igloo within
    /// <see cref="IglooConfig.LocateRings"/> igloo cells (<see cref="StructureLocator.TryFindIgloo"/>), its fire pit's
    /// coordinates linked to a teleport onto the doorstep of its tunnel, or a line with no link when none is found.
    /// </summary>
    public static (string Text, ChatLink? Link) Igloo(Vector3 feet)
    {
        if (!StructureLocator.TryFindIgloo((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), IglooConfig.LocateRings,
                out var found))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No igloo within {IglooConfig.LocateRings * IglooConfig.CellBlocks} blocks"), null);
        return Found("Nearest igloo at ", found);
    }

    /// <summary>The lines a background <c>/locate beach</c> and <c>/locate shipwreck</c> answer at once, before their search is
    /// done.</summary>
    public const string SearchingBeach = "Searching for the nearest wide beach...";
    public const string SearchingShipwreck = "Searching for the nearest shipwreck...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest wide beach within
    /// <see cref="BeachConfig.LocateBlocks"/> (<see cref="StructureLocator.TryFindBeach"/>), linked to a teleport onto its
    /// sand, or a line with no link when none is found (every world but a Dynamic one).
    /// </summary>
    public static (string Text, ChatLink? Link) Beach(Vector3 feet, IWorldSource? source = null) =>
        StructureLocator.TryFindBeach((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), out var found, source)
            ? Found("Nearest wide beach at ", found)
            : (string.Create(CultureInfo.InvariantCulture, $"No wide beach within {BeachConfig.LocateBlocks} blocks"), null);

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest shipwreck within
    /// <see cref="ShipwreckConfig.LocateRings"/> of its cells (<see cref="StructureLocator.TryFindShipwreck"/>), its chest
    /// linked to a teleport before its broken end, or a line with no link when none is found.
    /// </summary>
    public static (string Text, ChatLink? Link) Shipwreck(Vector3 feet, IWorldSource? source = null) =>
        StructureLocator.TryFindShipwreck((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), ShipwreckConfig.LocateRings,
            out var found, source)
            ? Found("Nearest shipwreck at ", found)
            : (string.Create(CultureInfo.InvariantCulture,
                $"No shipwreck within {ShipwreckConfig.LocateRings * ShipwreckConfig.CellBlocks} blocks"), null);

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest forest ent within
    /// <see cref="ForestEntConfig.LocateRings"/> ent cells (<see cref="StructureLocator.TryFindEnt"/>) that
    /// <paramref name="ents"/> does not remember as slain and an imported map in <paramref name="source"/> does not cover,
    /// its trunk linked to a teleport before its face, or a line with no link when none is found.
    /// </summary>
    public static (string Text, ChatLink? Link) Ent(Vector3 feet, EntGrove? ents, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindEnt((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), ForestEntConfig.LocateRings,
                out var found, (x, z) => ents?.IsSlain(x, z) == true, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No forest ent within {ForestEntConfig.LocateRings * ForestEntConfig.CellBlocks} blocks"), null);
        return Found("Nearest forest ent at ", found);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest desert oil pool within
    /// <see cref="OilPoolConfig.LocateRings"/> pool cells (<see cref="StructureLocator.TryFindOilPool"/>), its center linked
    /// to a teleport onto its shore, or a line with no link when none is found (every world but a Dynamic one).
    /// </summary>
    public static (string Text, ChatLink? Link) OilPool(Vector3 feet)
    {
        if (!StructureLocator.TryFindOilPool((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), OilPoolConfig.LocateRings,
                out var found))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No oil pool within {OilPoolConfig.LocateRings << OilPoolConfig.CellShift} blocks"), null);
        return Found("Nearest oil pool at ", found);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest desert salt flat within
    /// <see cref="SaltFlatConfig.LocateRings"/> cells (<see cref="StructureLocator.TryFindSaltFlat"/>), its middle linked to a
    /// teleport onto it, or a line with no link when none is found.
    /// </summary>
    public static (string Text, ChatLink? Link) SaltFlat(Vector3 feet)
    {
        if (!StructureLocator.TryFindSaltFlat((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), SaltFlatConfig.LocateRings,
                out var found))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No salt flat within {SaltFlatConfig.LocateRings << SaltFlatConfig.CellShift} blocks"), null);
        return Found("Nearest salt flat at ", found);
    }

    public const string SearchingQuicksand = "Searching for the nearest quicksand...";
    public const string SearchingDeepMud = "Searching for the nearest deep mud...";

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest pit of <paramref name="kind"/> within
    /// <see cref="MirePitConfig.LocateRings"/> chunk columns (<see cref="StructureLocator.TryFindMire"/>), its middle linked
    /// to a teleport onto the ground beside it, or a line with no link when none is found.
    /// </summary>
    public static (string Text, ChatLink? Link) Mire(MireKind kind, string name, Vector3 feet)
    {
        if (!StructureLocator.TryFindMire(kind, (int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), MirePitConfig.LocateRings,
                out var found))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No {name} within {MirePitConfig.LocateRings << Chunk.SizeShift} blocks"), null);
        return Found($"Nearest {name} at ", found);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest spider den within
    /// <see cref="SpiderDenConfig.LocateRings"/> den cells (<see cref="StructureLocator.TryFindDen"/>), its heart's
    /// coordinates linked to a teleport onto its floor, or a line with no link when none is found; one an imported map in
    /// <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) Den(Vector3 feet, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindDen((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z),
                SpiderDenConfig.LocateRings, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No spider den within {SpiderDenConfig.LocateRings << SpiderDenConfig.CellShift} blocks"), null);
        return Found("Nearest spider den at ", found);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: open floor in the nearest hall of the underground jungle
    /// within <see cref="UnderJungleConfig.LocateRings"/> hall cells (<see cref="StructureLocator.TryFindUnderJungle"/>),
    /// linked to a teleport onto it, or a line with no link when none is found; a spot an imported map in
    /// <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) UndergroundJungle(Vector3 feet, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindUnderJungle((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z),
                UnderJungleConfig.LocateRings, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No underground jungle within {UnderJungleConfig.LocateRings * UnderJungleConfig.CellSize} blocks"), null);
        return Found("Nearest underground jungle at ", found);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest abandoned outpost within
    /// <see cref="OutpostConfig.LocateRings"/> outpost cells (<see cref="StructureLocator.TryFindOutpost"/>), its hall's
    /// coordinates linked to a teleport onto its floor, or a line with no link when none is found; one an imported map
    /// in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) Outpost(Vector3 feet, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindOutpost((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z),
                OutpostConfig.LocateRings, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No abandoned outpost within {OutpostConfig.LocateRings << OutpostConfig.CellShift} blocks"), null);
        return Found("Nearest abandoned outpost at ", found);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest station of an old underground railway within
    /// <see cref="RailTunnelConfig.LocateRings"/> railway cells (<see cref="StructureLocator.TryFindRailway"/>), its
    /// coordinates linked to a teleport onto its platform, or a line with no link when none is found; one an imported map
    /// in <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) Railway(Vector3 feet, IWorldSource? source = null)
    {
        if (!StructureLocator.TryFindRailway((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z),
                RailTunnelConfig.LocateRings, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No railway station within {RailTunnelConfig.LocateRings << OutpostConfig.CellShift} blocks"), null);
        return Found("Nearest railway station at ", found);
    }

    /// <summary>
    /// The answer for a search from <paramref name="feet"/>: the nearest basalt ruin within
    /// <see cref="WorldFeatureConfig.BasaltRuinLocateRings"/> ruin cells (<see cref="StructureLocator.TryFindBasaltRuin"/>)
    /// in the hell layer the feet stand in, or the first layer when they stand above hell, its coordinates linked to a
    /// teleport into its first room, or a line with no link when none is found; one an imported map in
    /// <paramref name="source"/> covers is skipped.
    /// </summary>
    public static (string Text, ChatLink? Link) BasaltRuin(Vector3 feet, IWorldSource? source = null)
    {
        var layer = Math.Max(0, HellGenerator.LayerIndex((int)MathF.Floor(feet.Y)));
        if (!StructureLocator.TryFindBasaltRuin((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), layer,
                WorldFeatureConfig.BasaltRuinLocateRings, out var found, source))
            return (string.Create(CultureInfo.InvariantCulture,
                $"No basalt ruin in hell layer {layer + 1} within {WorldFeatureConfig.BasaltRuinLocateRings << WorldFeatureConfig.BasaltRuinCellShift} blocks"), null);
        return Found(string.Create(CultureInfo.InvariantCulture, $"Nearest basalt ruin in hell layer {layer + 1} at "), found);
    }

    // "<prefix>[x, y, z], N blocks away", the coordinates a link to a teleport onto the landing
    private static (string Text, ChatLink? Link) Found(string prefix, StructureLocation found)
    {
        var coordinates = string.Create(CultureInfo.InvariantCulture, $"[{found.X}, {found.Y}, {found.Z}]");
        var text = prefix + coordinates + string.Create(CultureInfo.InvariantCulture, $", {found.Distance:0} blocks away");
        var command = TeleportCommand.LineTo(new Vector3(found.LandX + 0.5f, found.LandFeetY, found.LandZ + 0.5f));
        return (text, new ChatLink(prefix.Length, coordinates.Length, command));
    }
}
