using System;
using System.Linq;
using VoxelEngine.Entities.CaveMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental's phrase book: a phase opens with its first phrase, the next is never the one just played, every
/// phrase ends on its one heavy attack (after which the body is spent), and a close attack has a ranged stand-in.
/// </summary>
public sealed class MagmaPhrasesTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void APhaseOpensWithItsFirstPhraseAndNeverRepeatsThePhraseJustPlayed(int phase)
    {
        var random = new Random(phase);
        var last = MagmaPhrases.Next(phase, -1, random);
        Assert.Equal(0, last);
        var played = new bool[MagmaPhrases.Of(phase).Count];
        for (var i = 0; i < 400; i++)
        {
            var next = MagmaPhrases.Next(phase, last, random);
            Assert.NotEqual(last, next);
            Assert.InRange(next, 0, played.Length - 1);
            played[next] = true;
            last = next;
        }
        Assert.All(played, Assert.True);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryPhraseEndsOnItsOnlyHeavyAttack(int phase)
    {
        foreach (var phrase in MagmaPhrases.Of(phase))
        {
            Assert.True(MagmaPhrases.IsHeavy(phrase[^1]));
            Assert.DoesNotContain(phrase.Take(phrase.Length - 1), MagmaPhrases.IsHeavy);
        }
    }

    [Fact]
    public void ACloseAttackHasARangedStandInAndEveryOtherIsItself()
    {
        foreach (var attack in Enum.GetValues<MagmaAttack>())
        {
            var atRange = MagmaPhrases.AtRange(attack);
            Assert.False(MagmaPhrases.IsClose(atRange));
            if (!MagmaPhrases.IsClose(attack)) Assert.Equal(attack, atRange);
        }
    }
}
