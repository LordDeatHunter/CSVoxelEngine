using System;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>
/// Which attack of the stand comes next: a shuffled round of all three, never the same one twice in a row and never a round in
/// the order of the one before it, so with two attacks a stand no two stands in a row are alike. A target out of reach is
/// answered with the lob, whatever the round says.
/// </summary>
internal sealed class StandBag(Func<float> roll)
{
    private readonly SandwormPhase[] _round = [SandwormPhase.Spew, SandwormPhase.Bow, SandwormPhase.Brood];
    private readonly SandwormPhase[] _before = new SandwormPhase[3];
    private int _next = 3;
    private SandwormPhase _last;

    /// <summary>The next attack against a target <paramref name="distance"/> blocks off; no brood while
    /// <paramref name="brood"/> is false.</summary>
    public SandwormPhase Take(float distance, bool brood)
    {
        SandwormPhase attack;
        do
        {
            if (_next >= _round.Length) Shuffle();
            attack = _round[_next++];
        } while (attack == _last || (attack == SandwormPhase.Brood && !brood));
        _last = attack;
        var reach = attack == SandwormPhase.Bow ? SandwormStandConfig.BowMaxRange : SandwormStandConfig.LobFromBlocks;
        return attack != SandwormPhase.Brood && distance > reach ? SandwormPhase.Lob : attack;
    }

    private void Shuffle()
    {
        _next = 0;
        _round.CopyTo(_before, 0);
        for (var i = _round.Length - 1; i > 0; i--) Swap(i, Math.Min(i, (int)(roll() * (i + 1))));
        if (_round[0] == _last) Swap(0, 1);
        if (_round.AsSpan().SequenceEqual(_before)) Swap(1, 2);
    }

    private void Swap(int a, int b) => (_round[a], _round[b]) = (_round[b], _round[a]);
}
