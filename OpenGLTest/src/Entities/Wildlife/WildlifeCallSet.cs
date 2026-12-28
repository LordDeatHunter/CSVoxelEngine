using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Config;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>The ambient calls the wildlife makes: the crows' caw, the ducks' quacks, the boars' and dire boars' grunts,
/// the camels' groans, the cows' moos, the buffaloes' grumbling and the triceratops' rumble.</summary>
internal static class WildlifeCallSet
{
    /// <summary>One <see cref="WildlifeCalls"/> per calling species, each on its own timer.</summary>
    public static WildlifeCalls[] Build(Action<string, Vector3> play, Random random) =>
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
        new(play, random, WildlifeKind.Buffalo, SfxLibrary.BuffaloAmbientGroup, AudioConfig.CattleCallRangeBlocks,
            AudioConfig.CattleCallMinSeconds, AudioConfig.CattleCallMaxSeconds),
        new(play, random, WildlifeKind.Triceratops, SfxLibrary.TriceratopsAmbientGroup, AudioConfig.TriceratopsCallRangeBlocks,
            AudioConfig.TriceratopsCallMinSeconds, AudioConfig.TriceratopsCallMaxSeconds),
    ];
}
