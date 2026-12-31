using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Juice;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles.Sandworms;

/// <summary>
/// The sandworm's cosmetic show and its sounds (never on a headless server): the thumping rumble of a summon, the mound that
/// runs over its head wherever it swims, with an earthquake that shakes the camera harder the nearer it is, sand churned
/// up where it will come out (more chips, faster and wider the closer it gets), a burst wherever it breaks through, lands
/// or goes back under, the dust its body drags, the roar of its call, a mouthful of sand going out, and its death: a last
/// roar, the head coming down, the body falling in from the tail on. The stand's show is
/// <see cref="SandwormStandEffects"/>'s. Reads only what a mirror has too
/// (<see cref="Sandworm.Phase"/>, its clock and the brain signals), so a client plays the same show. Main thread only.
/// </summary>
internal sealed class SandwormEffects
{
    private readonly World _world;
    private readonly BlockDebrisSystem _debris;
    private readonly ChunkManager _chunks;
    private readonly GroundHeave _heave;
    private readonly SandSpray _sand;
    private readonly SandwormStandEffects _stand;
    private readonly Dictionary<Sandworm, State> _states = [];
    private readonly List<Sandworm> _gone = [];
    private float _poolChips;
    // The seconds the freshest pool of each kind had left last frame
    private float _freshSand;
    private float _freshVenom;

    private sealed class State
    {
        public SandwormPhase Phase;
        // The phase's clock last frame; negative as a phase starts, so a moment at 0 is passed too
        public float Seconds;
        public float DeathProgress;
        public float Chips;
        public float UntilRumble;
        public bool Seen;
    }

    internal SandwormEffects(World world, BlockDebrisSystem debris, ChunkManager chunks, GroundHeave heave, SpriteParticleSystem sprites)
    {
        _world = world;
        _debris = debris;
        _chunks = chunks;
        _heave = heave;
        _sand = new SandSpray(debris, chunks);
        _stand = new SandwormStandEffects(world, chunks, heave, _sand, sprites);
    }

    /// <summary>Plays one frame of every worm's effects.</summary>
    internal void Update(float deltaTime, IReadOnlyList<Sandworm> worms)
    {
        if (deltaTime <= 0f) return;
        Simmer(deltaTime);
        _stand.Simmer(_world.Populations.Quicksand, deltaTime);
        foreach (var state in _states.Values) state.Seen = false;
        foreach (var worm in worms)
        {
            if (!_states.TryGetValue(worm, out var state))
                _states[worm] = state = new State { Phase = worm.Phase, Seconds = worm.PhaseSeconds, DeathProgress = worm.DeathProgress };
            state.Seen = true;
            Deflect(worm);
            if (worm.IsDying)
            {
                Die(worm, state);
                continue;
            }
            if (worm.Phase != state.Phase)
            {
                ChangePhase(worm, state.Phase);
                Warn(worm);
                state.Phase = worm.Phase;
                state.Seconds = -1f;
                state.Chips = 0f;
                state.UntilRumble = 0f;
            }
            Step(worm, state, deltaTime);
            Erupt(worm);
            state.Seconds = worm.PhaseSeconds;
        }

        _gone.Clear();
        foreach (var (worm, state) in _states)
            if (!state.Seen) _gone.Add(worm);
        foreach (var worm in _gone) _states.Remove(worm);
    }

    // A blow a plated body segment turned aside throws metal sparks off the plate
    private void Deflect(Sandworm worm)
    {
        if (worm.LastDeflect is not { } at) return;
        _debris.Spark(at, SandwormConfig.DeflectSparkColor, SandwormConfig.HeadRadiusBlocks * 0.6f, 10, 4f, 0.08f);
        worm.LastDeflect = null;
    }

    private void Step(Sandworm worm, State state, float dt)
    {
        var head = worm.Position;
        var seconds = worm.PhaseSeconds;
        if (SandwormColumn.Holds(worm.Phase))
        {
            _stand.Step(worm, state.Seconds, dt);
            return;
        }
        switch (worm.Phase)
        {
            case SandwormPhase.Thump:
                var rise = MathUtils.Clamp01(seconds / SandwormConfig.ThumpSeconds);
                _sand.Churn(ref state.Chips, head, rise, dt);
                if (!Rumbles(state, SandwormConfig.ThumpPulseSeconds, dt)) break;
                Shake(SandwormConfig.ThumpShake * (0.5f + 0.5f * rise), head);
                _world.Sounds.PlayAt(SfxLibrary.WormRumbleGroup, head, volume: 0.4f + 0.6f * rise);
                break;
            case SandwormPhase.Dig or SandwormPhase.Retreat or SandwormPhase.Ridge or SandwormPhase.Circle or SandwormPhase.Ring:
                // Not a grain moves in the hush before it comes up
                if (worm.Phase == SandwormPhase.Dig && worm.Telegraph >= 0.999f) break;
                Tunnel(worm, state, dt);
                if (worm.Phase == SandwormPhase.Dig && worm.Telegraph > 0f)
                    _sand.Churn(ref state.Chips, worm.SurfacePoint, worm.Telegraph, dt);
                break;
            case SandwormPhase.TailSlam when seconds < SandwormConfig.TailSlamWindupSeconds:
                // The sand churns harder where the tail will come down as it rises
                _sand.Churn(ref state.Chips, worm.SurfacePoint, seconds / SandwormConfig.TailSlamWindupSeconds, dt);
                break;
            case SandwormPhase.Dash or SandwormPhase.Coil:
                Drag(worm, state, dt);
                break;
            case SandwormPhase.Call:
                Call(worm, state, dt);
                break;
            case SandwormPhase.Leap:
                if (seconds < SandwormConfig.LeapWindupSeconds) _sand.Churn(ref state.Chips, head, seconds / SandwormConfig.LeapWindupSeconds, dt);
                if (Passed(worm, state, SandwormConfig.LeapWindupSeconds)) BreakOut(head);
                break;
            case SandwormPhase.Quicksand when Passed(worm, state, SandwormConfig.QuicksandWindupSeconds):
                Heave(worm);
                break;
            case SandwormPhase.Spit:
                var blasts = worm.IsEnraged ? SandwormConfig.SpitBlastsEnraged : SandwormConfig.SpitBlasts;
                for (var i = 0; i < blasts; i++)
                    if (Passed(worm, state, SandwormConfig.SpitWindupSeconds + i * SandwormConfig.SpitIntervalSeconds)) Heave(worm);
                break;
        }
    }

    // How it left one phase for the next: out of the sand, down out of the air, or back under
    private void ChangePhase(Sandworm worm, SandwormPhase from)
    {
        var head = worm.Position;
        if (SandwormColumn.Holds(worm.Phase))
        {
            _stand.Begin(worm, from);
        }
        else if (worm.Phase == SandwormPhase.Breach)
        {
            BreakOut(head);
        }
        else if (from is SandwormPhase.Air or SandwormPhase.Leap)
        {
            var ground = _sand.Ground(head.X, head.Z);
            _sand.Throw(ground, SandwormConfig.BreachChips, SandwormConfig.TelegraphSpeedMax, SandwormConfig.TelegraphRadiusMax);
            _heave.Raise(_chunks, ground);
            Shake(SandwormConfig.LandShake, head);
            _world.Sounds.PlayAt(SfxLibrary.WormDiveGroup, ground);
        }
        else if (from is SandwormPhase.Dash or SandwormPhase.Coil or SandwormPhase.Call or SandwormPhase.Spit or SandwormPhase.Quicksand)
        {
            _sand.Throw(head, SandwormConfig.DiveChips, SandwormConfig.TelegraphSpeedMax, SandwormConfig.TelegraphRadiusMin * 2f);
            _world.Sounds.PlayAt(SfxLibrary.WormDiveGroup, head, volume: 0.6f);
        }
        else if (worm.Phase is SandwormPhase.Call or SandwormPhase.Spit or SandwormPhase.Quicksand or SandwormPhase.Leap or SandwormPhase.Coil)
        {
            _sand.Throw(head, SandwormConfig.DiveChips, SandwormConfig.TelegraphSpeedMax, SandwormConfig.TelegraphRadiusMin * 2f);
            _world.Sounds.PlayAt(SfxLibrary.WormEruptGroup, head);
        }
    }

    // What is heard before a blow: its throat, or the length of it going up; and its jaws shut on whatever it came up under
    private void Warn(Sandworm worm)
    {
        switch (worm.Phase)
        {
            case SandwormPhase.Leap or SandwormPhase.Dash or SandwormPhase.Spit or SandwormPhase.Quicksand:
                _world.Sounds.PlayAt(SfxLibrary.WormGrowlGroup, worm.Position);
                return;
            case SandwormPhase.TailSlam:
                _world.Sounds.PlayAt(SfxLibrary.WormRearGroup, worm.SurfacePoint);
                return;
            case SandwormPhase.Air:
                _world.Sounds.PlayAt(SfxLibrary.WormChompGroup, worm.Position);
                return;
        }
    }

    private void BreakOut(Vector3 head) => BreakOut(_world, _chunks, _heave, _sand, head);

    /// <summary>It breaks out of the ground at <paramref name="at"/>'s column, whole.</summary>
    internal static void BreakOut(World world, ChunkManager chunks, GroundHeave heave, SandSpray sand, Vector3 at)
    {
        var ground = sand.Ground(at.X, at.Z);
        sand.Throw(ground, SandwormConfig.BreachChips, SandwormConfig.TelegraphSpeedMax * 1.4f, SandwormConfig.TelegraphRadiusMax);
        heave.Raise(chunks, ground);
        Shake(world, SandwormConfig.BreachShake, at, SandwormConfig.QuakeRangeBlocks * 1.4f);
        world.Sounds.PlayAt(SfxLibrary.WormBreachGroup, ground);
    }

    // Under the sand: a mound runs along over its head, higher the nearer the surface it swims, and the ground quakes
    private void Tunnel(Sandworm worm, State state, float dt)
    {
        var head = worm.Position;
        var distance = Vector3.Distance(_world.Camera.Position, head);
        _world.Camera.AddShake(SandwormEffectRules.HoldTrauma(SandwormEffectRules.QuakeTrauma(SandwormPhase.Dig, distance), dt));
        if (distance > JuiceConfig.SlamHeaveEffectRangeBlocks) return;
        var ground = _sand.Ground(head.X, head.Z);
        var height = SandwormEffectRules.MoundHeight(ground.Y - head.Y);
        if (height <= 0f) return;
        _heave.Swell(_chunks, ground, SandwormConfig.MoundRadius, height, SandwormConfig.MoundSeconds);
        _sand.Throw(ground, SandSpray.Whole(ref state.Chips, SandwormConfig.MoundChipsPerSecond, dt),
            SandwormConfig.TelegraphSpeedMin, SandwormConfig.MoundRadius);
        if (Rumbles(state, SandwormConfig.RumbleSeconds, dt)) _world.Sounds.PlayAt(SfxLibrary.WormRumbleGroup, ground);
    }

    // The dust along whatever of it lies on the sand, and the scrape of its plates
    private void Drag(Sandworm worm, State state, float dt)
    {
        if (Rumbles(state, SandwormConfig.SlideSoundSeconds, dt)) _world.Sounds.PlayAt(SfxLibrary.WormSlideGroup, worm.Position);
        var count = SandSpray.Whole(ref state.Chips, SandwormConfig.DashChipsPerSecond, dt);
        if (count == 0) return;
        for (var i = 0; i < worm.Chain.Count; i += 3)
            if (worm.IsExposed(i))
                _sand.Throw(worm.Chain[i], count, SandwormConfig.TelegraphSpeedMin * 2f, Sandworm.SegmentHalfExtent(i));
    }

    // Reared up: it drums, then roars, and the mounds its scarabs are digging out of churn meanwhile
    private void Call(Sandworm worm, State state, float dt)
    {
        var head = worm.Position;
        if (Passed(worm, state, SandwormConfig.CallRoarSeconds))
        {
            Shake(SandwormConfig.RoarShake, head);
            _world.Sounds.PlayAt(SfxLibrary.WormRoarGroup, head);
        }
        else if (worm.PhaseSeconds < SandwormConfig.CallRoarSeconds && Rumbles(state, SandwormConfig.ThumpPulseSeconds * 0.5f, dt))
        {
            Shake(SandwormConfig.ThumpShake, head);
            _world.Sounds.PlayAt(SfxLibrary.WormRumbleGroup, head);
        }
        if (worm.Telegraph <= 0f || worm.PhaseSeconds >= SandwormConfig.CallEmergeSeconds) return;
        var count = SandSpray.Whole(ref state.Chips, SandwormEffectRules.ChipsPerSecond(worm.Telegraph) / SandwormConfig.CallScarabs, dt);
        if (count == 0) return;
        for (var i = 0; i < SandwormConfig.CallScarabs; i++)
            _sand.Throw(ScarabMounds.At(worm.SurfacePoint, worm.SurfaceYaw, i), count, SandwormConfig.TelegraphSpeedMin * 2f,
                SandwormConfig.CallMoundRadius);
    }

    // A mouthful of sand goes out
    private void Heave(Sandworm worm)
    {
        var lips = worm.Position + SandwormPose.Direction(worm.Chain, 0) * SandwormConfig.HeadReachBlocks;
        _sand.Throw(lips, 10, SandwormConfig.TelegraphSpeedMax * 0.6f, SandwormConfig.TelegraphRadiusMin);
        _world.Sounds.PlayAt(SfxLibrary.WormHeaveGroup, lips);
    }

    // A ridge's front, a ring as it starts and a rising tail kick sand up where the eruption will come; each eruption
    // throws the ground up with a burst and a jolt, all of one moment with one sound, where it is nearest
    private void Erupt(Sandworm worm)
    {
        foreach (var mark in worm.SandMarks)
            _sand.Throw(mark, 6, SandwormConfig.TelegraphSpeedMin * 2f, SandwormConfig.TelegraphRadiusMin * 0.6f);
        if (worm.SandBursts.Count == 0) return;
        var slam = worm.Phase == SandwormPhase.TailSlam;
        var eye = _world.Camera.Position;
        var nearest = worm.SandBursts[0];
        foreach (var burst in worm.SandBursts)
        {
            _sand.Throw(burst, 22, SandwormConfig.TelegraphSpeedMax, SandwormConfig.RidgeRadius);
            if (!slam) _heave.Swell(_chunks, burst, SandwormConfig.RidgeRadius, SandwormConfig.EruptHeaveHeight, SandwormConfig.MoundSeconds);
            if (Vector3.DistanceSquared(burst, eye) < Vector3.DistanceSquared(nearest, eye)) nearest = burst;
        }
        if (slam) _heave.Raise(_chunks, nearest);
        Shake(slam ? SandwormConfig.LandShake : SandwormConfig.ThumpShake, nearest);
        _world.Sounds.PlayAt(slam ? SfxLibrary.WormSlamGroup : SfxLibrary.WormEruptGroup, nearest);
    }

    // Its head comes down after the last roar (its kind's death sound), then segment after segment falls in, each with a
    // burst of the sand that takes it
    private void Die(Sandworm worm, State state)
    {
        const float down = SandwormConfig.DeathFallStart + SandwormConfig.DeathFallShare;
        var (before, now) = (state.DeathProgress, worm.DeathProgress);
        state.DeathProgress = now;
        if (before < down && now >= down)
        {
            var ground = _sand.Ground(worm.Position.X, worm.Position.Z);
            _sand.Throw(ground, SandwormConfig.DiveChips, SandwormConfig.TelegraphSpeedMax, SandwormConfig.TelegraphRadiusMax);
            _heave.Raise(_chunks, ground);
            Shake(SandwormConfig.LandShake, ground);
            _world.Sounds.PlayAt(SfxLibrary.WormSlamGroup, ground);
        }
        for (var i = 0; i < worm.Chain.Count; i++)
        {
            if (SandwormPulse.Collapse(i, before) >= 0.5f || SandwormPulse.Collapse(i, now) < 0.5f) continue;
            _sand.Throw(worm.Chain[i], 16, SandwormConfig.TelegraphSpeedMax * 0.7f, Sandworm.SegmentHalfExtent(i) * 1.4f);
            if (i % 3 == 0) _world.Sounds.PlayAt(SfxLibrary.WormEruptGroup, worm.Chain[i], volume: 0.5f);
        }
    }

    // A glob landing is heard: the freshest pool of its kind has longer left than the freshest one had, which a snapshot
    // a little behind this side's clock never makes it by itself
    private void Splat(IReadOnlyList<QuicksandPool> pools, SandwormPoolKind kind, ref float freshest)
    {
        const float landed = 0.25f;
        var (left, at) = (0f, Vector3.Zero);
        for (var i = 0; i < pools.Count; i++)
            if (pools[i].Kind == kind && pools[i].Left > left) (left, at) = (pools[i].Left, pools[i].Center);
        if (left > freshest + landed) _world.Sounds.PlayAt(SfxLibrary.WormSplatGroup, at);
        freshest = left;
    }

    // Quicksand never lies quite still
    private void Simmer(float dt)
    {
        var pools = _world.Populations.Quicksand;
        Splat(pools, SandwormPoolKind.Quicksand, ref _freshSand);
        Splat(pools, SandwormPoolKind.Venom, ref _freshVenom);
        if (pools.Count == 0) return;
        var count = SandSpray.Whole(ref _poolChips, SandwormConfig.QuicksandChipsPerSecond, dt);
        for (var i = 0; i < pools.Count && count > 0; i++)
        {
            if (pools[i].Kind != SandwormPoolKind.Quicksand) continue;
            _sand.Throw(pools[i].Center, count, SandwormConfig.TelegraphSpeedMin * 0.6f, pools[i].Radius * pools[i].Strength);
        }
    }

    private static bool Passed(Sandworm worm, State state, float moment) => state.Seconds < moment && worm.PhaseSeconds >= moment;

    // Whether the next of a row of rumbles, one every so many seconds, is due
    private static bool Rumbles(State state, float every, float dt)
    {
        state.UntilRumble -= dt;
        if (state.UntilRumble > 0f) return false;
        state.UntilRumble = every;
        return true;
    }

    private void Shake(float strength, Vector3 at) => Shake(_world, strength, at);

    /// <summary>Shakes the camera, the less the farther it is from <paramref name="at"/>.</summary>
    internal static void Shake(World world, float strength, Vector3 at, float range = SandwormConfig.QuakeRangeBlocks) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, SandwormConfig.QuakeNearBlocks, range, Vector3.Distance(world.Camera.Position, at)));
}
