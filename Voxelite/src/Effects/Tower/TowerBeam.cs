using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Effects.Tower;

/// <summary>
/// The light of a tower's end as quads facing the camera (GL-free), a pure function of the show's clock, so every client
/// sees the same: motes flying in to the altar while it gathers its light, the flare growing there, the beam from the altar
/// to the dome and, once that is open over it, on into the sky, and the flare where it strikes. Drawn by
/// <see cref="TowerBeamRenderer"/>; a quad's texture layer is its kind.
/// </summary>
internal static class TowerBeam
{
    internal const ushort KindBeam = 0;
    internal const ushort KindFlare = 1;
    // A mote's three frames: a dot, a plus, a ring
    internal const ushort KindMote = 2;

    /// <summary>The most quads one tower shows: its motes, two flares and the beam's two lengths.</summary>
    internal const int MaxQuads = TowerSceneConfig.MoteCount + 4;

    // How long the beam takes to swell to its width as it fires, and how much wider than that it bursts out
    private const float BurstSeconds = 0.3f;
    private const float BurstScale = 0.7f;

    /// <summary>How strong the beam is, 0..1: 0 until it fires and once it is spent.</summary>
    internal static float Strength(float seconds)
    {
        if (seconds < TowerSceneConfig.FireSeconds) return 0f;
        return 1f - MathUtils.SmoothStep(TowerSceneConfig.BeamFadeFromSeconds, TowerSceneConfig.DissolveToSeconds, seconds);
    }

    /// <summary>How much light the altar has gathered, 0..1; it goes out with the beam.</summary>
    internal static float Gathered(float seconds)
    {
        var share = MathUtils.Clamp01(seconds / TowerSceneConfig.FireSeconds);
        return seconds < TowerSceneConfig.FireSeconds ? share * share : Strength(seconds);
    }

    /// <summary>How bright the hit on the dome is, 0..1: a burst that settles, and goes as the dome opens there.</summary>
    internal static float HitLight(float seconds)
    {
        var since = seconds - TowerSceneConfig.HitSeconds;
        if (since < 0f) return 0f;
        var opened = MathUtils.SmoothStep(TowerSceneConfig.DissolveFromSeconds, TowerSceneConfig.DissolveFromSeconds + 0.8f, seconds);
        return (0.7f + 0.3f * MathF.Exp(-4f * since)) * (1f - opened);
    }

    /// <summary>How far over the hit the beam goes on into the sky, in blocks: 0 while the dome is shut.</summary>
    internal static float SkyLength(float seconds) => Math.Clamp(
        (seconds - TowerSceneConfig.DissolveFromSeconds) * TowerSceneConfig.BeamSkySpeed, 0f, TowerSceneConfig.BeamSkyBlocks);

    /// <summary>Adds the quads of the tower <paramref name="dome"/> at <paramref name="seconds"/> as seen from
    /// <paramref name="camera"/>.</summary>
    internal static void Build(TowerDomeShape dome, float seconds, Vector3 camera, List<Vertex> into)
    {
        for (var i = 0; i < TowerSceneConfig.MoteCount; i++) AddMote(dome, i, seconds, camera, into);

        var gathered = Gathered(seconds);
        // The altar's light throbs faster and faster as it fills
        var throb = 1f + 0.12f * MathF.Sin(seconds * seconds * 7f);
        AddFlare(dome.Altar + Vector3.UnitY * 0.5f, TowerSceneConfig.AltarFlareRadiusBlocks * (0.25f + 0.75f * gathered) * throb,
            gathered, KindFlare, camera, into);

        var strength = Strength(seconds);
        if (strength <= 0f) return;
        var since = seconds - TowerSceneConfig.FireSeconds;
        var burst = 1f + BurstScale * MathF.Max(0f, 1f - since / BurstSeconds);
        var half = TowerSceneConfig.BeamHalfWidthBlocks * strength * burst * (1f + 0.06f * MathF.Sin(seconds * 31f));
        var risen = MathUtils.Clamp01(since / (TowerSceneConfig.HitSeconds - TowerSceneConfig.FireSeconds));
        var top = Vector3.Lerp(dome.Altar, dome.Hit, risen);
        AddBeam(dome.Altar, top, 0f, half, 1f, 1f, camera, into);
        var sky = SkyLength(seconds);
        if (sky > 0f)
            AddBeam(dome.Hit, dome.Hit + Vector3.UnitY * sky, dome.Hit.Y - dome.Altar.Y, half, 1f, 0f, camera, into);
        AddFlare(dome.Hit - Vector3.UnitY * 0.8f, TowerSceneConfig.HitFlareRadiusBlocks * burst, HitLight(seconds), KindFlare,
            camera, into);
    }

    /// <summary>Where mote <paramref name="index"/> is and how far on its way (0..1), or null while it is not under way.</summary>
    internal static (Vector3 At, float Along)? MoteAt(TowerDomeShape dome, int index, float seconds)
    {
        const float lastStart = TowerSceneConfig.FireSeconds - TowerSceneConfig.MoteFlightSeconds;
        var along = (seconds - lastStart * index / TowerSceneConfig.MoteCount) / TowerSceneConfig.MoteFlightSeconds;
        if (along is < 0f or >= 1f) return null;
        // Slow at first, then drawn in ever faster, bent round the altar and over the parapet
        var pull = along * along;
        var bearing = MathF.Tau * Hash(index, 1f) + 1.3f * pull;
        var distance = MathUtils.Lerp(TowerSceneConfig.MoteNearBlocks, TowerSceneConfig.MoteFarBlocks, Hash(index, 2f)) * (1f - pull);
        var height = (28f * Hash(index, 3f) - 12f) * (1f - pull) + 9f * MathF.Sin(MathF.PI * pull);
        var (sin, cos) = MathF.SinCos(bearing);
        return (dome.Altar + new Vector3(cos * distance, 0.5f + height, sin * distance), along);
    }

    private static void AddMote(TowerDomeShape dome, int index, float seconds, Vector3 camera, List<Vertex> into)
    {
        if (MoteAt(dome, index, seconds) is not { } mote) return;
        // A ring, a plus and a dot in turn as it comes in
        var frame = (int)(mote.Along * 6f) % 3;
        var alpha = MathUtils.Clamp01(mote.Along * 5f) * 0.75f;
        AddFlare(mote.At, TowerSceneConfig.MoteRadiusBlocks * (0.7f + 0.6f * Hash(index, 4f)), alpha,
            (ushort)(KindMote + 2 - frame), camera, into);
    }

    private static void AddBeam(Vector3 from, Vector3 to, float along, float half, float alphaFrom, float alphaTo, Vector3 camera,
        List<Vertex> into)
    {
        var length = to.Y - from.Y;
        if (length <= 0.01f) return;
        // The beam stands upright, so it turns to the camera about the vertical alone
        var side = Vector3.Cross(Vector3.UnitY, camera - from).NormalizeSafeOr(Vector3.UnitX, 1e-6f) * half;
        var (low, high) = (Color(alphaFrom), Color(alphaTo));
        into.Add(new Vertex(from - side, low, new Vector2(along, 0f), KindBeam));
        into.Add(new Vertex(from + side, low, new Vector2(along, 1f), KindBeam));
        into.Add(new Vertex(to + side, high, new Vector2(along + length, 1f), KindBeam));
        into.Add(new Vertex(to - side, high, new Vector2(along + length, 0f), KindBeam));
    }

    private static void AddFlare(Vector3 at, float radius, float alpha, ushort kind, Vector3 camera, List<Vertex> into)
    {
        if (alpha <= 0.01f) return;
        var back = (camera - at).NormalizeSafeOr(Vector3.UnitZ, 1e-6f);
        var right = Vector3.Cross(Vector3.UnitY, back).NormalizeSafeOr(Vector3.UnitX, 1e-6f) * radius;
        var up = Vector3.Cross(back, right);
        var color = Color(alpha);
        into.Add(new Vertex(at - right - up, color, new Vector2(0f, 0f), kind));
        into.Add(new Vertex(at + right - up, color, new Vector2(1f, 0f), kind));
        into.Add(new Vertex(at + right + up, color, new Vector2(1f, 1f), kind));
        into.Add(new Vertex(at - right + up, color, new Vector2(0f, 1f), kind));
    }

    private static Rgba Color(float alpha) => Rgba.FromFloat(TowerSceneConfig.LightColor.X, TowerSceneConfig.LightColor.Y,
        TowerSceneConfig.LightColor.Z, MathUtils.Clamp01(alpha));

    private static float Hash(int index, float salt) => Surfaces.LavaPulse.Hash12(new Vector2(index + 0.5f, salt * 17.3f));
}
