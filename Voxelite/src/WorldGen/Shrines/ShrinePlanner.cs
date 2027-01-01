using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// Plans the shrine of one placement cell from the bottom up: a place in the wall of a hall for the lower shrine
/// (<see cref="ShrineGate"/>), from its back door a way up through the rock (<see cref="ShrineRoute"/>) and over its end the
/// surface shrine (<see cref="ShrineTemple"/>). The first place and way that hold are taken; a cell where none does has no
/// shrine.
/// </summary>
internal static class ShrinePlanner
{
    internal static JungleShrineSite? Build(int cellX, int cellZ, ulong hash)
    {
        const int size = JungleShrineConfig.CellBlocks, halls = JungleShrineConfig.CellHalls;
        var bounds = new ShrineBox(cellX * size, int.MinValue, cellZ * size, (cellX + 1) * size - 1, int.MaxValue, (cellZ + 1) * size - 1);
        var land = new ShrineLand();
        // The cell's inner halls, from one of its own on
        const int inner = halls - 2;
        var first = (int)(SplitMix64.Mix(hash + 1) % (inner * inner));
        var under = new List<JungleHall>();
        for (var i = 0; i < inner * inner; i++)
        {
            // A step coprime with the count walks through every hall once
            var pick = (first + i * 7) % (inner * inner);
            if (JungleHalls.At(cellX * halls + 1 + pick / inner, cellZ * halls + 1 + pick % inner) is { } hall
                && TerrainGenerator.BiomeAt(hall.X, hall.Z) == Biome.Jungle) under.Add(hall);
        }
        if (under.Count < JungleShrineConfig.MinHalls) return null;
        for (var i = 0; i < Math.Min(under.Count, JungleShrineConfig.HallsTried); i++)
        {
            foreach (var gate in ShrineGate.PlacesIn(under[i], hash + (ulong)i))
            {
                var door = ShrineGate.BackDoor(gate);
                if (!ShrineRoute.HasRoomBehind(land, door)) continue;
                var aims = land.LevelPlaces(gate.X, gate.Z, hash ^ SplitMix64.Hash(gate.X, gate.Z, 0), JungleShrineConfig.Aims);
                if (aims.Count == 0) continue;
                for (var way = 0; way < JungleShrineConfig.WaysPerGate; way++)
                {
                    var wayHash = SplitMix64.Mix(hash ^ SplitMix64.Hash(gate.X, gate.Z, gate.DX * 2 + gate.DZ) + (ulong)way * 7919);
                    var route = new ShrineRoute(land, wayHash, bounds, ShrineGate.Bounds(gate), ShapeOf(wayHash), aims[way % aims.Count]);
                    if (route.TryClimb(door)) return Raise(cellX, cellZ, wayHash, route, gate);
                }
            }
        }
        return null;
    }

    private static ShrineTempleShape ShapeOf(ulong hash)
    {
        var roll = SplitMix64.Unit(hash, 40);
        var tiers = roll < 0.3f ? 1 : roll < 0.75f ? 2 : 3;
        return new ShrineTempleShape(tiers, OpenTop: SplitMix64.Unit(hash, 41) < 0.35f, Fallen: SplitMix64.Unit(hash, 42) < 0.45f);
    }

    // The walls of every part first, then what is open in them, so two parts that touch open into each other
    private static JungleShrineSite Raise(int cellX, int cellZ, ulong hash, ShrineRoute route, in ShrineFrame gate)
    {
        var canvas = new ShrineCanvas(hash);
        var features = new ShrineFeatures();
        var shape = ShapeOf(hash);
        IReadOnlyList<ShrinePiece> pieces = route.Pieces;
        ShrineTemple.Build(canvas, shape, route.Temple);
        ShrineGate.Build(canvas, gate);
        foreach (var piece in pieces) ShrineRooms.BuildWalls(canvas, piece);
        ShrineTemple.Hollow(canvas, shape, route.Temple);
        features.Waystone = ShrineGate.Hollow(canvas, gate);
        foreach (var piece in pieces)
            if (!piece.IsPassage) ShrineRooms.Furnish(canvas, piece, features);
        foreach (var piece in pieces)
            if (piece.IsPassage) ShrineRooms.OpenPassage(canvas, piece);
        ShrineRooms.HangDoor(canvas, pieces[0], features);
        ShrineRooms.HangDoor(canvas, pieces[2], features);
        ShrineRooms.SetBolt(canvas, pieces[0], features);
        return new JungleShrineSite(cellX, cellZ, shape, route.Temple, gate, pieces, features, canvas);
    }
}
