using System;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

/// <summary>The smaller decks round a waystone terrace: the stair or bridge out to each, its floor on beams between four hung posts,
/// and what it is for (<see cref="TerraceWingKind"/>). One of them holds the terrace's chest.</summary>
internal static class TerraceWings
{
    // A post's height over its floor, the rope over it
    private const int PostRows = 3;

    internal static void Build(PlatformKit kit)
    {
        var wings = kit.Site.Wings;
        var chest = (int)(kit.Roll(35) * wings.Length);
        for (var i = 0; i < wings.Length; i++)
        {
            var deck = new TerraceWingKit(kit, wings[i]);
            Link(deck);
            if (i == chest) Chest(deck);
            switch (wings[i].Kind)
            {
                case TerraceWingKind.Tea: Tea(deck); break;
                case TerraceWingKind.Lookout: Lookout(deck); break;
                case TerraceWingKind.Garden: Garden(deck); break;
                default: Nook(deck); break;
            }

            Frame(deck);
        }
    }

    /// <summary>A low table with a mat on every side of it, over the floor under <paramref name="row"/>.</summary>
    internal static void Table(PlatformKit kit, int u, int row, int v, ushort table)
    {
        kit.Put(u, row, v, table);
        foreach (var (du, dv) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)]) kit.PutFacing(u + du, row, v + dv, Mat, du, dv);
    }

    // --- The link ---

    // Three abreast between two railed timbers: a stair of whole steps on beams, or a bridge that sags half a block
    private static void Link(TerraceWingKit deck)
    {
        var wing = deck.Wing;
        var climbs = Math.Sign(wing.Row);
        for (var a = 1; a <= wing.Link; a++)
        {
            // Counted from the wing's floor, as the kit does
            var row = (climbs > 0 ? a : climbs < 0 ? 1 - a : 0) - wing.Row;
            for (var b = -TerraceWing.LaneHalf; b <= TerraceWing.LaneHalf; b++)
            {
                if (climbs == 0)
                {
                    deck.Put(a, 0, b, a == 1 || a == wing.Link ? Planks : PlankSlab);
                    continue;
                }

                deck.PutFacing(a, row, b, PlankStairs, climbs, 0);
                deck.Put(a, row - 1, b, Beam, deck.AlongA);
            }

            foreach (var side in (int[])[-TerraceWing.LaneHalf - 1, TerraceWing.LaneHalf + 1])
            {
                deck.Put(a, row, side, Beam, deck.AlongA);
                deck.Put(a, row + 1, side, Fence);
            }
        }
    }

    // --- The deck ---

    private static void Frame(TerraceWingKit deck)
    {
        var wing = deck.Wing;
        foreach (var a in (int[])[wing.First, wing.Last])
        foreach (var b in (int[])[wing.From, wing.To])
        {
            for (var row = -2; row <= PostRows; row++) deck.Put(a, row, b, Beam);
            deck.HangFromRock(a, b, PostRows + 1);
        }

        for (var a = wing.First; a <= wing.Last; a++)
        for (var b = wing.From; b <= wing.To; b++)
        {
            var onB = b == wing.From || b == wing.To;
            if (!onB && a != wing.First && a != wing.Last)
            {
                deck.Put(a, 0, b, Planks);
                continue;
            }

            deck.Put(a, 0, b, Beam, onB ? deck.AlongA : deck.AlongB);
            if (a != wing.First || Math.Abs(b) > TerraceWing.LaneHalf) deck.Put(a, 1, b, Fence);
        }

        foreach (var b in (int[])[wing.From, wing.To])
            for (var a = wing.First - 1; a <= wing.Last + 1; a++) deck.Put(a, -1, b, Beam, deck.AlongA);
        var middle = (wing.First + wing.Last) / 2;
        for (var b = wing.From; b <= wing.To; b++) deck.Put(middle, -1, b, Beam, deck.AlongB);
        deck.Put(middle, -2, wing.Middle, Lantern);
    }

    // On the side of the way in, its front free
    private static void Chest(TerraceWingKit deck) =>
        deck.PutFacing(deck.Wing.First + 1, 1, deck.Wing.To - 1, HomeChest, 0, -1);

    private static void Tea(TerraceWingKit deck)
    {
        var wing = deck.Wing;
        var (u, v) = wing.At(wing.First + 3, wing.Middle);
        Table(deck.Kit, u, wing.Row + 1, v, TeaTable);
        deck.Put(wing.Last, 1, wing.Middle, Beam);
        deck.Put(wing.Last, 2, wing.Middle, Lantern, Standing);
        deck.FlowerBed(wing.Last - 1, wing.From + 1);
        deck.FlowerBed(wing.Last - 1, wing.To - 1);
        deck.Put(wing.First + 1, 1, wing.From + 1, Pot);
    }

    // The bell hangs between the far posts, over the rail
    private static void Lookout(TerraceWingKit deck)
    {
        var wing = deck.Wing;
        for (var b = wing.From - 1; b <= wing.To + 1; b++) deck.Put(wing.Last, PostRows + 1, b, Beam, deck.AlongB);
        foreach (var b in (int[])[wing.From, wing.To])
        {
            for (var row = 1; row <= PostRows; row++) deck.Put(wing.Last, row, b, Beam);
            deck.HangFromRock(wing.Last, b, PostRows + 2);
        }

        deck.Put(wing.Last, PostRows, 0, Bell);
        for (var a = wing.First + 1; a < wing.Last; a++) deck.PutFacing(a, 1, wing.From + 1, PlankStairs, 0, -1);
    }

    private static void Garden(TerraceWingKit deck)
    {
        var wing = deck.Wing;
        var lamp = wing.First + 2;
        deck.Put(lamp, 1, wing.Middle, BrickWall);
        deck.Put(lamp, 2, wing.Middle, CarvedStone);
        deck.Put(lamp, 3, wing.Middle, Lantern, Standing);
        foreach (var b in (int[])[wing.From + 1, wing.To - 1])
            for (var a = wing.First + 2; a < wing.Last; a++) deck.FlowerBed(a, b);
    }

    // Screens under a timber on the far side and one flank, the bed in their corner
    private static void Nook(TerraceWingKit deck)
    {
        var wing = deck.Wing;
        for (var b = wing.From + 1; b < wing.To; b++) Wall(wing.Last, b, deck.AlongB);
        for (var a = wing.First + 1; a < wing.Last; a++) Wall(a, wing.From, deck.AlongA);
        deck.PutFacing(wing.Last - 1, 1, wing.From + 1, Pillow, 0, -1);
        deck.PutFacing(wing.Last - 1, 1, wing.From + 2, Quilt, 0, -1);
        deck.Put(wing.First + 1, 1, wing.From + 1, Urn);
        deck.Put(wing.Last - 1, 3, wing.To, Beam, deck.AlongA);
        deck.Put(wing.Last - 1, 2, wing.To, Lantern);

        void Wall(int a, int b, byte along)
        {
            deck.Put(a, 1, b, PlasterCrossed);
            deck.Put(a, 2, b, Screen);
            deck.Put(a, PostRows, b, Beam, along);
        }
    }
}
