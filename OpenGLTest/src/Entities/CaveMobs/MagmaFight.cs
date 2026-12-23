using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental's fight, on the authoritative side only (singleplayer and the server): what its body does when.
/// A loop with a beat: it surfaces at a station (<see cref="MagmaArena.Stations"/>), plays a phrase of attacks
/// (<see cref="MagmaPhrases"/>), each squared up to its target, announced by its clip's wind-up and the ground marks it
/// lays (<see cref="MagmaMark"/>) and struck when a mark's clock runs out, is spent for a moment after the phrase's
/// heavy attack, then dives and glides to the next station under a surfacing ring. Two rules keep it fair: no attack is
/// launched while another's marks are still live (the cataclysm's two halves strike disjoint ground), and no mark
/// strikes sooner than <see cref="MagmaElementalConfig.MinAnnounceSeconds"/> after it was laid. Targets are shared out:
/// the focus moves on one fighter every phrase, the arms take the fighters in reach in turn, a smash drops a boulder on
/// every fighter and the ranged attacks (<see cref="MagmaRanged"/>) pick the far ones. Standing off is no shelter: with
/// nobody in reach a close attack plays as its ranged stand-in, and after
/// <see cref="MagmaElementalConfig.FarPatienceSeconds"/> of that geysers go up under whoever stands far. A health threshold reached starts the next phase with an untouchable
/// roar; with nobody in the arena for <see cref="MagmaElementalConfig.ResetSeconds"/> it heals and sleeps in the
/// opening until somebody comes back. It bills nothing itself: each <see cref="Update"/> leaves the frame's
/// <see cref="Blows"/> and the boulders and bombs to fly (<see cref="Falls"/>) for the cave manager. GL-free.
/// </summary>
internal sealed class MagmaFight(MagmaElemental boss, MagmaArena arena)
{
    private enum Stage { Dormant, Entering, Rising, Waiting, Squaring, Attacking, Recovering, Slumped, Traveling, Enraging }

    private readonly List<IMobTarget> _fighters = [];
    private readonly List<IMobTarget> _picked = [];
    private readonly List<MagmaMark> _struck = [];
    private readonly List<(IMobTarget Target, MagmaMarkKind Kind)> _hitOnce = [];
    private Stage _stage = Stage.Dormant;
    private float _timer;
    private float _empty;
    private IReadOnlyList<MagmaAttack> _phrase = [];
    private int _phraseIndex = -1;
    private int _step;
    private MagmaAttack _attack;
    private MagmaAttack? _played;
    private IMobTarget? _focus;
    private IMobTarget? _aimed;
    private Vector3 _aim;
    private int _focusTurn;
    private int _closeTurn;
    private int _bombTurn;
    private int _barrage;
    private Vector2 _barrageLine;
    private int _geysers;
    private float _geyserTimer;
    private float _far;
    private bool _rightArm = true;
    private bool _clockwise = true;

    /// <summary>The dice of the fight (the phrase picked, where a spare boulder falls); a test seeds its own.</summary>
    public Random Random { get; set; } = Random.Shared;

    /// <summary>The blows the most recent <see cref="Update"/> landed, for the manager to bill.</summary>
    public List<MagmaBlow> Blows { get; } = [];

    /// <summary>The boulders and bombs the most recent <see cref="Update"/> set flying.</summary>
    public List<MagmaFall> Falls { get; } = [];

    /// <summary>The marks of boulders and bombs that came down during the most recent <see cref="Update"/>.</summary>
    public List<int> LandedFalls { get; } = [];

    /// <summary>Whether the most recent <see cref="Update"/> called every flying boulder and bomb off.</summary>
    public bool FallsCanceled { get; private set; }

    /// <summary>The phrase under way (its index in the phase's book), -1 before the first.</summary>
    public int PhraseIndex => _phraseIndex;

    /// <summary>The fighter the phrase under way is aimed at.</summary>
    public IMobTarget? Focus => _focus;

    /// <summary>Where a dying body's loot lands: on the ring beside it, never in the lava.</summary>
    public Vector3 LootPoint
    {
        get
        {
            var offset = new Vector2(boss.Position.X, boss.Position.Z) - arena.Center;
            var heading = offset.LengthSquared() > 1f ? Vector2.Normalize(offset) : -arena.ArmDirection(0);
            var at = arena.Center + heading * RingMiddle;
            return new Vector3(at.X, arena.LavaTop + 1f, at.Y);
        }
    }

    private const float RingMiddle =
        (WorldGenerationConfig.VolcanoArenaOpeningRadius + WorldGenerationConfig.VolcanoArenaRingRadius) * 0.5f;

    /// <summary>One frame of the fight against <paramref name="targets"/>.</summary>
    public void Update(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        Blows.Clear();
        Falls.Clear();
        LandedFalls.Clear();
        FallsCanceled = false;
        Gather(targets);

        _struck.Clear();
        boss.RunMarks(deltaTime, _struck);
        foreach (var mark in _struck) Strike(mark);

        if (TickReset(deltaTime)) return;
        if (boss.PhaseDue && _stage != Stage.Enraging) BeginEnrage();
        TickGeysers(deltaTime);
        // Its patience runs while it stands there with nobody to strike, and is restored only by somebody in reach
        if (AnyInReach()) _far = 0f;
        else if (boss.IsVulnerable && _fighters.Count > 0) _far += deltaTime;
        Advance(deltaTime);
    }

    // The fighters: every living target in the arena; an immune one (a hovering camera) only when nobody else is
    private void Gather(IReadOnlyList<IMobTarget> targets)
    {
        _fighters.Clear();
        var mortal = false;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsDead || !arena.InFight(FeetOf(target))) continue;
            _fighters.Add(target);
            mortal |= !target.IsImmune;
        }
        if (mortal) _fighters.RemoveAll(static target => target.IsImmune);
        if (_focus != null && !_fighters.Contains(_focus)) _focus = _fighters.Count > 0 ? _fighters[0] : null;
    }

    private static Vector3 FeetOf(IMobTarget target) => target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    // With nobody in the arena long enough the fight starts over: it heals, melts and sleeps in the opening
    private bool TickReset(float deltaTime)
    {
        if (_fighters.Count > 0)
        {
            _empty = 0f;
            return false;
        }
        _empty += deltaTime;
        if (_stage == Stage.Dormant || _empty < MagmaElementalConfig.ResetSeconds) return false;

        boss.ClearMarks();
        FallsCanceled = true;
        _geysers = 0;
        boss.Restore();
        if (!boss.IsSubmerged) boss.Begin(MagmaMove.Submerge);
        boss.Destination = arena.Center;
        _stage = Stage.Dormant;
        _phraseIndex = -1;
        return true;
    }

    private void Advance(float deltaTime)
    {
        switch (_stage)
        {
            case Stage.Dormant:
                if (!boss.IsResting || !boss.Arrived || !AnyoneWithin(MagmaElementalConfig.WakeRadius)) return;
                boss.Dormant = false;
                boss.Shielded = true;
                boss.Begin(MagmaMove.Entrance);
                _stage = Stage.Entering;
                return;

            case Stage.Entering or Stage.Enraging:
                if (!boss.IsResting) return;
                boss.Shielded = false;
                BeginPhrase();
                return;

            case Stage.Rising:
                if (boss.IsResting) BeginPhrase();
                return;

            case Stage.Waiting:
                if (_fighters.Count > 0) BeginPhrase();
                return;

            case Stage.Squaring:
                _timer -= deltaTime;
                if (_aimed != null && _fighters.Contains(_aimed)) _aim = FeetOf(_aimed);
                var faces = boss.TurnTo(_aim, deltaTime);
                if ((faces || _timer <= 0f) && boss.Marks.Count == 0) Launch();
                return;

            case Stage.Attacking:
                if (_attack == MagmaAttack.Spit) LobBombs();
                if (_attack == MagmaAttack.Barrage) LobBarrage();
                if (!boss.IsResting) return;
                _stage = Stage.Recovering;
                _timer = MagmaElementalConfig.RecoverSeconds[MagmaElementalConfig.PhaseIndex(boss.Phase)];
                return;

            case Stage.Recovering:
                _timer -= deltaTime;
                if (_timer > 0f || RunsOn()) return;
                _step++;
                NextStep();
                return;

            case Stage.Slumped:
                _timer -= deltaTime;
                if (_timer > 0f) return;
                boss.Spent = false;
                BeginDive();
                return;

            case Stage.Traveling:
                if (boss.IsResting && boss.Arrived && !Has(MagmaMarkKind.Surfacing))
                {
                    boss.Begin(MagmaMove.Emerge);
                    _stage = Stage.Rising;
                }
                return;
        }
    }

    private bool AnyoneWithin(float radius)
    {
        foreach (var fighter in _fighters)
            if (Vector2.DistanceSquared(arena.Center, Flat(fighter.Eye)) <= radius * radius) return true;
        return false;
    }

    private bool Has(MagmaMarkKind kind)
    {
        var marks = boss.Marks;
        for (var i = 0; i < marks.Count; i++)
            if (marks[i].Kind == kind) return true;
        return false;
    }

    // Whether the attack just played is still running over the arena (a surge's front, the ring's bursts): the next
    // one, and the slump, wait for it; boulders and bombs fall on into the slump
    private bool RunsOn() => Has(MagmaMarkKind.Surge) || Has(MagmaMarkKind.Eruption) || _geysers > 0
                             || (_step + 1 < _phrase.Count && boss.Marks.Count > 0);

    // --- Phrases ---

    private void BeginPhrase()
    {
        if (_fighters.Count == 0)
        {
            _stage = Stage.Waiting;
            return;
        }
        _phraseIndex = MagmaPhrases.Next(boss.Phase, _phraseIndex, Random);
        _phrase = MagmaPhrases.Of(boss.Phase)[_phraseIndex];
        _step = 0;
        _played = null;
        _focus = _fighters[_focusTurn++ % _fighters.Count];
        NextStep();
    }

    // The phrase's next attack, a close one played at range when nobody is in reach (once: two stand-ins running are one)
    private void NextStep()
    {
        if (_fighters.Count == 0)
        {
            _stage = Stage.Waiting;
            return;
        }
        // Kept at arm's length for too long, it answers before the phrase goes on: geysers under the far ones
        if (_far >= MagmaElementalConfig.FarPatienceSeconds && _step < _phrase.Count)
        {
            _far = 0f;
            _step--;
            Square(MagmaAttack.Geysers);
            return;
        }
        for (; _step < _phrase.Count; _step++)
        {
            var attack = _phrase[_step];
            if (MagmaPhrases.IsClose(attack) && !AnyInReach())
            {
                attack = MagmaPhrases.AtRange(attack);
                if (_played == attack) continue;
            }
            Square(attack);
            return;
        }
        boss.Spent = true;
        boss.Begin(MagmaMove.Slump);
        _stage = Stage.Slumped;
        _timer = MagmaElementalConfig.SpentSeconds[MagmaElementalConfig.PhaseIndex(boss.Phase)];
    }

    private void Square(MagmaAttack attack)
    {
        _attack = attack;
        TakeAim(attack);
        _stage = Stage.Squaring;
        _timer = MagmaElementalConfig.FaceTimeoutSeconds;
    }

    /// <summary>Whether a fighter stands within the arms' reach of the body: near enough, in the strikes' height band.</summary>
    public bool InReach(IMobTarget target)
    {
        var feet = FeetOf(target);
        return Vector2.DistanceSquared(Flat(feet), Flat(boss.Position))
               <= MagmaElementalConfig.MeleeReach * MagmaElementalConfig.MeleeReach
               && feet.Y >= arena.LavaTop - MagmaElementalConfig.StrikeBelow
               && feet.Y <= arena.LavaTop + MagmaElementalConfig.StrikeAbove;
    }

    private bool AnyInReach()
    {
        foreach (var fighter in _fighters)
            if (InReach(fighter)) return true;
        return false;
    }

    // Who the attack squares up to: the arms take the fighters in reach in turn, a ranged attack the farthest, the arena's own
    // attacks (and a smash nobody stands near) the phrase's focus
    private void TakeAim(MagmaAttack attack)
    {
        _aimed = _focus ?? _fighters[0];
        if (MagmaPhrases.IsRanged(attack))
        {
            SortFar();
            _aimed = _picked[0];
        }
        else if (MagmaPhrases.IsClose(attack) || attack == MagmaAttack.Smash)
        {
            _picked.Clear();
            foreach (var fighter in _fighters)
                if (InReach(fighter)) _picked.Add(fighter);
            if (_picked.Count > 0) _aimed = _picked[_closeTurn++ % _picked.Count];
        }
        _aim = FeetOf(_aimed);
    }

    // The fighters out of the arms' reach, farthest first; all of them when every one is in reach
    private void SortFar()
    {
        _picked.Clear();
        foreach (var fighter in _fighters)
            if (!InReach(fighter)) _picked.Add(fighter);
        if (_picked.Count == 0) _picked.AddRange(_fighters);
        for (var i = 1; i < _picked.Count; i++)
        {
            var moved = _picked[i];
            var distance = Range(moved);
            var slot = i - 1;
            for (; slot >= 0 && Range(_picked[slot]) < distance; slot--) _picked[slot + 1] = _picked[slot];
            _picked[slot + 1] = moved;
        }
    }

    private float Range(IMobTarget target) => Vector2.DistanceSquared(Flat(target.Eye), Flat(boss.Position));

    // --- Attacks ---

    private void Launch()
    {
        _played = _attack;
        _hitOnce.Clear();
        _stage = Stage.Attacking;
        switch (_attack)
        {
            case MagmaAttack.Slam:
                var side = _rightArm ? 1f : -1f;
                var slam = _rightArm ? MagmaMove.SlamRight : MagmaMove.SlamLeft;
                _rightArm = !_rightArm;
                boss.Begin(slam);
                LayFist(MagmaMarkKind.Slam, slam, MagmaElementalConfig.SlamAhead, side * MagmaElementalConfig.SlamSide,
                    MagmaElementalConfig.SlamRadius);
                return;

            case MagmaAttack.Crush:
                boss.Begin(MagmaMove.Crush);
                LayFist(MagmaMarkKind.Crush, MagmaMove.Crush, MagmaElementalConfig.CrushAhead, 0f, MagmaElementalConfig.CrushRadius);
                return;

            case MagmaAttack.Smash:
                boss.Begin(MagmaMove.Smash);
                LayFist(MagmaMarkKind.Smash, MagmaMove.Smash, MagmaElementalConfig.CrushAhead, 0f, MagmaElementalConfig.SmashRadius);
                return;

            case MagmaAttack.Sweep:
                var arm = _rightArm ? 1f : -1f;
                var sweep = _rightArm ? MagmaMove.SweepRight : MagmaMove.SweepLeft;
                _rightArm = !_rightArm;
                boss.Begin(sweep);
                var (sin, cos) = MathF.SinCos(MathUtils.ToRadians(MagmaElementalConfig.SweepTurnDegrees));
                var line = boss.Heading * cos + boss.Side * (arm * sin);
                var seconds = boss.EventSeconds(sweep, MagmaElemental.ImpactEvent);
                boss.Lay(MagmaMark.Sector(MagmaMarkKind.Sweep, Feet, MathF.Atan2(line.Z, line.X), MagmaElementalConfig.SweepInner,
                    MagmaElementalConfig.SweepOuter, MathUtils.ToRadians(MagmaElementalConfig.SweepHalfAngleDegrees), seconds, seconds));
                return;

            case MagmaAttack.Surge:
                boss.Begin(MagmaMove.Surge);
                LaySurge(boss.EventSeconds(MagmaMove.Surge, MagmaElemental.ImpactEvent));
                return;

            case MagmaAttack.Erupt:
                boss.Begin(MagmaMove.Erupt);
                LayEruption(boss.EventSeconds(MagmaMove.Erupt, MagmaElemental.ImpactEvent));
                return;

            case MagmaAttack.Cataclysm:
                boss.Begin(MagmaMove.Erupt);
                var impact = boss.EventSeconds(MagmaMove.Erupt, MagmaElemental.ImpactEvent);
                LayEruption(impact);
                LaySurge(impact);
                return;

            case MagmaAttack.Spit:
                boss.Begin(MagmaMove.Spit);
                return;

            case MagmaAttack.Lance:
                boss.Begin(MagmaMove.Lance);
                MagmaRanged.LayLance(boss, Feet, Flat(_aim), boss.EventSeconds(MagmaMove.Lance, MagmaElemental.ImpactEvent));
                return;

            case MagmaAttack.Barrage:
                boss.Begin(MagmaMove.Barrage);
                _barrage = 0;
                _barrageLine = MagmaRanged.LineTo(Flat(boss.Position), Flat(_aim), Flat(boss.Heading));
                return;

            case MagmaAttack.Geysers:
                boss.Begin(MagmaMove.Geyser);
                _geysers = MagmaElementalConfig.GeyserBursts[MagmaElementalConfig.PhaseIndex(boss.Phase)];
                _geyserTimer = boss.EventSeconds(MagmaMove.Geyser, MagmaElemental.ImpactEvent)
                               - MagmaElementalConfig.GeyserFuseSeconds;
                return;
        }
    }

    // The body's feet on the lava
    private Vector3 Feet => new(boss.Position.X, arena.LavaTop, boss.Position.Z);

    // A disc where the fists come down: ahead of the body by how far its target stands (within the arms' swing), off to
    // the striking arm's side
    private void LayFist(MagmaMarkKind kind, MagmaMove move, float ahead, float side, float radius)
    {
        var distance = Vector2.Distance(Flat(_aim), Flat(boss.Position));
        var reach = Math.Clamp(distance, ahead - 1f, ahead + 1.4f);
        var center = Flat(boss.Position) + Flat(boss.Heading) * reach + Flat(boss.Side) * side;
        boss.Lay(MagmaMark.Disc(kind, arena.OnGround(center), radius, boss.EventSeconds(move, MagmaElemental.ImpactEvent)));
    }

    // The arm holding the most fighters (the focus' nearest with nobody on one), and from phase 2 the arm opposite:
    // each marked in segments from its tip to the ring, the front reaching one after another from the impact on
    private void LaySurge(float impact)
    {
        Span<int> onArm = stackalloc int[4];
        foreach (var fighter in _fighters)
            if (arena.TryArm(Flat(fighter.Eye), MagmaElementalConfig.SurgeMargin, out var held, out _)) onArm[held]++;
        var arm = arena.NearestArm(Flat((_focus ?? _fighters[0]).Eye));
        for (var a = 0; a < 4; a++)
            if (onArm[a] > onArm[arm]) arm = a;
        LaySurgeArm(arm, impact);
        if (boss.Phase >= 2) LaySurgeArm((arm + 2) % 4, impact);
    }

    private void LaySurgeArm(int arm, float impact)
    {
        const float tip = WorldGenerationConfig.VolcanoArenaRadius;
        // It stops where the ring's own bursts begin, so the two never mark the same ground
        const float ring = WorldGenerationConfig.VolcanoArenaRingRadius + MagmaElementalConfig.EruptOuterMargin;
        const float length = MagmaElementalConfig.SurgeSegmentBlocks;
        var direction = arena.ArmDirection(arm);
        var inward = arena.ArmYaw(arm) + MathF.PI;
        var segments = (int)MathF.Ceiling((tip - ring) / length);
        for (var s = 0; s < segments; s++)
        {
            var outer = tip - s * length;
            var span = MathF.Min(length, outer - ring);
            var start = arena.Center + direction * outer;
            var height = arena.HeightAt(arena.Center + direction * (outer - span * 0.5f));
            boss.Lay(MagmaMark.Strip(MagmaMarkKind.Surge, new Vector3(start.X, height, start.Y), inward, span,
                (float)WorldGenerationConfig.VolcanoArenaArmHalfWidth + MagmaElementalConfig.SurgeMargin,
                impact + (s + 1) * MagmaElementalConfig.SurgeSegmentSeconds, MagmaElementalConfig.SurgeSegmentSeconds));
        }
    }

    // The ring's sectors, bursting one after another from the focus' own, the way round changing every time
    private void LayEruption(float impact)
    {
        var first = arena.SectorOf(Flat((_focus ?? _fighters[0]).Eye));
        var way = _clockwise ? 1 : -1;
        _clockwise = !_clockwise;
        var gap = MagmaElementalConfig.EruptGapSeconds[MagmaElementalConfig.PhaseIndex(boss.Phase)];
        var center = new Vector3(arena.Center.X, arena.LavaTop, arena.Center.Y);
        const int sectors = MagmaElementalConfig.EruptSectors;
        for (var k = 0; k < sectors; k++)
        {
            var sector = ((first + way * k) % sectors + sectors) % sectors;
            boss.Lay(MagmaMark.Sector(MagmaMarkKind.Eruption, center, arena.SectorYaw(sector),
                WorldGenerationConfig.VolcanoArenaOpeningRadius,
                WorldGenerationConfig.VolcanoArenaRingRadius + MagmaElementalConfig.EruptOuterMargin,
                MagmaArena.SectorSpan * 0.5f, impact + k * gap, MagmaElementalConfig.EruptFillSeconds));
        }
    }

    // Each release of the spit clip lobs one bomb at where a far fighter stands right now, the far ones in turn
    private void LobBombs()
    {
        foreach (var release in MagmaElemental.ReleaseEvents)
        {
            if (!boss.Animation.ConsumeEvent(release) || _fighters.Count == 0) continue;
            SortFar();
            var target = _picked[_bombTurn++ % _picked.Count];
            Lob(MagmaRanged.GroundUnder(arena, target));
        }
    }

    // Each release of the barrage clip lobs the next bomb of a row that walks along the line to the far fighter it was
    // aimed at, from short of where that fighter stands now to past it: stepping back does not get out of it, stepping
    // aside does
    private void LobBarrage()
    {
        foreach (var release in MagmaElemental.BarrageEvents)
        {
            if (!boss.Animation.ConsumeEvent(release) || _fighters.Count == 0) continue;
            var target = _aimed != null && _fighters.Contains(_aimed) ? _aimed : _fighters[0];
            Lob(MagmaRanged.BarrageLanding(arena, target, _barrageLine, _barrage++));
        }
    }

    private void Lob(Vector3 landing)
    {
        var id = boss.Lay(MagmaMark.Disc(MagmaMarkKind.Bomb, landing, MagmaElementalConfig.SpitRadius,
            MagmaElementalConfig.SpitFlightSeconds));
        Falls.Add(new MagmaFall(id, boss.SpitOrigin, landing, 0f, MagmaElementalConfig.SpitFlightSeconds, Bomb: true));
    }

    // The geysers still to come burst one after another under where the far fighters stand at that moment, wherever
    // that is (a ledge, a block they placed): each is marked for its fuse, so whoever keeps moving is never caught
    private void TickGeysers(float deltaTime)
    {
        if (_geysers <= 0) return;
        _geyserTimer -= deltaTime;
        if (_geyserTimer > 0f) return;
        _geysers--;
        _geyserTimer = MagmaElementalConfig.GeyserGapSeconds;
        if (_fighters.Count == 0) return;
        SortFar();
        for (var i = 0; i < _picked.Count && i < MagmaElementalConfig.GeyserTargets; i++)
            boss.Lay(MagmaMark.Disc(MagmaMarkKind.Geyser, MagmaRanged.GroundUnder(arena, _picked[i]),
                MagmaElementalConfig.GeyserRadius, MagmaElementalConfig.GeyserFuseSeconds));
    }

    // A smash shakes a boulder loose onto every fighter, then spare ones onto footing near them, one after another
    private void ShakeBoulders()
    {
        if (_fighters.Count == 0) return;
        var spare = MagmaElementalConfig.BoulderExtras[MagmaElementalConfig.PhaseIndex(boss.Phase)];
        for (var i = 0; i < _fighters.Count + spare; i++)
        {
            var landing = i < _fighters.Count
                ? arena.OnGround(Flat(FeetOf(_fighters[i])))
                : SpareLanding(_fighters[Random.Next(_fighters.Count)]);
            var seconds = MagmaElementalConfig.BoulderFirstSeconds + i * MagmaElementalConfig.BoulderGapSeconds;
            var id = boss.Lay(MagmaMark.Disc(MagmaMarkKind.Boulder, landing, MagmaElementalConfig.BoulderRadius, seconds));
            var turn = (Random.NextSingle() * 2f - 1f) * 0.6f;
            Falls.Add(new MagmaFall(id, arena.WallPoint(landing, turn), landing,
                seconds - MagmaElementalConfig.BoulderFlightSeconds, MagmaElementalConfig.BoulderFlightSeconds, Bomb: false));
        }
    }

    // Footing within the scatter of a fighter; where the fighter stands when no try finds any
    private Vector3 SpareLanding(IMobTarget near)
    {
        var feet = Flat(FeetOf(near));
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var angle = Random.NextSingle() * MathF.Tau;
            var radius = MathF.Sqrt(Random.NextSingle()) * MagmaElementalConfig.BoulderScatterBlocks;
            var point = feet + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            if (arena.OnFooting(point)) return arena.OnGround(point);
        }
        return arena.OnGround(feet);
    }

    // --- Strikes ---

    private void Strike(MagmaMark mark)
    {
        var from = boss.Position;
        switch (mark.Kind)
        {
            case MagmaMarkKind.Slam:
                Bill(mark, MagmaElementalConfig.SlamDamage, HitKind.Heavy, from, MagmaElementalConfig.StrikeKnockbackSpeed,
                    MagmaElementalConfig.StrikeKnockbackLift, MagmaElementalConfig.StrikeBurnScale);
                return;
            case MagmaMarkKind.Crush:
                Bill(mark, MagmaElementalConfig.CrushDamage, HitKind.Heavy, from, MagmaElementalConfig.StrikeKnockbackSpeed,
                    MagmaElementalConfig.StrikeKnockbackLift, MagmaElementalConfig.StrikeBurnScale);
                return;
            case MagmaMarkKind.Smash:
                Bill(mark, MagmaElementalConfig.SmashDamage, HitKind.Heavy, from, MagmaElementalConfig.StrikeKnockbackSpeed,
                    MagmaElementalConfig.StrikeKnockbackLift, MagmaElementalConfig.StrikeBurnScale);
                ShakeBoulders();
                return;
            case MagmaMarkKind.Sweep:
                Bill(mark, MagmaElementalConfig.SweepDamage, HitKind.Heavy, from, MagmaElementalConfig.SweepKnockbackSpeed,
                    MagmaElementalConfig.SweepKnockbackLift, 0f, groundedOnly: true);
                return;
            case MagmaMarkKind.Boulder:
                LandedFalls.Add(mark.Id);
                Bill(mark, MagmaElementalConfig.BoulderDamage, HitKind.Area, mark.Origin, MagmaElementalConfig.BoulderKnockbackSpeed,
                    MagmaElementalConfig.BoulderKnockbackLift, 0f);
                return;
            case MagmaMarkKind.Bomb:
                LandedFalls.Add(mark.Id);
                Bill(mark, MagmaElementalConfig.SpitDamage, HitKind.Area, mark.Origin, MagmaElementalConfig.SpitKnockbackSpeed,
                    MagmaElementalConfig.SpitKnockbackLift, MagmaElementalConfig.SpitBurnScale);
                return;
            case MagmaMarkKind.Lance:
                // A wall of magma as high as the chamber: no ledge is over it, only the side is out of it
                Bill(mark, MagmaElementalConfig.LanceDamage, HitKind.Area, mark.Origin, MagmaElementalConfig.LanceKnockbackSpeed,
                    MagmaElementalConfig.LanceKnockbackLift, MagmaElementalConfig.LanceBurnScale, tall: true);
                return;
            case MagmaMarkKind.Geyser:
                Bill(mark, MagmaElementalConfig.GeyserDamage, HitKind.Area, mark.Origin, MagmaElementalConfig.GeyserKnockbackSpeed,
                    MagmaElementalConfig.GeyserKnockbackLift, MagmaElementalConfig.GeyserBurnScale);
                return;
            case MagmaMarkKind.Surge:
                // The front runs toward the ring and carries whoever it catches that way
                Bill(mark, MagmaElementalConfig.SurgeDamage, HitKind.Area, mark.Origin, MagmaElementalConfig.SurgeKnockbackSpeed,
                    MagmaElementalConfig.SurgeKnockbackLift, MagmaElementalConfig.SurgeBurnScale, groundedOnly: true, once: true);
                return;
            case MagmaMarkKind.Eruption:
                Bill(mark, MagmaElementalConfig.EruptDamage, HitKind.Area, mark.Origin, MagmaElementalConfig.EruptKnockbackSpeed,
                    MagmaElementalConfig.EruptKnockbackLift, MagmaElementalConfig.EruptBurnScale, once: true);
                return;
        }
    }

    // How far under and over a mark's ground a body's feet may be for the strike to reach it
    private const float BandBelow = 1.5f;
    private const float BandAbove = 3.5f;

    // Every mortal fighter whose feet stand inside the struck mark, near its height (at any height for a tall one); a low
    // strike only when grounded, a running one (a surge's segments, the ring's sectors) once per attack
    private void Bill(MagmaMark mark, int damage, HitKind kind, Vector3 from, float speed, float lift, float burn,
        bool groundedOnly = false, bool once = false, bool tall = false)
    {
        foreach (var fighter in _fighters)
        {
            if (fighter.IsImmune || (groundedOnly && !fighter.IsGrounded)) continue;
            var feet = FeetOf(fighter);
            var level = tall || (feet.Y >= mark.Origin.Y - BandBelow && feet.Y <= mark.Origin.Y + BandAbove);
            if (!level || !mark.Covers(feet)) continue;
            if (once)
            {
                if (_hitOnce.Contains((fighter, mark.Kind))) continue;
                _hitOnce.Add((fighter, mark.Kind));
            }
            Blows.Add(new MagmaBlow(fighter, damage, kind, from, speed, lift, burn));
        }
    }

    // --- Diving and phases ---

    // Melts and glides to another station, the one nearest the fighter the next phrase is for, under a ring that fills
    // until it rises there
    private void BeginDive()
    {
        boss.Begin(MagmaMove.Submerge);
        var here = Flat(boss.Position);
        var next = _fighters.Count > 0 ? Flat(_fighters[_focusTurn % _fighters.Count].Eye) : arena.Center;
        var destination = arena.Center;
        var nearest = float.MaxValue;
        foreach (var station in arena.Stations)
        {
            if (Vector2.DistanceSquared(station, here) < 1f) continue;
            var distance = Vector2.DistanceSquared(station, next);
            if (distance >= nearest) continue;
            nearest = distance;
            destination = station;
        }
        boss.Destination = destination;
        var melt = boss.Animation.Find(MagmaElemental.ClipOf(MagmaMove.Submerge))?.Length ?? 0f;
        var seconds = melt + MathF.Max(MagmaElementalConfig.MinSubmergedSeconds,
            Vector2.Distance(here, destination) / MagmaElementalConfig.TravelSpeed);
        boss.Lay(MagmaMark.Sector(MagmaMarkKind.Surfacing, arena.OnGround(destination), 0f,
            MagmaElementalConfig.SurfaceMarkRadius - 0.6f, MagmaElementalConfig.SurfaceMarkRadius, MathF.PI, seconds, seconds));
        _stage = Stage.Traveling;
    }

    // The next phase: everything under way is called off and it roars, untouchable, then opens the phase's first phrase
    private void BeginEnrage()
    {
        boss.ClearMarks();
        FallsCanceled = true;
        _geysers = 0;
        boss.PhaseDue = false;
        boss.Phase = Math.Min(3, boss.Phase + 1);
        boss.Spent = false;
        boss.Shielded = true;
        boss.Begin(MagmaMove.Enrage);
        _stage = Stage.Enraging;
        _phraseIndex = -1;
    }
}
