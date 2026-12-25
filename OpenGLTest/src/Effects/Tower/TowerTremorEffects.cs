using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Juice;
using VoxelEngine.Map;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Effects.Tower;

/// <summary>
/// A defeated tower trembling before it collapses, on this side, read off the clock of its record like
/// <see cref="TowerDomeEffects"/> (<see cref="TowerTremor"/>): its blocks shudder (<see cref="Shown"/>, for the renderer),
/// dust and grit of its own stone run off its walls, its roof's edge and the ceilings, a rumble rolls, and whoever stands on
/// or close by it is shaken. It shows the same from the scene and to a player who has left it. No block changes: the collapse
/// has its own show (<see cref="Particles.Collapse.TowerCollapseEffects"/>). Main thread only.
/// </summary>
internal sealed class TowerTremorEffects(Camera camera, TowerManager towers, ChunkManager chunks, WorldSounds sounds,
    FireParticleSystem puffs, BlockDebrisSystem grit)
{
    // How far a dust spot is looked for from the wall's outer edge inward, or over the head
    private const float WallDepth = 9f;
    private const float WallStep = 0.5f;
    private const int CeilingBlocks = 12;
    private const float CeilingReach = 7f;

    // The rumble each tower played last, counted from the tremor's start
    private readonly Dictionary<(int, int), int> _rumbles = [];
    private float _dustDebt;
    private float _pulseLeft;

    /// <summary>The trembling tower nearest to the eye.</summary>
    internal TowerTremble Shown { get; private set; } = TowerTremble.None;

    internal void Update(float deltaTime)
    {
        Shown = TowerTremble.None;
        var nearest = float.MaxValue;
        var shake = 0f;
        foreach (var record in towers.Records)
        {
            var seconds = record.DomeSeconds ?? 0f;
            var strength = TowerTremor.Strength(seconds);
            if (strength <= 0f)
            {
                _rumbles.Remove(record.Key);
                continue;
            }

            var distance = DistanceTo(record, camera.RenderEye);
            if (distance < nearest)
            {
                nearest = distance;
                Shown = TowerTremble.Of(record, seconds);
            }
            Rumble(record, seconds, strength, distance);
            if (distance < TowerSceneConfig.DustRangeBlocks) ShedDust(record, strength, deltaTime);
            // The body feels it, wherever the eye is
            shake = MathF.Max(shake, ShakeFalloff.Trauma(TowerSceneConfig.TremorShake * strength,
                TowerSceneConfig.TremorShakeNearBlocks, TowerSceneConfig.TremorShakeRangeBlocks, DistanceTo(record, camera.Position)));
        }

        _pulseLeft -= deltaTime;
        if (_pulseLeft > 0f || shake <= 0f) return;
        _pulseLeft = TowerSceneConfig.TremorPulseSeconds;
        camera.AddShake(shake);
    }

    // Blocks from the tower's outside to a point; 0 in it and on its roof
    private static float DistanceTo(TowerRecord tower, Vector3 point)
    {
        var across = Vector2.Distance(new Vector2(point.X, point.Z), new Vector2(tower.CenterX + 0.5f, tower.CenterZ + 0.5f))
                     - tower.OuterRadius;
        var top = tower.Floors[^1].TopY + WorldGenerationConfig.TowerParapetHeight;
        var along = MathF.Max(tower.Floors[0].BottomY - point.Y, point.Y - top);
        return new Vector2(MathF.Max(across, 0f), MathF.Max(along, 0f)).Length();
    }

    // One rumble after the other for as long as it trembles; who comes in the middle hears the next
    private void Rumble(TowerRecord tower, float seconds, float strength, float distance)
    {
        var rumble = (int)((seconds - TowerSceneConfig.TremorFromSeconds) / TowerSceneConfig.TremorRumbleSeconds);
        if (_rumbles.TryGetValue(tower.Key, out var last) && last == rumble) return;
        _rumbles[tower.Key] = rumble;
        var volume = strength * TowerDomeEffects.VolumeAt(distance);
        if (volume > 0f) sounds.Play(SfxLibrary.TowerRumbleGroup, volume);
    }

    private void ShedDust(TowerRecord tower, float strength, float deltaTime)
    {
        var random = Random.Shared;
        _dustDebt += deltaTime * TowerSceneConfig.DustPerSecond * strength;
        for (; _dustDebt >= 1f; _dustDebt -= 1f)
        {
            if (FindSpot(tower, random) is not { } spot) continue;
            var drift = spot.Outward * (TowerSceneConfig.DustDrift * (0.3f + 0.7f * random.NextSingle()));
            var fall = TowerSceneConfig.DustFall * (0.5f + 0.5f * random.NextSingle());
            puffs.Add(FireParticle.StoneDust(spot.At, drift - Vector3.UnitY * fall, TintOf(spot.Block, random), random));
            if (random.NextSingle() < TowerSceneConfig.DustGritShare)
                grit.Puff(spot.At, spot.At, spot.Block, 1, TowerSceneConfig.DustGritSpeed, TowerSceneConfig.DustGritSize, random,
                    chunks.ColumnSource, spot.Outward * TowerSceneConfig.DustGritSpeed);
        }
    }

    // A bare face of the tower's own stone for dust to run off: over the head of who is inside, along the roof's edge (from
    // either side of its parapet), or anywhere on the wall; null when this try met none
    private (Vector3 At, Vector3 Outward, ushort Block)? FindSpot(TowerRecord tower, Random random)
    {
        var eye = camera.RenderEye;
        var roof = tower.Floors[^1].TopY;
        var foot = tower.Floors[0].BottomY + 1;
        if (eye.Y < roof && eye.Y > foot && tower.Contains((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z))
            && random.NextSingle() < TowerSceneConfig.DustCeilingShare)
            return CeilingOver(eye, random);

        var atEdge = random.NextSingle() < TowerSceneConfig.DustEdgeShare;
        var y = atEdge
            ? roof + 1f + random.NextSingle() * WorldGenerationConfig.TowerParapetHeight
            : foot + random.NextSingle() * (roof - foot);
        var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
        var outward = new Vector3(cos, 0f, sin);
        var axis = new Vector3(tower.CenterX + 0.5f, y, tower.CenterZ + 0.5f);
        var fromInside = atEdge && random.Next(2) == 0;
        var start = tower.OuterRadius + 1f - (fromInside ? WallDepth : 0f);
        var before = axis + outward * start;
        for (var way = WallStep; way <= WallDepth; way += WallStep)
        {
            var at = axis + outward * (start + (fromInside ? way : -way));
            var block = BlockAt(at);
            if (BlockType.IsSolid(block))
                return BlockType.IsUnbreakable(block) ? (before, fromInside ? -outward : outward, block) : null;
            before = at;
        }
        return null;
    }

    private (Vector3 At, Vector3 Outward, ushort Block)? CeilingOver(Vector3 eye, Random random)
    {
        var x = eye.X + (random.NextSingle() * 2f - 1f) * CeilingReach;
        var z = eye.Z + (random.NextSingle() * 2f - 1f) * CeilingReach;
        var y = MathF.Floor(eye.Y);
        for (var up = 0; up < CeilingBlocks; up++)
        {
            var block = BlockAt(new Vector3(x, y + up, z));
            if (!BlockType.IsSolid(block)) continue;
            // A wall beside the eye is no ceiling
            return up > 0 && BlockType.IsUnbreakable(block) ? (new Vector3(x, y + up - 0.1f, z), Vector3.Zero, block) : null;
        }
        return null;
    }

    private ushort BlockAt(Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return chunks.GetBlockGlobal(x, y, z);
    }

    // Ground stone is paler than the block: one of three lighter shades of the block's own color
    private static (byte R, byte G, byte B) TintOf(ushort block, Random random)
    {
        var color = MapColors.ColorOf(block) * (1.8f + 0.9f * random.Next(3));
        return (ColorSpace.LinearToSrgbByte(color.X), ColorSpace.LinearToSrgbByte(color.Y), ColorSpace.LinearToSrgbByte(color.Z));
    }
}
