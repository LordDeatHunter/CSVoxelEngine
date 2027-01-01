using System;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The Old Bloom's fight: covered by its petals it plays every attack its phase knows, the hall-shaking quake last, then
/// slowly peels itself open and rests with its hearts bare before it snaps shut and starts over. A heart's death ends the
/// rest at once with a shriek that shakes rocks off the ceiling for some seconds (<see cref="BoulderFall.Shed"/>), while it
/// cowers and does nothing else; from then on it knows one more attack and waits less between them. Every attack is
/// marked on the floor before it strikes, for a shorter time the more hearts are dead, and reaches far fighters as well as
/// near ones: roots whip out under everybody, vines go once round the hall (jump them), an arm for every dead heart and
/// one more, each longer than before, thorn seeds come down on the farthest and leave thorns standing, lines of roots run
/// out between the pillars, and the quake's boulders fall on all (<see cref="BoulderFall"/>), the more the less health it
/// has left. No attack starts while a mark of another still waits to strike. Whoever keeps out of its reach draws a barrage
/// of roots now and then besides, whatever it plays (<see cref="BloomBarrage"/>).
/// As its petals open a burst of drift spores flies out of it and a few spitter blooms come up round its stalk; until no
/// more than a few of them live (<see cref="AddsToOpenWith"/>) it stays covered and plays another turn instead of opening
/// (<see cref="GardenAdds"/> sees to it that they always go).
/// </summary>
internal sealed class BloomFight(OldBloom bloom, GardenArena arena) : GardenFight(bloom, arena)
{
    private enum Stage { Entering, Attacking, Recovering, Peeling, Resting, Closing, Shaken }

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

    // A called bloom's room to a wall and to a fighter, and the tries at a spot for it
    private const float BloomClearance = 0.8f;
    private const float BloomFighterRoom = 2f;
    private const int BloomTries = 12;

    private readonly OldBloom _bloom = bloom;
    private BloomBarrage _barrage = new(bloom, arena);
    private Stage _stage;
    private float _timer;
    private int _turn;
    private int _step;
    private int _waves;
    private float _wave;
    private float _release;
    private float _rocks;
    private int _rockWave;

    // The phase as an index into the per-phase tuning
    private int Pace => _bloom.Phase - 1;

    /// <summary>The boulders one quake brings down with <paramref name="healthShare"/> of the health left: more as it
    /// falls.</summary>
    internal static int BouldersAt(float healthShare) =>
        (int)MathF.Round(MathUtils.Lerp(GardenBossConfig.BloomBouldersDying, GardenBossConfig.BloomBouldersWhole, healthShare));

    /// <summary>The most of its called mobs that may live as it opens, in a fight against <paramref name="players"/>.</summary>
    internal static int AddsToOpenWith(int players) =>
        GardenBossConfig.OpenWithAdds + (players - 1) / GardenBossConfig.OpenWithAddsPlayers;

    /// <inheritdoc />
    protected override void Begin()
    {
        _turn = 0;
        _waves = 0;
        _release = 0f;
        _barrage = new BloomBarrage(_bloom, Arena);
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
            _bloom.Recovering = true;
            _stage = Stage.Shaken;
            _timer = GardenBossConfig.RockFallSeconds;
            _rocks = 0f;
            _rockWave = 0;
            return;
        }

        // One under way as it starts to peel still runs out; none is called then
        if (_stage is Stage.Attacking or Stage.Recovering or Stage.Peeling)
            _barrage.Tick(deltaTime, Pace, _stage == Stage.Peeling ? [] : Fighters, Random);
        else _barrage.Stop();

        _timer -= deltaTime;
        switch (_stage)
        {
            case Stage.Entering or Stage.Closing:
                if (!_bloom.IsResting) return;
                NextTurn();
                return;

            case Stage.Shaken:
                ShedRocks(deltaTime);
                if (_timer > 0f || !_bloom.IsResting || AnyBlowPending()) return;
                _bloom.Recovering = false;
                NextTurn();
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
                _bloom.Bare();
                LetOut();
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

    // Its heart's shriek shook the ceiling loose: rocks come down wave after wave, and it does nothing else
    private void ShedRocks(float deltaTime)
    {
        _rocks -= deltaTime;
        if (_timer <= 0f || _rocks > 0f || Fighters.Count == 0) return;
        _rocks = GardenBossConfig.RockWaveSeconds;
        BoulderFall.Shed(_bloom, Arena, Fighters, _rockWave++, Random);
    }

    private void NextTurn()
    {
        _turn++;
        _step = 0;
        NextAttack();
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
        // It never bares its hearts while too much of what it let out still lives: another turn instead
        if (_step >= turn.Length && _bloom.Adds.Living > AddsToOpenWith(_bloom.Players))
        {
            _turn++;
            _step = 0;
        }
        if (_step >= turn.Length)
        {
            _bloom.Begin(BloomMove.Peel);
            _stage = Stage.Peeling;
            _timer = _bloom.SecondsTo(BloomMove.Peel, OldBloom.BareEvent);
            return;
        }
        // Every turn starts one attack further on, the quake staying last
        var opening = turn.Length - 1;
        var move = _step < opening ? turn[(_step + _turn) % opening] : turn[_step];
        // Its lines of roots take every root its rig has: they wait for a barrage's
        if (move == BloomMove.Spokes && _barrage.IsRunning)
        {
            _stage = Stage.Recovering;
            return;
        }
        Launch(move);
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
                // Whoever it is meant for stands midway between two arms, as far from the next one as can be
                var start = AngleOf(Flat(PickFighter()) - Arena.Center) - MathF.PI / ArmsAt(Pace);
                for (var arm = 0; arm < ArmsAt(Pace); arm++) _bloom.Lay(ArmOf(Arena.Floor, start, Pace, arm));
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

    /// <summary>The arms its vines sweep the hall with at <paramref name="pace"/> (its dead hearts): one more than
    /// those.</summary>
    internal static int ArmsAt(int pace) => pace + 1;

    /// <summary>Arm <paramref name="arm"/> of a sweep whose first lies at <paramref name="start"/>: they are spread evenly
    /// round the stalk, turn together once round, and are longer by some links for every dead heart.</summary>
    internal static GardenMark ArmOf(Vector3 floor, float start, int pace, int arm) =>
        GardenMark.Vine(floor, start + MathF.Tau * arm / ArmsAt(pace), GardenBossConfig.SweepInner,
            GardenBossConfig.SweepInner
                + GardenBossConfig.At(GardenBossConfig.SweepLinks, pace) * GardenBossConfig.SweepLinkBlocks,
            GardenBossConfig.At(GardenBossConfig.SweepLeadSeconds, pace),
            GardenBossConfig.At(GardenBossConfig.SweepPassSeconds, pace) * ArmsAt(pace));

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
            GardenBossConfig.At(GardenBossConfig.WhipAnnounceSeconds, Pace)));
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
                GardenBossConfig.ThornRadius, GardenBossConfig.At(GardenBossConfig.SeedFlightSeconds, Pace)));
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
                    GardenBossConfig.At(GardenBossConfig.SpokeAnnounceSeconds, Pace)
                        + segment * GardenBossConfig.SpokeStepSeconds));
            }
        }
    }

    // --- What it lets out ---

    // The spores leave all round at once; the blooms come up near the stalk, spread round it
    private void LetOut()
    {
        var more = _bloom.Players - 1;
        var home = Arena.Floor.Y + GardenBossConfig.AddSporeHeight;
        var spores = GardenBossConfig.At(GardenBossConfig.BurstSpores, Pace) + more;
        var turned = Random.NextSingle() * MathF.Tau;
        for (var i = 0; i < spores; i++)
        {
            var away = Toward(turned + MathF.Tau * i / spores);
            var from = Arena.OnFloor(Arena.Center + away * GardenBossConfig.BurstRadius)
                       + new Vector3(0f, GardenBossConfig.BurstHeight, 0f);
            var launch = new Vector3(away.X, 0f, away.Y) * GardenBossConfig.BurstSpeed
                         + new Vector3(0f, GardenBossConfig.BurstLift, 0f);
            _bloom.Adds.TryCall(new GardenCall(DriftSpore.EntityName, from, home, launch));
        }

        var blooms = GardenBossConfig.At(GardenBossConfig.BurstBlooms, Pace) + more / 2;
        for (var i = 0; i < blooms; i++) RaiseBloom(turned + MathF.Tau * i / blooms, MathF.Tau / blooms);
    }

    // One bloom somewhere in its share of the ring round the stalk, on open floor and under nobody's feet
    private void RaiseBloom(float angle, float share)
    {
        for (var tries = 0; tries < BloomTries; tries++)
        {
            var spot = Arena.Center + Toward(angle + (Random.NextSingle() - 0.5f) * share)
                * MathUtils.Lerp(GardenBossConfig.BurstBloomNear, GardenBossConfig.BurstBloomFar, Random.NextSingle());
            if (!Arena.IsOpen(spot, BloomClearance) || AnyoneAt(spot)) continue;
            if (_bloom.Adds.TryCall(new GardenCall(SpitterBloom.EntityName, Arena.OnFloor(spot)))) return;
        }
    }

    private bool AnyoneAt(Vector2 spot)
    {
        foreach (var fighter in Fighters)
            if (Vector2.Distance(Flat(fighter), spot) < BloomFighterRoom) return true;
        return false;
    }

    /// <summary>A seed that came down leaves its thorns standing.</summary>
    protected override void OnStruck(in GardenMark mark)
    {
        if (mark.Kind == GardenMarkKind.ThornSeed)
            _bloom.Lay(GardenMark.Thorns(mark.Origin, mark.Outer, GardenBossConfig.ThornPatchSeconds));
    }
}
