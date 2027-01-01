using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Lod;
using VoxelEngine.Settings;

namespace VoxelEngine.Rendering;

/// <summary>
/// The far shadow cascade's three maps and the schedule that makes its shadows glide. Drawing the whole far box costs far
/// too much for every frame, so the world samples two finished maps and blends from the older to the newer one
/// (<see cref="Blend"/>) while the third is drawn a share of the casters a frame (<see cref="Due"/>). When the blend has
/// arrived the third map is finished too, and the three change places. Each map is drawn for where the sun will stand when
/// the blend reaches it, so the shadows never lag the sun, and a changed far caster fades in with the map that first holds it.
/// <para>
/// A pose the maps cannot serve (no map yet, a teleport, a jump of the clock, the other key light) is drawn whole in one
/// frame. A box that merely trails the look turns over faster instead
/// (<see cref="LightingConfig.FarShadowHurrySeconds"/>).
/// </para>
/// GL-free but for <see cref="Create"/> and <see cref="Dispose"/>. Main thread only.
/// </summary>
internal sealed class FarShadowMaps
{
    /// <summary>Casters to draw into <paramref name="Map"/> this frame: those whose <see cref="TurnOf"/> lies from
    /// <paramref name="From"/> up to <paramref name="To"/>, posed for the lighting clock <paramref name="Time"/>.</summary>
    internal readonly record struct Share(ShadowCascade Map, double Time, float From, float To)
    {
        /// <summary>Whether the map is begun here, so it has to be cleared first.</summary>
        internal bool Begins => From <= 0f;

        /// <summary>Whether the casters standing at a world column belong to this share.</summary>
        internal bool Holds(float worldX, float worldZ)
        {
            var turn = TurnOf(worldX, worldZ);
            return turn >= From && (turn < To || To >= 1f);
        }
    }

    // One map with what it was drawn for: the eye its box was placed by, the key light and the lighting clock
    private sealed class FarMap
    {
        internal readonly ShadowCascade Cascade =
            new(LightingConfig.FarShadowRadiusBlocks, LightingConfig.FarShadowMapSize);

        internal Vector3 Eye, Light;
        internal double Time;
    }

    // The most of a cycle one frame may pass, so a hitch is not followed by a whole map in one frame
    private const float MaxStep = 0.5f;

    private readonly FarMap[] _maps = [new(), new(), new()];
    private readonly List<Share> _due = new(2);
    private int _older, _newer, _building = 1;
    private float _phase;
    private bool _valid, _moonLit;

    /// <summary>The map the blend comes from. It is the <see cref="Newer"/> one itself right after a map was drawn whole.</summary>
    internal ShadowCascade Older => _maps[_older].Cascade;

    /// <summary>The map the blend goes to.</summary>
    internal ShadowCascade Newer => _maps[_newer].Cascade;

    /// <summary>The newer map's share of the far shadows, 0 to 1.</summary>
    internal float Blend => _phase;

    /// <summary>What <see cref="ShadowPass"/> has to draw this frame, confirmed with <see cref="MarkDrawn"/>.</summary>
    internal IReadOnlyList<Share> Due => _due;

    /// <summary>How long one map takes at <paramref name="shadowQuality"/>; Low draws no far cascade, so only Medium and
    /// up ask.</summary>
    internal static float SecondsOf(int shadowQuality) => shadowQuality >= ShadowQualities.High
        ? LightingConfig.FarShadowSeconds
        : LightingConfig.FarShadowSecondsMedium;

    /// <summary>
    /// When in a map's drawing, 0 to 1, the casters of a world column take their turn. Whole finest far-LOD regions go at
    /// once, chunks and far terrain alike, so a volume that passes from one to the other meanwhile is never missed by both;
    /// the low-discrepancy steps spread the regions evenly over the frames from any direction.
    /// </summary>
    internal static double TurnOf(float worldX, float worldZ)
    {
        var side = LodRegion.Levels[0].RegionBlocks;
        var turn = Math.Floor(worldX / side) * 0.7548776662466927 + Math.Floor(worldZ / side) * 0.5698402909980532;
        return turn - Math.Floor(turn);
    }

    /// <summary>
    /// Moves the cycle on by <paramref name="dt"/> seconds and decides what is drawn this frame. <paramref name="time"/> is
    /// the lighting clock, <paramref name="seconds"/> how long a map takes (<see cref="SecondsOf"/>).
    /// </summary>
    internal void Update(Vector3 eye, Vector3 viewDir, double time, float dt, bool moonLit, float seconds)
    {
        // A share that was asked for and not drawn leaves a map with holes
        if (!_valid || _due.Count > 0 || moonLit != _moonLit || !Serves(eye, viewDir, LightAt(time, moonLit)))
        {
            DrawWhole(eye, viewDir, time, moonLit, seconds);
            return;
        }

        var ahead = _maps[_building].Cascade;
        if (ahead.LateralOffset(ahead.TargetOf(eye, viewDir)) > LightingConfig.FarShadowHurryFraction * ahead.RadiusBlocks)
            seconds = MathF.Min(seconds, LightingConfig.FarShadowHurrySeconds);

        var built = _phase;
        _phase += MathF.Min(dt / seconds, MaxStep);
        if (_phase < 1f)
        {
            if (_phase > built) AddShare(built, _phase);
            return;
        }

        AddShare(built, 1f);
        _phase -= 1f;
        _older = _newer;
        _newer = _building;
        BeginMap(eye, viewDir, time, seconds);
        if (_phase > 0f) AddShare(0f, _phase);
    }

    /// <summary>Confirms that everything <see cref="Due"/> was drawn.</summary>
    internal void MarkDrawn() => _due.Clear();

    /// <summary>Forgets the maps, so the next <see cref="Update"/> draws one whole (a frame without shadows, or a world
    /// torn down).</summary>
    internal void Invalidate()
    {
        _valid = false;
        _due.Clear();
    }

    /// <summary>Allocates the three maps (<see cref="ShadowCascade.Create"/>).</summary>
    internal void Create(GL gl)
    {
        foreach (var map in _maps) map.Cascade.Create(gl);
    }

    /// <summary>Deletes the three maps.</summary>
    internal void Dispose(GL gl)
    {
        foreach (var map in _maps) map.Cascade.Dispose(gl);
    }

    // One map for this very moment, which both ends of the blend show until the next one is there
    private void DrawWhole(Vector3 eye, Vector3 viewDir, double time, bool moonLit, float seconds)
    {
        _due.Clear();
        _moonLit = moonLit;
        _phase = 0f;
        _older = _newer;
        Place(_maps[_newer], eye, viewDir, time);
        _due.Add(new Share(Newer, time, 0f, 1f));
        _valid = true;
        BeginMap(eye, viewDir, time, seconds);
    }

    // Places the map no blend shows for the moment the blend will have reached it: what is left of this cycle and the next
    private void BeginMap(Vector3 eye, Vector3 viewDir, double time, float seconds)
    {
        _building = _older == _newer ? (_newer + 1) % _maps.Length : _maps.Length - _older - _newer;
        _maps[_building].Cascade.ContinueFrom(Newer);
        Place(_maps[_building], eye, viewDir, time + (2f - _phase) * seconds);
    }

    private void Place(FarMap map, Vector3 eye, Vector3 viewDir, double time)
    {
        map.Eye = eye;
        map.Time = time;
        map.Light = LightAt(time, _moonLit);
        map.Cascade.Update(eye, viewDir, map.Light);
    }

    private void AddShare(float from, float to)
    {
        var map = _maps[_building];
        _due.Add(new Share(map.Cascade, map.Time, from, to));
    }

    private bool Serves(Vector3 eye, Vector3 viewDir, Vector3 light) =>
        Serves(_maps[_older], eye, viewDir, light) && Serves(_maps[_newer], eye, viewDir, light);

    // Whether a map still holds for this frame: the light about where it was drawn from, the whole near box (whose fade
    // hands over to the far map) inside its unfaded core, and the eye within its depth margin
    private static bool Serves(FarMap map, Vector3 eye, Vector3 viewDir, Vector3 light)
    {
        var far = map.Cascade;
        // A turn of t radians moves the box edge, a radius out, by t radii
        var maxTurn = LightingConfig.FarShadowMaxTurnTexels * far.WorldTexel / far.RadiusBlocks;
        if (Vector3.Dot(map.Light, light) <= 0f || Vector3.Cross(map.Light, light).Length() > maxTurn) return false;

        var near = eye + viewDir * (LightingConfig.ShadowRadiusBlocks * ShadowCascade.ForwardFraction);
        if (far.LateralOffset(near) + LightingConfig.ShadowRadiusBlocks > LightingConfig.ShadowCoreShare * far.RadiusBlocks)
            return false;

        return MathF.Abs(Vector3.Dot(eye - map.Eye, map.Light)) <= LightingConfig.FarShadowDepthMarginFraction * far.RadiusBlocks;
    }

    // The key light at a moment near this one. The body that lights now is kept past the handover, where both are out
    private static Vector3 LightAt(double time, bool moonLit)
    {
        var sun = DayCycle.SunDirection(time);
        return moonLit ? -sun : sun;
    }
}
