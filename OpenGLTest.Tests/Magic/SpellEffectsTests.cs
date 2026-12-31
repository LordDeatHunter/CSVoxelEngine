using System;
using VoxelEngine.Magic;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>What an accepted cast does (<see cref="SpellEffects"/>), over a headless server world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpellEffectsTests : IDisposable
{
    private SupportTestWorld? _world;
    private World? _clientWorld;

    public SpellEffectsTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        _clientWorld?.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private SupportTestWorld World() => _world ??= new SupportTestWorld();

    [Fact]
    public void OnlyAnAuthoritativeWorldInstallsTheEffect()
    {
        var server = World().World;
        Assert.NotNull(server.Spells);
        Assert.NotNull(server.Caster.Effect);

        _world!.Dispose();
        _world = null;
        _clientWorld = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        Assert.Null(_clientWorld.Spells);
        Assert.Null(_clientWorld.Caster.Effect);
    }
}
