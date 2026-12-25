using System;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>
/// What a harmful block does to a body (<see cref="ContactDamage"/>, <see cref="ContactTicker"/>): a cactus pricks the body
/// beside it but not the one on top, once per interval while the touch lasts; thorns prick only a body that moves inside
/// them, never faster than their interval; thorns hurt mobs too, a cactus only players, and a thorn-proof mob is spared.
/// </summary>
public sealed class ContactDamageTests
{
    private const float Dt = 1f / 60f;

    public ContactDamageTests() => TestContent.EnsureLoaded();

    private static BlockType Block(string name) => ContentRegistry.RequireBlock(name);

    private static ChunkManager StoneFloor(out Chunk chunk)
    {
        var chunks = MobTestWorld.Floor(Block("stone").Id);
        chunk = chunks.Chunks[Vector3.Zero];
        return chunks;
    }

    private static ContactTouch TouchOf(ChunkManager chunks, Vector3 feet, bool mob = false) =>
        ContactDamage.Touching(chunks, feet, PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight, mob);

    [Fact]
    public void ABodyBesideTheCactusTouchesItButOneOnTopDoesNot()
    {
        var chunks = StoneFloor(out var chunk);
        chunk.SetBlockRaw(2, 1, 1, Block("cactus").Id, 0);

        // Flush against the cell face, exactly where the collision leaves a body
        var beside = new Vector3(1.7f, 1f, 1.5f);
        Assert.Same(Block("cactus").Contact, TouchOf(chunks, beside).Resting);

        // Standing on top of the cactus: its top face is the floor
        Assert.Equal(default, TouchOf(chunks, new Vector3(2.5f, 2f, 1.5f)));

        // Clear of it, and a stone column pricks nothing
        Assert.Equal(default, TouchOf(chunks, new Vector3(6.5f, 1f, 6.5f)));
        chunk.SetBlockRaw(2, 1, 1, Block("stone").Id, 0);
        Assert.Equal(default, TouchOf(chunks, beside));
    }

    [Fact]
    public void ThornsAreTouchedOnlyFromInside()
    {
        var chunks = StoneFloor(out var chunk);
        chunk.SetBlockRaw(4, 1, 4, Block("garden_thorns").Id, 0);

        Assert.Equal(default, TouchOf(chunks, new Vector3(4f - PlayerPhysics.PlayerRadius - 0.01f, 1f, 4.5f)));
        Assert.NotNull(TouchOf(chunks, new Vector3(4f - PlayerPhysics.PlayerRadius + 0.05f, 1f, 4.5f)).Moving);
    }

    [Fact]
    public void ARestingTouchPricksOncePerIntervalAndLeavingClearsIt()
    {
        var cactus = new ContactProfile(1, ContactDamage.TickSeconds);
        var ticker = new ContactTicker();
        int Rest(float seconds, ContactTouch touch)
        {
            var total = 0;
            for (var i = 0; i < (int)MathF.Round(seconds / Dt); i++)
                total += ticker.Tick(Dt, touch, Vector3.Zero, out _);
            return total;
        }

        var touching = new ContactTouch(cactus, null);
        Assert.Equal(0, Rest(cactus.Seconds * 0.8f, touching));
        Assert.Equal(1, Rest(cactus.Seconds * 0.4f, touching));
        Assert.Equal(2, Rest(cactus.Seconds * 2f, touching));

        // Leaving the cactus clears the partial interval: coming back is not billed at once
        Rest(Dt, default);
        Assert.Equal(0, Rest(cactus.Seconds * 0.8f, touching));
    }

    // Walks through a field of thorns at a speed for some seconds and counts the pricks, its position known once a step
    private static int Walk(ContactTicker ticker, ContactProfile thorns, float speed, float seconds, float step)
    {
        var pricks = 0;
        for (var t = 0f; t < seconds; t += step)
            if (ticker.Tick(step, new ContactTouch(null, thorns), new Vector3(speed * t, 0f, 0f), out _) > 0)
                pricks++;
        return pricks;
    }

    [Fact]
    public void ThornsPrickOnlyWhatMovesAndNeverFasterThanTheirInterval()
    {
        var thorns = new ContactProfile(2, 0.5f, WhileMoving: true);
        Assert.Equal(0, Walk(new ContactTicker(), thorns, speed: 0f, seconds: 5f, Dt));

        const float seconds = 5f;
        // The same walk costs about the same however often the body's position is known (a frame, a network state)
        foreach (var step in new[] { 1f / 144f, Dt, 1f / 20f })
        {
            var pricks = Walk(new ContactTicker(), thorns, speed: 2f, seconds, step);
            Assert.InRange(pricks, seconds / thorns.Seconds * 0.6f, seconds / thorns.Seconds + 1f);
        }
    }

    [Fact]
    public void SteppingInAndOutOfThornsNeverPricksFasterThanStayingIn()
    {
        var thorns = new ContactProfile(2, 0.5f, WhileMoving: true);
        var ticker = new ContactTicker();
        var pricks = 0;
        const float seconds = 3f;
        var frame = 0;
        for (var t = 0f; t < seconds; t += Dt, frame++)
        {
            var touch = frame / 6 % 2 == 0 ? new ContactTouch(null, thorns) : default;
            if (ticker.Tick(Dt, touch, new Vector3(4f * t, 0f, 0f), out _) > 0) pricks++;
        }
        Assert.InRange(pricks, 1, (int)(seconds / thorns.Seconds) + 1);
    }

    // Drags a slime through a field of the block and says what it lost
    private static Slime Dragged(string block, bool thornProof)
    {
        var chunks = StoneFloor(out var chunk);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 1, z, Block(block).Id, 0);
        var kind = EntityRegistry.Require("slime");
        var type = new EntityType
        {
            Name = kind.Name, DisplayName = kind.DisplayName, MaxHealth = kind.MaxHealth, ModelPath = kind.ModelPath,
            Model = kind.Model, ThornProof = thornProof,
        };
        var slime = new Slime(type, new Vector3(3.5f, 1f + Slime.HalfExtent, 8.5f));
        for (var i = 0; i < 60; i++)
        {
            slime.Nudge(new Vector3(0.05f, 0f, 0f), chunks);
            slime.UpdateHazards(Dt, chunks);
        }
        return slime;
    }

    [Fact]
    public void ThornsHurtAMobMovingThroughThemUnlessItIsThornProof()
    {
        var pricked = Dragged("garden_thorns", thornProof: false);
        Assert.True(pricked.Health < pricked.MaxHealth);
        Assert.Equal(0u, pricked.Effects.Mask);

        var poisoned = Dragged("garden_poison_thorns", thornProof: false);
        Assert.NotEqual(0u, poisoned.Effects.Mask & StatusEffectRegistry.Require("poison").Bit);

        var proof = Dragged("garden_poison_thorns", thornProof: true);
        Assert.Equal(proof.MaxHealth, proof.Health);
        Assert.Equal(0u, proof.Effects.Mask);
    }

    [Fact]
    public void ACactusSparesMobs()
    {
        var chunks = StoneFloor(out var chunk);
        chunk.SetBlockRaw(2, 1, 1, Block("cactus").Id, 0);
        Assert.Equal(default, TouchOf(chunks, new Vector3(1.7f, 1f, 1.5f), mob: true));
    }

    private static ContactProfile? Parse(string json, bool solid = false)
    {
        var definition = JsonSerializer.Deserialize<BlockDefinition>(json, ContentFiles.JsonOptions)!;
        definition.Solid = solid;
        return BlockFieldRules.ParseContact(definition, "thorn.json");
    }

    [Fact]
    public void ANumberIsAPlayerOnlyTouchAndAnObjectNamesTheRest()
    {
        Assert.Null(Parse("{}"));
        Assert.Null(Parse("""{ "contactDamage": 0 }"""));
        Assert.Equal(new ContactProfile(3, ContactDamage.TickSeconds), Parse("""{ "contactDamage": 3 }"""));
        Assert.Equal(new ContactProfile(2, 0.75f, WhileMoving: true, HurtsMobs: true, "poison", 4f),
            Parse("""
                { "contactDamage": { "damage": 2, "seconds": 0.75, "whileMoving": true, "hurtsMobs": true,
                                     "effect": "poison", "effectSeconds": 4 } }
                """));
    }

    [Theory]
    [InlineData("""{ "contactDamage": -1 }""", false)]
    [InlineData("""{ "contactDamage": 1.5 }""", false)]
    [InlineData("""{ "contactDamage": { "damage": 2, "seconds": 0 } }""", false)]
    [InlineData("""{ "contactDamage": { "damage": 2, "effectSeconds": 4 } }""", false)]
    // No body moves inside a solid block
    [InlineData("""{ "contactDamage": { "damage": 2, "whileMoving": true } }""", true)]
    public void AnImpossibleContactIsRefusedNamingItsFile(string json, bool solid) =>
        Assert.Contains("thorn.json", Assert.Throws<InvalidOperationException>(() => Parse(json, solid)).Message);

    [Fact]
    public void AnEffectLastsAsLongAsTheBlockSays()
    {
        var poison = StatusEffectRegistry.Require("poison");
        var thorns = new ContactProfile(2, 0.5f, WhileMoving: true, HurtsMobs: true, poison.Name, poison.DurationSeconds / 4f);
        Assert.Equal(0.25f, thorns.EffectScale, 4);
        Assert.Equal(1f, (thorns with { EffectSeconds = null }).EffectScale);
    }
}
