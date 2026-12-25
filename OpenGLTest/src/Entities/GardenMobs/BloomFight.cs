using System;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The Old Bloom's fight: covered by its petals it plays every attack its phase knows, the hall-shaking quake last, then
/// slowly peels itself open and rests with its hearts bare before it snaps shut and starts over. A heart's death ends the
/// rest at once with a shriek, and from then on it knows one more attack and waits less between them. Every attack is
/// marked on the floor before it strikes, and reaches far fighters as well as near ones: roots whip out under everybody,
/// a vine goes once round the hall (jump it), thorn seeds come down on the farthest and leave thorns standing, lines of
/// roots run out between the pillars, and the quake's boulders fall on all (<see cref="BoulderFall"/>), the more the less
/// health it has left. No attack starts while a mark of another still waits to strike.
/// </summary>
internal sealed class BloomFight(OldBloom bloom, GardenArena arena) : GardenFight(bloom, arena)
{
    private enum Stage { Entering, Attacking, Recovering, Peeling, Resting, Closing }

    // Each phase's attacks in order; the quake always ends the turn
    private static readonly BloomMove[][] Turns =
    [
        [BloomMove.Whip, BloomMove.Sweep, BloomMove.Quake],
        [BloomMove.Whip, BloomMove.Seeds, BloomMove.Sweep, BloomMove.Quake],
        [BloomMove.Spokes, BloomMove.Whip, BloomMove.Seeds, BloomMove.Sweep, BloomMove.Quake],
    ];

    // How near the stalk no spare root or thorn seed comes up
    private const float StalkRoom = 2.4f;
    private const float SpareNear = 2.6f;
    private const float SpareFar = 5.5f;

    private readonly OldBloom _bloom = bloom;
    private Stage _stage;
    private float _timer;
    private int _turn;
    private int _step;
    private int _waves;
    private float _wave;
    private float _release;

    // The phase as an index into the per-phase tuning
    private int Pace => _bloom.Phase - 1;

    /// <summary>The boulders one quake brings down with <paramref name="healthShare"/> of the health left: more as it
    /// falls.</summary>
    internal static int BouldersAt(float healthShare) =>
        (int)MathF.Round(MathUtils.Lerp(GardenBossConfig.BloomBouldersDying, GardenBossConfig.BloomBouldersWhole, healthShare));

    /// <inheritdoc />
    protected override void Begin()
    {
        _turn = 0;
        _waves = 0;
        _release = 0f;
        _bloom.Begin(BloomMove.Rise);
        _stage = Stage.Entering;
    }

    /// <inheritdoc />
    protected override void Advance(float deltaTime)
    {
        if (_bloom.HeartDue)
        {
            _bloom.HeartDue = false;
            _bloom.Begin(BloomMove.Shriek);
            _stage = Stage.Entering;
            return;
        }

        _timer -= deltaTime;
        switch (_stage)
        {
            case Stage.Entering or Stage.Closing:
                if (!_bloom.IsResting) return;
                _turn++;
                _step = 0;
                NextAttack();
                return;

            case Stage.Attacking:
                TickAttack(deltaTime);
                if (_waves > 0 || _release > 0f || !_bloom.IsResting || AnyBlowPending()) return;
                _step++;
                _stage = Stage.Recovering;
                _timer = GardenBossConfig.At(GardenBossConfig.BloomRecoverSeconds, Pace);
                return;

            case Stage.Recovering:
                if (_timer <= 0f) NextAttack();
                return;

            case Stage.Peeling:
                if (_timer > 0f) return;
                _bloom.Open = true;
                _stage = Stage.Resting;
                _timer = GardenBossConfig.At(GardenBossConfig.BloomRestSeconds, Pace);
                return;

            case Stage.Resting:
                if (_timer > 0f) return;
                _bloom.Open = false;
                _bloom.Begin(BloomMove.Close);
                _stage = Stage.Closing;
                return;
        }
    }

    private void NextAttack()
    {
        // Nobody left to attack: it waits, covered, until somebody is back or the reset puts it to sleep
        if (Fighters.Count == 0)
        {
            _stage = Stage.Recovering;
            return;
        }
        var turn = Turns[Pace];
        if (_step >= turn.Length)
        {
            _bloom.Begin(BloomMove.Peel);
            _stage = Stage.Peeling;
            _timer = _bloom.SecondsTo(BloomMove.Peel, OldBloom.BareEvent);
            return;
        }
        // Every turn starts one attack further on, the quake staying last
        var opening = turn.Length - 1;
        Launch(_step < opening ? turn[(_step + _turn) % opening] : turn[_step]);
        _stage = Stage.Attacking;
    }

    private void Launch(BloomMove move)
    {
        switch (move)
        {
            case BloomMove.Whip:
                _waves = GardenBossConfig.At(GardenBossConfig.WhipWaves, Pace);
                _wave = 0f;
                return;

            case BloomMove.Sweep:
                _bloom.Begin(move);
                // It lies down well away from whoever it is meant for, and reaches them half a turn later
                var start = AngleOf(Flat(PickFighter()) - Arena.Center) + MathF.PI;
                _bloom.Lay(GardenMark.Vine(Arena.Floor, start, GardenBossConfig.SweepInner, GardenBossConfig.SweepOuter,
                    GardenBossConfig.SweepLeadSeconds, GardenBossConfig.At(GardenBossConfig.SweepTurnSeconds, Pace)));
                return;

            case BloomMove.Seeds:
                _bloom.Begin(move);
                _release = MathF.Max(0.01f, _bloom.SecondsTo(move, OldBloom.ReleaseEvent));
                return;

            case BloomMove.Spokes:
                _bloom.Begin(move);
                LaySpokes(AngleOf(Flat(PickFighter()) - Arena.Center));
                return;

            default:
                _bloom.Begin(BloomMove.Quake);
                var impact = MathF.Max(GardenBossConfig.MinAnnounceSeconds, _bloom.SecondsTo(move, OldBloom.ImpactEvent));
                _bloom.Lay(GardenMark.Disc(GardenMarkKind.Slam, Arena.Floor, GardenBossConfig.QuakeRadius, impact));
                BoulderFall.Lay(_bloom, Arena, Fighters, Arena.Floor, impact,
                    BouldersAt(_bloom.Health / (float)_bloom.MaxHealth), Random);
                return;
        }
    }

    private IMobTarget PickFighter() => Fighters[Random.Next(Fighters.Count)];

    // The attacks that go on after their launch: the whips come in waves, the seeds leave at their clip's release
    private void TickAttack(float deltaTime)
    {
        if (_release > 0f)
        {
            _release -= deltaTime;
            if (_release <= 0f) ThrowSeeds();
        }
        if (_waves <= 0) return;
        _wave -= deltaTime;
        if (_wave > 0f) return;
        _wave = GardenBossConfig.At(GardenBossConfig.WhipGapSeconds, Pace);
        _waves--;
        if (_bloom.IsResting) _bloom.Begin(BloomMove.Whip);
        foreach (var fighter in Fighters) LayWhip(Flat(fighter));
        for (var spare = 0; spare < GardenBossConfig.WhipSpares && Fighters.Count > 0; spare++) LayWhip(Beside(PickFighter()));
    }

    private void LayWhip(Vector2 at)
    {
        at = Arena.Clamp(at, 0.5f);
        _bloom.Lay(GardenMark.Disc(GardenMarkKind.RootWhip, Arena.OnFloor(at), GardenBossConfig.WhipRadius,
            GardenBossConfig.WhipAnnounceSeconds));
    }

    // A spot a few steps off a fighter, to any side
    private Vector2 Beside(IMobTarget fighter) =>
        Flat(fighter) + Toward(Random.NextSingle() * MathF.Tau) * MathUtils.Lerp(SpareNear, SpareFar, Random.NextSingle());

    // The first seed is for the farthest fighter, one for each other, the rest land beside them
    private void ThrowSeeds()
    {
        if (Fighters.Count == 0) return;
        var room = GardenBossConfig.ThornPatchMax - Count(GardenMarkKind.ThornPatch);
        var seeds = Math.Min(room, GardenBossConfig.At(GardenBossConfig.SeedCount, Pace));
        var farthest = Farthest();
        for (var i = 0; i < seeds; i++)
        {
            var at = i == 0 ? Flat(farthest) : i < Fighters.Count ? Flat(Fighters[i]) : Beside(PickFighter());
            var offset = at - Arena.Center;
            if (offset.Length() < StalkRoom) at = Arena.Center + Toward(AngleOf(offset)) * StalkRoom;
            _bloom.Lay(GardenMark.Disc(GardenMarkKind.ThornSeed, Arena.OnFloor(Arena.Clamp(at, 0.5f)),
                GardenBossConfig.ThornRadius, GardenBossConfig.SeedFlightSeconds));
        }
    }

    // Lines of roots run out all round, the first toward a fighter; a pillar or a wall stops one
    private void LaySpokes(float toward)
    {
        for (var line = 0; line < GardenBossConfig.SpokeLines; line++)
        {
            var angle = toward + MathF.Tau * line / GardenBossConfig.SpokeLines;
            for (var segment = 0; segment < GardenBossConfig.SpokeSegments; segment++)
            {
                var start = Arena.Center + Toward(angle)
                    * (GardenBossConfig.SpokeInner + segment * GardenBossConfig.SpokeSegmentLength);
                if (!Arena.IsOpen(start + Toward(angle) * (GardenBossConfig.SpokeSegmentLength * 0.5f), 0.3f)) break;
                _bloom.Lay(GardenMark.Spoke(Arena.OnFloor(start), angle, GardenBossConfig.SpokeSegmentLength,
                    GardenBossConfig.SpokeHalfWidth,
                    GardenBossConfig.SpokeAnnounceSeconds + segment * GardenBossConfig.SpokeStepSeconds));
            }
        }
    }

    /// <summary>A seed that came down leaves its thorns standing.</summary>
    protected override void OnStruck(in GardenMark mark)
    {
        if (mark.Kind == GardenMarkKind.ThornSeed)
            _bloom.Lay(GardenMark.Thorns(mark.Origin, mark.Outer, GardenBossConfig.ThornPatchSeconds));
    }
}
