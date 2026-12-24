using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Magic.Book;

/// <summary>
/// The Codex Arcana's scan rules (<see cref="BookScanRules"/>, <see cref="ScanProgress"/>): the book must be in the hand,
/// a block must be the one the holder's own ray rests on within reach, an item must be carried, a moment must be
/// there, and a hold counts only for the thing it began on once it lasted. Also what the page, the sketch and the
/// look-at label show of a scan.
/// </summary>
public sealed class BookScanRulesTests
{
    public BookScanRulesTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;
    private static ushort Book => ContentRegistry.ItemIds["codex_arcana"];

    private static readonly (int X, int Y, int Z) Cell = (9, 0, 8);

    // A reader over a stone floor, looking down at Cell from within reach, the book in hand unless asked otherwise
    private static PlayerContext Reader(bool withBook = true, float height = 2.6f)
    {
        var inventory = Inventory.Empty();
        if (withBook) HoldBook(inventory);
        var eye = new Vector3(8.5f, height, 8.5f);
        var onto = new Vector3(Cell.X + 0.5f, Cell.Y + 1f, Cell.Z + 0.5f);
        return new PlayerContext(inventory) { Eye = eye, Forward = Vector3.Normalize(onto - eye) };
    }

    internal static void HoldBook(Inventory inventory)
    {
        Assert.True(inventory.Add(Book));
        for (var slot = 0; slot < Inventory.SlotCount && !HeldBook.IsHeld(inventory); slot++) inventory.Select(slot);
        Assert.True(HeldBook.IsHeld(inventory));
    }

    private static MomentScene Scene(ChunkManager chunks) => new(chunks, 0.0, WeatherState.Clear);

    private static BookScanVerdict Judge(PlayerContext player, ScanTarget target, ChunkManager chunks) =>
        BookScanRules.Judge(player, target, Scene(chunks), []);

    [Fact]
    public void ABlockIsScannedOnlyWithTheBookInHandAndTheRayRestingOnItWithinReach()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var target = ScanTarget.Block(Stone, Cell.X, Cell.Y, Cell.Z)!.Value;

        Assert.Equal(BookScanVerdict.Scanned, Judge(Reader(), target, chunks));
        Assert.Equal(BookScanVerdict.NoBook, Judge(Reader(withBook: false), target, chunks));
        // The same aim from beyond the reach rests on nothing
        Assert.Equal(BookScanVerdict.NotAimedAt, Judge(Reader(height: World.InteractionReach + 3f), target, chunks));
        // Another cell than the one the ray rests on is not the one aimed at
        var beside = ScanTarget.Block(Stone, Cell.X, Cell.Y, Cell.Z + 3)!.Value;
        Assert.Equal(BookScanVerdict.NotAimedAt, Judge(Reader(), beside, chunks));
    }

    [Fact]
    public void ABlockBehindAnotherIsOutOfSightAndTheOneInFrontIsScannedInstead()
    {
        var chunks = MobTestWorld.Floor(Stone);
        chunks.Chunks[Vector3.Zero].SetBlockRaw(Cell.X, Cell.Y + 1, Cell.Z, Dirt, 0);
        var hidden = ScanTarget.Block(Stone, Cell.X, Cell.Y, Cell.Z)!.Value;
        var front = ScanTarget.Block(Dirt, Cell.X, Cell.Y + 1, Cell.Z)!.Value;

        Assert.Equal(BookScanVerdict.NotAimedAt, Judge(Reader(), hidden, chunks));
        Assert.Equal(BookScanVerdict.Scanned, Judge(Reader(), front, chunks));
        // What the ray rests on is what the book offers
        Assert.Equal(front.Thing, BookScanRules.Aimed(Reader().Eye, Reader().Forward, chunks, [])!.Value.Thing);
    }

    [Fact]
    public void AnItemMustBeCarriedAndAMomentMustBeThere()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var player = Reader();
        var item = ScanTarget.Item(Dirt)!.Value;
        Assert.Equal(BookScanVerdict.NotCarried, Judge(player, item, chunks));
        player.Inventory.Add(Dirt, 2);
        Assert.Equal(BookScanVerdict.Scanned, Judge(player, item, chunks));

        // Under a clear sky at the surface no storm, snow or depth is there to study
        foreach (var id in new[] { "thunderstorm", "first_snow", "deep_cave", "deep_hell" })
            Assert.Equal(BookScanVerdict.NoMoment, Judge(player, ScanTarget.Moment(id)!.Value, chunks));
    }

    [Fact]
    public void EveryMomentOfferedIsOneTheCatalogHoldsAndCanBeDetected()
    {
        foreach (var id in Moments.Order)
        {
            if (!Moments.CanDetect(id)) continue;
            Assert.True(ArcanaRegistry.Catalog.Moments.ContainsKey(id), id);
            Assert.Equal(id, Moments.At(Moments.IndexOf(id)));
        }
        Assert.Null(Moments.At(ushort.MaxValue));
    }

    [Fact]
    public void AHoldCountsOnlyForTheThingItBeganOnOnceItLasted()
    {
        var progress = new ScanProgress();
        Assert.False(progress.Complete("block/stone", 100.0, 0.0));
        progress.Start("block/stone", 10.0);
        Assert.False(progress.Complete("block/stone", 10.0 + BookConfig.ScanSeconds * 0.5, 0.0));

        progress.Start("block/stone", 10.0);
        Assert.False(progress.Complete("block/dirt", 10.0 + BookConfig.ScanSeconds * 2.0, 0.0));

        progress.Start("block/stone", 10.0);
        Assert.True(progress.Complete("block/stone", 10.0 + BookConfig.ScanSeconds, 0.0));
        // A completed hold is spent
        Assert.False(progress.Complete("block/stone", 10.0 + BookConfig.ScanSeconds * 2.0, 0.0));

        // The slack forgives a little, never a hold that barely began
        progress.Start("block/stone", 10.0);
        Assert.True(progress.Complete("block/stone", 10.0 + BookConfig.ScanSeconds - 0.1, 0.2));
        progress.Start("block/stone", 10.0);
        Assert.False(progress.Complete("block/stone", 10.1, BookConfig.ServerSlackSeconds));
    }

    [Fact]
    public void ThePageInksThePictureFirstThenRaisesTheAspectsAndAKnownThingShowsAtOnce()
    {
        var lastInk = 0f;
        var lastRise = 0f;
        for (var fill = 0f; fill <= 1.0001f; fill += 0.05f)
        {
            var ink = BookPage.InkAt(BookPageNote.Scanning, fill);
            var rise = BookPage.RiseAt(BookPageNote.Scanning, fill);
            Assert.True(ink >= lastInk && rise >= lastRise);
            if (ink < 1f) Assert.Equal(0f, rise);
            (lastInk, lastRise) = (ink, rise);
        }
        Assert.Equal(0f, BookPage.InkAt(BookPageNote.Scanning, 0f));
        Assert.Equal(1f, lastInk, 3);
        Assert.Equal(1f, lastRise, 3);
        // Already studied: nothing fills up
        Assert.Equal(1f, BookPage.InkAt(BookPageNote.Studied, 0f));
        Assert.Equal(1f, BookPage.RiseAt(BookPageNote.Studied, 0f));
        // Nothing to learn: the picture, and no aspects to rise
        Assert.Equal(1f, BookPage.InkAt(BookPageNote.Nothing, 0f));
        Assert.Equal(0f, BookPage.RiseAt(BookPageNote.Nothing, 0f));
    }

    [Fact]
    public void ASketchIsLaidDownBitByBitAndNeverTakesInkBack()
    {
        // A filled disc, lighter toward its right
        var icon = new byte[InkSketch.Size * InkSketch.Size * 4];
        for (var y = 0; y < InkSketch.Size; y++)
        for (var x = 0; x < InkSketch.Size; x++)
        {
            float dx = x - 15.5f, dy = y - 15.5f;
            if (dx * dx + dy * dy > 144f) continue;
            var i = (y * InkSketch.Size + x) * 4;
            icon[i] = icon[i + 1] = icon[i + 2] = (byte)(40 + x * 6);
            icon[i + 3] = 255;
        }
        var sketch = InkSketch.From(icon);
        Assert.True(sketch.Texels > 0);

        var previous = new byte[icon.Length];
        var page = new byte[icon.Length];
        var last = 0;
        for (var step = 0; step <= 20; step++)
        {
            var shown = sketch.Reveal(step / 20f, page);
            Assert.True(shown >= last);
            for (var i = 3; i < page.Length; i += 4)
                if (previous[i] != 0) Assert.NotEqual(0, page[i]);
            page.CopyTo(previous, 0);
            last = shown;
        }
        Assert.Equal(sketch.Texels, last);
        Assert.True(sketch.Reveal(0.3f, page) < sketch.Texels);
        // Ink stays inside the thing's own shape
        for (var i = 0; i < page.Length; i += 4)
            if (icon[i + 3] == 0) Assert.Equal(0, previous[i + 3]);
        // A thing with no picture has no sketch to wait for
        Assert.Equal(0, InkSketch.From(new byte[icon.Length]).Texels);
    }

    [Fact]
    public void TheLookLabelShowsAspectsOnlyWithTheBookInHandAndOnlyOfStudiedThings()
    {
        var thing = ArcanaThings.Of(Stone)!;
        Assert.NotEmpty(ArcanaSources.ForThing(thing));
        var bare = Inventory.Empty();
        Assert.Null(LookAspects.For(bare, thing));

        var inventory = Inventory.Empty();
        HoldBook(inventory);
        var before = LookAspects.For(inventory, thing)!.Value;
        Assert.False(before.Studied);
        inventory.Arcana.Scan(thing);
        var after = LookAspects.For(inventory, thing)!.Value;
        Assert.True(after.Studied);
        Assert.Equal(ArcanaSources.ForThing(thing), after.Amounts);
        // A thing that carries nothing has no line either way
        Assert.Null(LookAspects.For(inventory, "block/no_such_thing"));
        Assert.Null(LookAspects.For(inventory, null));
    }

    [Fact]
    public void ThePromptSaysAtOnceWhatIsKnownAndAsksForTheHoldOnlyOfNewThings()
    {
        var fresh = BookPrompt.For(ScanTargetKind.Block, "Stone", ScanVerdict.New, filling: false);
        var known = BookPrompt.For(ScanTargetKind.Block, "Stone", ScanVerdict.AlreadyScanned, filling: false);
        var empty = BookPrompt.For(ScanTargetKind.Block, "Stone", ScanVerdict.CarriesNothing, filling: false);
        Assert.Contains("Hold", fresh);
        Assert.DoesNotContain("Hold", known);
        Assert.DoesNotContain("Hold", empty);
        Assert.NotEqual(known, empty);
        // A known thing reads the same while the button is down: nothing fills up
        Assert.Equal(known, BookPrompt.For(ScanTargetKind.Block, "Stone", ScanVerdict.AlreadyScanned, filling: true));
        Assert.NotEqual(fresh, BookPrompt.For(ScanTargetKind.Moment, "Stone", ScanVerdict.New, filling: false));
    }

    [Fact]
    public void LearnedCardsShowOneAfterAnotherInTheOrderLearned()
    {
        var toasts = new LearnedToasts();
        var first = new ArcanaOrb(ArcanaRegistry.Catalog.Base[0]);
        var second = new ArcanaOrb(ArcanaRegistry.Catalog.Base[1]);
        toasts.Push(first);
        toasts.Push(second);
        toasts.Update(0.01f);
        Assert.Equal(first, toasts.Current);
        for (var t = 0f; t < LearnedToasts.ShowSeconds + 0.1f; t += 0.05f) toasts.Update(0.05f);
        Assert.Equal(second, toasts.Current);
        for (var t = 0f; t < LearnedToasts.ShowSeconds + 0.1f; t += 0.05f) toasts.Update(0.05f);
        Assert.Null(toasts.Current);
    }

    [Fact]
    public void AScanIntentSurvivesTheWireForEveryKindOfThing()
    {
        var eye = new Vector3(1.5f, 20.25f, -3.5f);
        var aim = Vector3.Normalize(new Vector3(0.3f, -0.5f, 0.8f));
        ScanTarget[] targets =
        [
            ScanTarget.Block(Stone, -40, 12, 7)!.Value,
            new ScanTarget(ScanTargetKind.Mob, ArcanaThings.Mob("deer")),
            ScanTarget.Moment(Moments.Order[^1])!.Value,
            ScanTarget.Item(Dirt)!.Value,
        ];
        foreach (var target in targets)
        foreach (var complete in new[] { false, true })
        {
            if (target.Kind == ScanTargetKind.Item && !complete) continue;
            var sent = WorldIntent.Scan(eye, aim, target, complete);
            using var writer = new PacketWriter(NetMessage.WorldIntent);
            WorldIntentCodec.Write(writer, 7, sent);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.WorldIntent, reader.Message);
            var read = WorldIntentCodec.Read(reader, out var seq);
            Assert.Equal(7, seq);
            Assert.Equal(sent.Kind, read.Kind);
            Assert.Equal((ScanTargetKind)sent.Slot, (ScanTargetKind)read.Slot);
            if (target.Kind == ScanTargetKind.Block) Assert.Equal((target.X, target.Y, target.Z), (read.X, read.Y, read.Z));
            if (target.Kind is ScanTargetKind.Moment or ScanTargetKind.Item) Assert.Equal(target.Id, read.Recipe);
        }
    }

    [Fact]
    public void AStudySurvivesTheWireAndThePlayerSave()
    {
        var inventory = Inventory.Empty();
        var thing = ArcanaThings.Of(Stone)!;
        inventory.Arcana.Scan(thing);
        inventory.Arcana.Scan(ArcanaThings.Of(Dirt)!);

        var overWire = Inventory.Empty();
        overWire.Arcana.Import(ArcanaStudyCodec.Decode(ArcanaStudyCodec.Encode(inventory.Arcana.Export())));
        Assert.Equal(inventory.Arcana.Scanned, overWire.Arcana.Scanned);
        Assert.Equal(ScanVerdict.AlreadyScanned, overWire.Arcana.Judge(thing).Verdict);

        var bytes = VoxelEngine.Saves.PlayerSaveCodec.ToBytes(new VoxelEngine.Saves.PlayerSaveData { Arcana = inventory.Arcana.Export() });
        var restored = Inventory.Empty();
        restored.Arcana.Import(VoxelEngine.Saves.PlayerSaveCodec.TryParse(bytes)!.Arcana);
        Assert.Equal(inventory.Arcana.Scanned, restored.Arcana.Scanned);
        foreach (var aspect in ArcanaRegistry.Catalog.Base)
            Assert.Equal(inventory.Arcana.Progress(aspect, 1), restored.Arcana.Progress(aspect, 1));
    }
}
