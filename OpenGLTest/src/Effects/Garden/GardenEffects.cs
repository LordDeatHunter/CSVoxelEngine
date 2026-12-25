using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.UI.Garden;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// What a side with a screen shows and sounds of the Lost Gardens: the gates and vines that move
/// (<see cref="GardenGateShow"/>), the leaves, glints and warm light they give off, and the small keys floating in their
/// rooms. Fed by the authoritative side's <see cref="GardenShow"/>s (singleplayer's own manager, or the server's message)
/// and by the progress every side holds. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class GardenEffects(Camera camera, ChunkManager chunks, GardenManager gardens, WorldSounds sounds,
    FireParticleSystem fire, LeafParticleSystem leaves, Func<int> selfId)
{
    // Farther than this a gate just opens
    private const float SightBlocks = 72f;
    private const float KeySightBlocks = 48f;
    private const float KeyAppearSeconds = 0.6f;
    private const float KeyTakenSeconds = 0.35f;
    private const float KeyBob = 0.07f;
    private const float StairGlowSeconds = 5f;
    private const float BloomGlowSeconds = 1.8f;
    private const int LeavesPerCell = 5;

    private static readonly (byte R, byte G, byte B) WarmGlint = (255, 196, 110);
    private static readonly Vector3 WarmLight = ColorSpace.SrgbToLinear(new Vector3(1f, 0.72f, 0.36f));
    // The brown the shed leaves are drawn in, over their own green
    private static readonly Vector3 DryLeaf = new(1f, 0.55f, 0.28f);

    private readonly List<GardenGateShow> _shows = [];
    private readonly List<GardenKeyView> _keys = [];
    private readonly Dictionary<((int, int, int) Garden, int Room), float> _keyAges = [];
    private readonly List<(Vector3 At, (int, int, int) Garden, int Room, float Age)> _taken = [];
    private readonly List<(Vector3 At, float Seconds, float Strength, float Age)> _glows = [];
    // Keys that rose from a pool in a room that gives none: they dissolve again
    private readonly List<(Vector3 At, float Age)> _risen = [];
    private float _time;

    /// <summary>The gates and vines moving this frame.</summary>
    internal IReadOnlyList<GardenGateShow> Shows => _shows;

    /// <summary>The keys floating in sight.</summary>
    internal IReadOnlyList<GardenKeyView> Keys => _keys;

    /// <summary>The HUD strip of a player inside a garden that is not conquered.</summary>
    internal GardenStrip Strip { get; } = new();

    /// <summary>Plays <paramref name="show"/> from its start.</summary>
    internal void Play(GardenShow show)
    {
        if (gardens.Find(show.Garden) is not { } record) return;
        var layout = record.Site.Layout;
        if ((uint)show.Index >= (uint)(show.IsOfDoorway ? layout.Links.Count : layout.Spaces.Count)) return;
        switch (show.Kind)
        {
            case GardenShowKind.KeyTaken:
                TakeKey(record, layout.Spaces[show.Index], show.Player == selfId());
                break;
            case GardenShowKind.RoomFinished:
                FinishRoom(record, layout.Spaces[show.Index]);
                break;
            default:
                Move(record.Site, layout.Links[show.Index], show.Kind switch
                {
                    GardenShowKind.GateOpening => GardenShowMode.Opening,
                    GardenShowKind.GateRattle => GardenShowMode.Rattling,
                    GardenShowKind.VinesRising => GardenShowMode.Growing,
                    _ => GardenShowMode.Falling,
                });
                break;
        }
    }

    /// <summary>Shows this side's player the scene of the finished <paramref name="floor"/>, or cuts back from it.</summary>
    internal void ShowScene((int CellX, int CellZ, int Set) garden, int floor, bool playing)
    {
        if (!playing) camera.Scene.Stop();
        else if (gardens.Find(garden) is { } record) camera.Scene.Play(GardenSceneShot.Of(record.Site, floor, chunks));
    }

    /// <summary>A short warm light at a point: something petrified broke open.</summary>
    internal void Glow(Vector3 at) => _glows.Add((at, BloomGlowSeconds, 0.55f, 0f));

    internal void Update(float deltaTime)
    {
        _time += deltaTime;
        for (var i = _shows.Count - 1; i >= 0; i--)
        {
            var show = _shows[i];
            var before = show.Time;
            var goesOn = show.Update(deltaTime);
            Accompany(show, before);
            if (!goesOn) _shows.RemoveAt(i);
        }
        for (var i = _glows.Count - 1; i >= 0; i--)
        {
            var glow = _glows[i];
            glow.Age += deltaTime;
            if (glow.Age >= glow.Seconds) _glows.RemoveAt(i);
            else _glows[i] = glow;
        }
        FindKeys(deltaTime);
        Strip.Update(deltaTime, Read());
    }

    private GardenReadout? Read()
    {
        var (x, y, z) = camera.Position.BlockCell();
        if (gardens.FindIndoors(camera.Position) is not { Conquered: false } record) return null;
        // In a doorway the floor stays what it was
        var floor = record.Site.SpaceAt(x, y, z)?.Floor ?? Math.Max(1, Strip.Shown.Floor);
        var (finished, total) = record.Progress.RoomsOn(floor);
        return new GardenReadout(floor, record.Progress.KeysOn(floor), finished, total);
    }

    /// <summary>Adds the warm lights of opened gates and floating keys to the world's point lights.</summary>
    internal void AppendLights(List<FireLight> lights)
    {
        foreach (var (at, seconds, strength, age) in _glows)
        {
            if (age < 0f) continue;
            // Up quickly, then a long way down
            var share = MathUtils.Clamp01(age / 0.5f) * MathUtils.Clamp01((seconds - age) / (seconds * 0.6f));
            lights.Add(new FireLight(at - FrameLighting.FireLightOffset, WarmLight, strength * share));
        }
        foreach (var key in _keys)
            lights.Add(new FireLight(key.Position - FrameLighting.FireLightOffset, WarmLight, 0.3f * key.Scale));
    }

    private void Move(GardenSite site, GardenLink link, GardenShowMode mode)
    {
        var vines = mode is GardenShowMode.Growing or GardenShowMode.Falling;
        var running = _shows.FindIndex(s => s.Garden == site.Key && s.Link.Index == link.Index
                                            && (s.Mode is GardenShowMode.Growing or GardenShowMode.Falling) == vines);
        if (running >= 0)
        {
            // A gate that already opens has nothing left to rattle
            if (_shows[running].Mode == GardenShowMode.Opening) return;
            _shows[running].Release();
            _shows.RemoveAt(running);
        }

        var (u, v) = link.ColumnAt(0, 0);
        var (x, z) = site.ToWorld(u, v);
        var middle = new Vector3(x + 0.5f, link.FloorY + 2.5f, z + 0.5f);
        if (Vector3.Distance(camera.RenderEye, middle) > SightBlocks || chunks.ChunkAt(x, link.FloorY + 2, z) == null) return;
        _shows.Add(new GardenGateShow(chunks, site, link, mode));
        sounds.PlayAt(SoundOf(link.Kind, mode), middle);
    }

    private static string SoundOf(GardenGateKind kind, GardenShowMode mode) => mode switch
    {
        GardenShowMode.Rattling => SfxLibrary.GardenRattleGroup,
        GardenShowMode.Growing or GardenShowMode.Falling => SfxLibrary.GardenVinesGroup,
        _ => kind switch
        {
            GardenGateKind.Key => SfxLibrary.GardenUnlockGroup,
            GardenGateKind.Fight => SfxLibrary.GardenVinesGroup,
            _ => SfxLibrary.GardenBloomGroup,
        },
    };

    // The leaves, glints, light and later sounds of a show, each as its moment passes
    private void Accompany(GardenGateShow show, float before)
    {
        if (show.Mode is GardenShowMode.Rattling or GardenShowMode.Growing) return;
        bool Passed(float moment) => before <= moment && show.Time > moment;

        foreach (var cell in show.Cells)
        {
            if (!Passed(show.RingStart(cell.Ring) + GardenPlayConfig.GateCellSeconds * 0.4f)) continue;
            leaves.Shed(new Vector3(cell.X, cell.Y, cell.Z), new LeafLook(LeafTileOf(show), DryLeaf, false), LeavesPerCell);
        }
        if (show.Mode != GardenShowMode.Opening) return;

        if (Passed(GardenPlayConfig.GateHeartSeconds)) sounds.PlayAt(SfxLibrary.GardenRustleGroup, show.Middle);
        if (Passed(GardenPlayConfig.GateHeartSeconds * 0.6f))
        {
            fire.Glints(show.Middle + show.Outward * 0.4f, WarmGlint, 5, 1.4f, 0.12f);
            _glows.Add((show.Middle + show.Outward * 0.7f, BloomGlowSeconds, 0.55f, 0f));
        }
        if (!Passed(GardenPlayConfig.GateHeartSeconds + GardenPlayConfig.GateRingSeconds)) return;
        sounds.PlayAt(SfxLibrary.GardenChordGroup, show.Middle);
        fire.Glints(show.Middle, WarmGlint, 7, 2.6f, 0.1f);
        // The way down lights up behind a floor's last gate
        if (show.Kind is not (GardenGateKind.Symbol or GardenGateKind.Boss)) return;
        _glows.Add((show.Middle - show.Outward * 2.2f, StairGlowSeconds, 1.3f, 0f));
        fire.Glints(show.Middle - show.Outward * 1.5f, WarmGlint, 10, 2.2f, 0.2f);
    }

    private static ushort LeafTileOf(GardenGateShow show) => BlockType.ById[show.Cells[0].Block]!.FaceTiles[4];

    private void TakeKey(GardenRecord record, GardenSpace room, bool own)
    {
        var at = GardenKeys.SpotOf(record.Site, room);
        _taken.Add((at, record.Key, room.Index, 0f));
        if (Vector3.Distance(camera.RenderEye, at) > KeySightBlocks) return;
        sounds.PlayAt(SfxLibrary.GardenKeyGroup, at);
        fire.Glints(at, WarmGlint, 6, 0.7f, 0.05f);
        if (own) Strip.FlyKey(at);
    }

    private void FinishRoom(GardenRecord record, GardenSpace room)
    {
        var at = GardenKeys.SpotOf(record.Site, room);
        if (Vector3.Distance(camera.RenderEye, at) > KeySightBlocks) return;
        sounds.PlayAt(SfxLibrary.GardenChordGroup, at, volume: 0.6f);
        fire.Glints(at, WarmGlint, 8, 2f, 0.09f);
        if (!room.GivesKey && GardenKeys.RisesFrom(record.Site, room) != null) _risen.Add((at, 0f));
    }

    // How far under its place a key of this age still is, on its way up out of a pool
    private static float StillToRise(float age) =>
        GardenPlayConfig.KeyRiseBlocks * (1f - MathUtils.EaseOutCubic(age / GardenPlayConfig.KeyRiseSeconds));

    // The restored keys no gate waits for: up out of the pool like any other, a moment there, and away in warm stars
    private void ShowRisen(float deltaTime)
    {
        const float leaves = GardenPlayConfig.KeyRiseSeconds + GardenPlayConfig.KeyLingerSeconds;
        for (var i = _risen.Count - 1; i >= 0; i--)
        {
            var (at, before) = _risen[i];
            var age = before + deltaTime;
            if (before < leaves && age >= leaves) fire.Glints(at, WarmGlint, 10, 0.8f, 0.05f);
            if (age >= leaves + GardenPlayConfig.KeyDissolveSeconds)
            {
                _risen.RemoveAt(i);
                continue;
            }
            _risen[i] = (at, age);
            var scale = MathUtils.EaseOutBack(age / KeyAppearSeconds) * (1f - MathUtils.EaseInCubic((age - leaves) / GardenPlayConfig.KeyDissolveSeconds));
            _keys.Add(new GardenKeyView(at - Vector3.UnitY * StillToRise(age), _time * 1.3f, scale));
        }
    }

    // The keys waiting in sight, each risen where it appeared, and those just taken shrinking away
    private void FindKeys(float deltaTime)
    {
        _keys.Clear();
        ShowRisen(deltaTime);
        for (var i = _taken.Count - 1; i >= 0; i--)
        {
            var taken = _taken[i];
            taken.Age += deltaTime;
            _taken[i] = taken;
            var left = 1f - taken.Age / KeyTakenSeconds;
            if (left > 0f) _keys.Add(new GardenKeyView(taken.At + Vector3.UnitY * (0.5f * (1f - left)), _time * 9f, left));
            // Kept until this side's progress knows of it too, so the key never shows again in between
            else if (gardens.Find(taken.Garden)?.Progress.IsKeyWaiting(taken.Room) != true) _taken.RemoveAt(i);
        }

        foreach (var record in gardens.Records)
        {
            if (record.Conquered) continue;
            foreach (var room in record.Site.Layout.Spaces)
            {
                if (!room.GivesKey) continue;
                var id = (record.Key, room.Index);
                if (!record.Progress.IsKeyWaiting(room.Index) || _taken.Exists(t => t.Garden == record.Key && t.Room == room.Index))
                {
                    _keyAges.Remove(id);
                    continue;
                }
                var age = _keyAges[id] = _keyAges.GetValueOrDefault(id) + deltaTime;
                var at = GardenKeys.SpotOf(record.Site, room);
                if (Vector3.Distance(camera.RenderEye, at) > KeySightBlocks) continue;
                at.Y += MathF.Sin(_time * 2.1f) * KeyBob;
                if (GardenKeys.RisesFrom(record.Site, room) != null) at.Y -= StillToRise(age);
                _keys.Add(new GardenKeyView(at, _time * 1.3f, MathUtils.EaseOutBack(age / KeyAppearSeconds)));
            }
        }
    }
}
