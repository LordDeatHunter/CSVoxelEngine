using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of a pharaoh's fight, played from what its body itself reports (its marks, the moments of its clips, its
/// ward), so the authoritative world and a client's mirror show the same with no wire of its own: the sand it runs in, the
/// storm round its eye and the ward round its body, the light of the sun disc and the obelisks' beams
/// (<see cref="Beams"/>), the line of the spectral crook, the wisps of its curses, and what each blow does to the floor, the
/// camera and the ear. The obelisks, scarabs, the disc and the hook are parts of its rig (<see cref="PharaohProps"/>).
/// Never built on a headless server. Main thread only.
/// </summary>
internal sealed class PharaohEffects(World world, BlockDebrisSystem debris, ChunkManager chunks, SpriteParticleSystem sprites)
{
    private const string Puff = "sand_puff";
    private const string Streak = "sand_streak";
    private const string Mote = "sun_mote";
    private const string Flare = "sun_flare";
    private const string Wisp = "curse_wisp";

    private readonly FloorChips _floor = new(debris, chunks);
    private readonly ushort _curseItemId = Content.ContentRegistry.RequireItem("cursed_orb").Id;
    // The marks met at work, each with the seconds until its sound plays again
    private readonly Dictionary<(Pharaoh Body, int Mark), float> _atWork = [];
    private readonly List<(Pharaoh Body, int Mark)> _over = [];
    private readonly List<SpellBeam> _beams = [];
    private readonly List<SpellBeam> _spareBeams = [];
    private float _debt;
    private float _clock;

    private static float Roll => Random.Shared.NextSingle();

    /// <summary>The light standing in the hall this frame.</summary>
    internal IReadOnlyList<SpellBeam> Beams => _beams;

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye, float deltaTime)
    {
        _spareBeams.AddRange(_beams);
        _beams.Clear();
        _clock += deltaTime;
        _debt += deltaTime;
        // Particles go up in even steps, however fast the frames come
        var steps = Math.Min(3, (int)(_debt / JuiceConfig.PharaohStepSeconds));
        _debt = steps == 3 ? 0f : _debt - steps * JuiceConfig.PharaohStepSeconds;

        var mobs = world.Populations.CaveMobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not Pharaoh body) continue;
            while (body.TryTakeCue(out var cue)) Play(cue, body, eye);
            while (body.TryTakeStruck(out var mark)) Burst(mark, eye);
            if (Vector3.Distance(body.Position, eye) > JuiceConfig.PharaohShowRangeBlocks) continue;
            for (var m = 0; m < body.Marks.Count; m++) Show(body, body.Marks[m], eye, deltaTime, steps);
            foreach (var (mark, age) in body.Bursts) Fade(body, mark, age);
            for (var step = 0; step < steps; step++) Dress(body);
        }
        for (var step = 0; step < steps; step++) TrailCurses();
        Forget();
    }

    // --- What lasts ---

    private void Show(Pharaoh body, in PharaohMark mark, Vector3 eye, float deltaTime, int steps)
    {
        var begins = false;
        var sounds = false;
        if (mark.IsRunning)
        {
            var known = _atWork.TryGetValue((body, mark.Id), out var wait);
            begins = !known;
            sounds = (wait -= deltaTime) <= 0f;
            _atWork[(body, mark.Id)] = sounds ? SoundEvery(mark.Kind) : wait;
        }
        switch (mark.Kind)
        {
            case PharaohMarkKind.Landing:
                for (var step = 0; step < steps; step++) Swirl(mark.Origin, mark.Outer * (1.05f - 0.75f * mark.Lead01), 0.3f, 2);
                break;
            case PharaohMarkKind.Obelisk:
                if (begins) Erupt(mark, eye);
                else if (!mark.IsRunning && mark.Lead01 > 0.3f)
                    for (var step = 0; step < steps; step += 2) _floor.Throw(mark.Origin + Aside(mark.Outer * 0.8f), 1, 1.6f);
                break;
            case PharaohMarkKind.Beam:
                ShowBeam(body, mark, begins, steps);
                break;
            case PharaohMarkKind.Swarm:
                if (!mark.IsRunning && steps > 0) _floor.Throw(mark.Origin + Aside(mark.Outer * 0.6f), 1, 1.8f);
                if (sounds) world.Sounds.PlayAt(SfxLibrary.ScarabSwarmGroup, mark.Origin);
                if (mark.IsRunning && steps > 0)
                    sprites.Puff(Puff, mark.Origin + Aside(mark.Outer * 0.8f) + new Vector3(0f, 0.15f, 0f), 1, 0.3f, size: 0.35f,
                        opacity: 0.7f);
                break;
            case PharaohMarkKind.Storm:
                Blow(mark, eye, steps);
                if (sounds) world.Sounds.PlayAt(SfxLibrary.SandStormGroup, mark.Origin + new Vector3(0f, 2f, 0f));
                break;
            case PharaohMarkKind.Judgment:
                Gather(body, mark, steps);
                break;
        }
    }

    private static float SoundEvery(PharaohMarkKind kind) => kind switch
    {
        PharaohMarkKind.Swarm => 1.15f,
        PharaohMarkKind.Storm => 1.9f,
        _ => float.MaxValue,
    };

    // Grains running round a point just over the floor
    private void Swirl(Vector3 center, float radius, float up, int count)
    {
        for (var n = 0; n < count; n++)
        {
            var angle = Roll * MathF.Tau;
            var (sin, cos) = MathF.SinCos(angle);
            var at = center + new Vector3(cos * radius, up * Roll + 0.1f, sin * radius);
            sprites.Throw(Puff, at, new Vector3(-sin, 0.15f, cos) * 3.2f, size: 0.45f + 0.35f * Roll);
        }
    }

    private void Erupt(in PharaohMark mark, Vector3 eye)
    {
        _floor.Throw(mark.Origin, 26, 5f);
        for (var n = 0; n < 7; n++) sprites.Puff(Puff, mark.Origin + Aside(1f) + new Vector3(0f, 0.4f, 0f), 1, 0.6f);
        Shake(JuiceConfig.PharaohBlowShake, mark.Origin, eye);
        world.Sounds.PlayAt(SfxLibrary.ObeliskRiseGroup, mark.Origin);
    }

    // A thread of light while it warns, then as wide as the floor it burns
    private void ShowBeam(Pharaoh body, in PharaohMark mark, bool begins, int steps)
    {
        var direction = PharaohMark.DirectionOf(mark.BeamYaw);
        var up = new Vector3(0f, JuiceConfig.PharaohBeamHeight, 0f);
        var length = PharaohGround.BeamLength(body.Marks, mark);
        var from = mark.Origin + up + direction * PharaohMovesConfig.ObeliskHalfWidth;
        var to = mark.Origin + up + direction * length;
        if (mark.IsRunning) AddBeam(from, to, JuiceConfig.PharaohSunColor, 0.95f * MathF.Min(1f, mark.Left * 4f), JuiceConfig.PharaohBeamWidth);
        else AddBeam(from, to, JuiceConfig.PharaohSunColor, 0.1f + 0.25f * mark.Lead01, 0.35f);
        if (begins) world.Sounds.PlayAt(SfxLibrary.SunBeamGroup, (from + to) * 0.5f);
        if (!mark.IsRunning) return;
        for (var step = 0; step < steps; step++)
            if (Roll < 0.5f) sprites.Puff(Mote, Vector3.Lerp(from, to, Roll) - up * 0.5f, 1, 0.5f);
    }

    // Everywhere but in the eye the air is full of sand that goes round it, the more the longer it has blown up
    private void Blow(in PharaohMark mark, Vector3 eye, int steps)
    {
        var force = mark.IsRunning ? MathF.Min(1f, mark.Left) : mark.Lead01 * 0.45f;
        for (var n = 0; n < steps * JuiceConfig.PharaohStormStreaks; n++)
        {
            if (Roll > force) continue;
            var (sin, cos) = MathF.SinCos(Roll * MathF.Tau);
            var out01 = Roll;
            var radius = mark.Inner + 0.9f + out01 * JuiceConfig.PharaohStormWidth;
            var at = mark.Origin + new Vector3(cos * radius, 0.2f + Roll * (2.2f + 3.6f * out01), sin * radius);
            var way = new Vector3(-sin, 0.05f, cos) * (10f + 6f * Roll);
            // Banks of dust behind, the grains driven past before them
            if (n % 3 == 0) sprites.Throw(Puff, at, way * 0.5f, size: 2.6f + 2.4f * Roll, opacity: 0.5f);
            else sprites.Throw(Streak, at, way, size: 1.3f + 1.1f * Roll, opacity: 0.7f + 0.3f * Roll);
        }
        // The edge of the calm, low on the floor
        if (steps > 0) Swirl(mark.Origin, mark.Inner + 0.2f, 0.4f, 2);
        if (mark.IsRunning && steps > 0) Shake(JuiceConfig.PharaohStormShake, eye, eye);
    }

    // The disc draws light in from all over the ceiling, and thin rays feel their way down
    private void Gather(Pharaoh body, in PharaohMark mark, int steps)
    {
        var key = (body, mark.Id);
        if (mark.Left <= JuiceConfig.PharaohSunChargeSeconds && _atWork.TryAdd(key, float.MaxValue))
            world.Sounds.PlayAt(SfxLibrary.SunChargeGroup, mark.Sun);
        for (var step = 0; step < steps; step++)
            if (Roll < 0.35f + 0.65f * mark.Lead01)
                sprites.Draw(Mote, new SpiralPath(mark.Sun, 3.5f + 3f * Roll, 0.3f, Roll - 0.7f, 0f, Roll * MathF.Tau, 0.4f));
        SunRays(mark, 0.05f + 0.3f * mark.Lead01 * mark.Lead01, 0.6f);
    }

    private void SunRays(in PharaohMark mark, float strength, float width)
    {
        for (var ray = 0; ray < JuiceConfig.PharaohSunRays; ray++)
        {
            var (sin, cos) = MathF.SinCos(ray * MathF.Tau / JuiceConfig.PharaohSunRays + _clock * 0.35f);
            var reach = ray % 2 == 0 ? 7.5f : 4.5f;
            AddBeam(mark.Sun, mark.Origin + new Vector3(cos * reach, 0.05f, sin * reach), JuiceConfig.PharaohSunColor, strength, width);
        }
    }

    // What a struck mark still shows a moment later: the crook's line hauled in, the sun's glare
    private void Fade(Pharaoh body, in PharaohMark mark, float age)
    {
        if (mark.Kind == PharaohMarkKind.Crook)
        {
            var hook = PharaohProps.HookAt(mark, age);
            AddBeam(body.CrookPoint, hook, JuiceConfig.PharaohCurseColor, 0.8f * (1f - age / PharaohProps.BurstSeconds), 0.8f);
        }
        else if (mark.Kind == PharaohMarkKind.Judgment)
            SunRays(mark, 1f - age / PharaohProps.BurstSeconds, 1.5f);
    }

    private void AddBeam(Vector3 from, Vector3 to, Vector3 color, float strength, float width)
    {
        SpellBeam beam;
        if (_spareBeams.Count > 0)
        {
            beam = _spareBeams[^1];
            _spareBeams.RemoveAt(_spareBeams.Count - 1);
        }
        else beam = new SpellBeam { Held = true, Glow = 0.7f };
        (beam.From, beam.To, beam.ColorSrgb, beam.Strength, beam.Width) = (from, to, color, MathUtils.Clamp01(strength), width);
        _beams.Add(beam);
    }

    // The sand on its own body: what it is made of while it runs, and the ward that turns round it
    private void Dress(Pharaoh body)
    {
        if (body.IsSand)
        {
            sprites.Puff(Puff, body.Feet + new Vector3(0f, 0.4f, 0f), 6, 1.6f);
            sprites.Puff(Streak, body.Feet + new Vector3(0f, 0.7f, 0f), 1, 1.2f);
            _floor.Throw(body.Feet, 1, 1.6f);
        }
        if (!body.Warded) return;
        var turn = _clock * 5f;
        for (var n = 0; n < 3; n++)
        {
            var (sin, cos) = MathF.SinCos(turn + n * MathF.Tau / 3f + Roll * 0.4f);
            var up = Roll * body.BodyHalfHeight * 2.1f;
            sprites.Throw(n == 0 ? Streak : Puff, body.Feet + new Vector3(cos * 1.45f, up, sin * 1.45f), new Vector3(-sin, 0.12f, cos) * 5.5f,
                size: n == 0 ? 0.8f : 0.7f + 0.4f * Roll, opacity: 0.85f);
        }
    }

    private void TrailCurses()
    {
        var flying = world.Projectiles;
        for (var i = 0; i < flying.Count; i++)
            if (flying[i].ItemId == _curseItemId && Roll < 0.6f) sprites.Puff(Wisp, flying[i].Position, 1, 0.35f);
    }

    // --- The moments ---

    private void Burst(in PharaohMark mark, Vector3 eye)
    {
        var at = mark.Center;
        switch (mark.Kind)
        {
            case PharaohMarkKind.Cut:
                _floor.Throw(at, 5, 2.6f);
                Shake(JuiceConfig.PharaohCutShake, at, eye);
                return;
            case PharaohMarkKind.Cleave:
                for (var along = 1f; along < mark.Outer; along += 1.1f)
                {
                    _floor.Throw(mark.Origin + mark.Forward * along, 6, 3.4f);
                    sprites.Puff(Puff, mark.Origin + mark.Forward * along + new Vector3(0f, 0.3f, 0f), 1, 0.7f);
                }
                Shake(JuiceConfig.PharaohBlowShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.GardenSlamGroup, at, volume: 0.7f);
                return;
            case PharaohMarkKind.Spin or PharaohMarkKind.Landing:
                _floor.Throw(at, 18, 4.4f);
                for (var n = 0; n < 12; n++)
                {
                    var (sin, cos) = MathF.SinCos(n * MathF.Tau / 12f);
                    sprites.Throw(Puff, at + new Vector3(cos, 0.25f, sin), new Vector3(cos, 0.1f, sin) * mark.Outer * 1.7f);
                }
                Shake(JuiceConfig.PharaohBlowShake, at, eye);
                if (mark.Kind == PharaohMarkKind.Landing) world.Sounds.PlayAt(SfxLibrary.GardenSlamGroup, at, volume: 0.7f);
                return;
            case PharaohMarkKind.Crook:
                for (var along = 1f; along < mark.Outer; along += 0.8f)
                    sprites.Puff(Wisp, mark.Origin + mark.Forward * along + new Vector3(0f, 0.8f, 0f), 1, 0.8f);
                return;
            case PharaohMarkKind.Swarm:
                debris.Spark(at + new Vector3(0f, 0.2f, 0f), JuiceConfig.PharaohShellColor, mark.Outer, 16, 3.5f, 0.1f);
                sprites.Puff(Puff, at + new Vector3(0f, 0.3f, 0f), 6, 1.8f, size: 0.7f);
                return;
            case PharaohMarkKind.Judgment:
                sprites.Puff(Flare, mark.Sun - new Vector3(0f, 0.4f, 0f), 1, 0f, size: 2.2f);
                for (var n = 0; n < 16; n++)
                    sprites.Puff(Mote, mark.Origin + Aside(9f) + new Vector3(0f, 0.3f, 0f), 1, 0.6f);
                Shake(JuiceConfig.PharaohFlareShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.SunFlareGroup, at + new Vector3(0f, 2f, 0f));
                return;
        }
    }

    private void Play(PharaohCue cue, Pharaoh body, Vector3 eye)
    {
        var at = body.Position;
        switch (cue)
        {
            case PharaohCue.Swing:
                world.Sounds.PlayAt(SfxLibrary.KhopeshSweepGroup, at);
                return;
            case PharaohCue.Summon:
                sprites.Puff(Wisp, body.CrookPoint + new Vector3(0f, 1f, 0f), 14, 1.6f);
                world.Sounds.PlayAt(SfxLibrary.CurseCastGroup, at);
                Shake(JuiceConfig.PharaohCutShake, at, eye);
                return;
            case PharaohCue.Release when body.CurrentMove == PharaohMove.Throw:
                world.Sounds.PlayAt(SfxLibrary.KhopeshThrowGroup, at);
                return;
            case PharaohCue.Release:
                sprites.Puff(Wisp, body.CrookPoint, 10, 0.9f);
                world.Sounds.PlayAt(SfxLibrary.CurseCastGroup, at);
                return;
            case PharaohCue.Dissolve:
                sprites.Puff(Puff, at, 22, 2.2f);
                world.Sounds.PlayAt(SfxLibrary.SandDissolveGroup, body.Feet);
                return;
            case PharaohCue.Form:
                sprites.Puff(Puff, body.Feet + new Vector3(0f, 0.6f, 0f), 16, 1.8f);
                world.Sounds.PlayAt(SfxLibrary.SandFormGroup, body.Feet);
                return;
            case PharaohCue.Cast:
                world.Sounds.PlayAt(SfxLibrary.CrookCastGroup, at);
                return;
            case PharaohCue.Strike:
                _floor.Throw(body.Feet + body.Heading, 14, 3.6f);
                Shake(JuiceConfig.PharaohCutShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.StoneGroup, body.Feet);
                return;
            case PharaohCue.Storm:
                sprites.Puff(Puff, at, 20, 3f, size: 1.4f);
                world.Sounds.PlayAt(SfxLibrary.SandStormGroup, at);
                return;
            case PharaohCue.Ward:
                Swirl(body.Feet, 1.5f, 2.2f, 24);
                world.Sounds.PlayAt(SfxLibrary.SandWardGroup, at);
                return;
            case PharaohCue.Crack:
                debris.Spark(body.EyePoint + body.Heading * 0.3f, JuiceConfig.PharaohSunColor, 0.25f, 12, 4f, 0.1f);
                world.Sounds.PlayAt(SfxLibrary.MaskCrackGroup, body.EyePoint);
                return;
            case PharaohCue.Scream:
                for (var n = 0; n < 20; n++)
                {
                    var (sin, cos) = MathF.SinCos(n * MathF.Tau / 20f);
                    sprites.Throw(Puff, body.Feet + new Vector3(cos, 0.3f, sin), new Vector3(cos, 0.08f, sin) * 7f);
                }
                Shake(JuiceConfig.PharaohFlareShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.PharaohScreamGroup, body.EyePoint);
                return;
        }
    }

    // --- Helpers ---

    // The marks that are no longer live, and whatever body is gone with its own
    private void Forget()
    {
        _over.Clear();
        foreach (var key in _atWork.Keys)
        {
            var live = false;
            foreach (var mark in key.Body.Marks) live |= mark.Id == key.Mark;
            if (!live) _over.Add(key);
        }
        foreach (var key in _over) _atWork.Remove(key);
    }

    private static Vector3 Aside(float reach) => new((Roll * 2f - 1f) * reach, 0f, (Roll * 2f - 1f) * reach);

    private void Shake(float strength, Vector3 at, Vector3 eye) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, JuiceConfig.GardenShakeNearBlocks,
            JuiceConfig.GardenShakeRangeBlocks, Vector3.Distance(at, eye)));
}
