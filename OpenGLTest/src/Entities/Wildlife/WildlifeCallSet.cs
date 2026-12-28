using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Config;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>The ambient calls the wildlife makes: the crows' caw, the ducks' quacks, the boars' and dire boars' grunts,
/// the camels' groans, the cows' moos, the buffaloes' grumbling and the triceratops' rumble, and the giant wasps' buzz.</summary>
internal sealed class WildlifeCallSet(WorldSounds sounds, Random random)
{
    private readonly WildlifeCalls[] _calls = Build((group, at) => sounds.PlayAt(group, at), random);
    private readonly WaspBuzz _wasps = new(sounds);

    /// <summary>Lets the <paramref name="animals"/> near <paramref name="listener"/> be heard.</summary>
    public void Tick(float deltaTime, IReadOnlyList<Animal> animals, Vector3 listener)
    {
        foreach (var calls in _calls) calls.Tick(deltaTime, animals, listener);
        _wasps.Tick(animals);
    }

    // One per calling species, each on its own timer
    private static WildlifeCalls[] Build(Action<string, Vector3> play, Random random) =>
    [
        new(play, random, WildlifeKind.Crow, SfxLibrary.CrowCawGroup, AudioConfig.CrowCawRangeBlocks,
            AudioConfig.CrowCawMinSeconds, AudioConfig.CrowCawMaxSeconds),
        new(play, random, WildlifeKind.Duck, SfxLibrary.DuckAmbientGroup, AudioConfig.DuckQuackRangeBlocks,
            AudioConfig.DuckQuackMinSeconds, AudioConfig.DuckQuackMaxSeconds),
        new(play, random, WildlifeKind.Boar, SfxLibrary.BoarAmbientGroup, AudioConfig.BoarGruntRangeBlocks,
            AudioConfig.BoarGruntMinSeconds, AudioConfig.BoarGruntMaxSeconds),
        new(play, random, WildlifeKind.DireBoar, SfxLibrary.DireBoarAmbientGroup, AudioConfig.BoarGruntRangeBlocks,
            AudioConfig.BoarGruntMinSeconds, AudioConfig.BoarGruntMaxSeconds),
        new(play, random, WildlifeKind.Camel, SfxLibrary.CamelAmbientGroup, AudioConfig.CamelGroanRangeBlocks,
            AudioConfig.CamelGroanMinSeconds, AudioConfig.CamelGroanMaxSeconds),
        new(play, random, WildlifeKind.Cow, SfxLibrary.CowAmbientGroup, AudioConfig.CattleCallRangeBlocks,
            AudioConfig.CattleCallMinSeconds, AudioConfig.CattleCallMaxSeconds),
        new(play, random, WildlifeKind.Panda, SfxLibrary.PandaAmbientGroup, PandaConfig.CallRangeBlocks,
            PandaConfig.CallMinSeconds, PandaConfig.CallMaxSeconds),
        new(play, random, WildlifeKind.Buffalo, SfxLibrary.BuffaloAmbientGroup, AudioConfig.CattleCallRangeBlocks,
            AudioConfig.CattleCallMinSeconds, AudioConfig.CattleCallMaxSeconds),
        new(play, random, WildlifeKind.Triceratops, SfxLibrary.TriceratopsAmbientGroup, AudioConfig.TriceratopsCallRangeBlocks,
            AudioConfig.TriceratopsCallMinSeconds, AudioConfig.TriceratopsCallMaxSeconds),
    ];
}
