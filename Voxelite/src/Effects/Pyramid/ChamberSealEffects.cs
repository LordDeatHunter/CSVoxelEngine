using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using VoxelEngine.Player;

namespace VoxelEngine.Effects.Pyramid;

/// <summary>
/// What a burial chamber's slab looks like as it shuts and opens (<see cref="ChamberSealShow"/>): the slab sliding, sand
/// running out along it, the dust and the jolt as it lands. It hears of the slab's cells from the pyramids' own writer in
/// singleplayer and from the server's journal on a client, so both play the same show and nothing of it is on the wire; its
/// sounds are the fight's. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class ChamberSealEffects(Camera camera, BlockDebrisSystem chips, ChunkManager chunks)
{
    private readonly List<ChamberSealShow> _shows = [];
    private readonly Random _random = new();
    private readonly ushort _sand = ContentRegistry.RequireBlock("sand").Id;
    private float _trickle;

    /// <summary>The slabs under way.</summary>
    internal IReadOnlyList<ChamberSealShow> Shows => _shows;

    /// <summary>One cell rewritten from <paramref name="before"/> to <paramref name="after"/>: a slab's cell that came
    /// belongs to a slab coming down, one that went to a slab going up, with every cell of it that still stands.</summary>
    internal void OnCellChanged(int x, int y, int z, ushort before, ushort after)
    {
        var comes = IsSlab(after);
        if (comes == IsSlab(before)) return;
        var show = ShowAt(x, y, z, rises: !comes);
        if (comes)
        {
            show.Add(new ChamberSealShow.Tile(x, y, z, after));
            return;
        }
        // The rest of the slab is whatever stands round it
        show.Add(new ChamberSealShow.Tile(x, y, z, before));
        for (var dy = -2; dy <= 2; dy++)
        for (var dx = -2; dx <= 2; dx++)
        for (var dz = -2; dz <= 2; dz++)
            if (chunks.TryGetCell(x + dx, y + dy, z + dz, out var id, out _) && IsSlab(id))
                show.Add(new ChamberSealShow.Tile(x + dx, y + dy, z + dz, id));
    }

    internal void Update(float deltaTime)
    {
        for (var i = _shows.Count - 1; i >= 0; i--)
        {
            var show = _shows[i];
            var moved = show.IsMoving;
            if (!show.Update(deltaTime))
            {
                _shows.RemoveAt(i);
                continue;
            }
            if (!moved || Vector3.Distance(camera.RenderEye, show.Middle) > PharaohFightConfig.SlabShowBlocks) continue;
            Trickle(show, deltaTime);
            Shake(PharaohFightConfig.SlabGrindShake * deltaTime * 4f, show);
            if (!show.IsMoving && !show.Rises) Land(show);
        }
    }

    private static bool IsSlab(ushort block) => BlockType.ById[block] is { IsFightSeal: true };

    // The show that slab is in already, or a new one in place of whatever it did before
    private ChamberSealShow ShowAt(int x, int y, int z, bool rises)
    {
        for (var i = _shows.Count - 1; i >= 0; i--)
        {
            if (!_shows[i].Reaches(x, y, z)) continue;
            if (_shows[i].Rises == rises) return _shows[i];
            _shows[i].Release();
            _shows.RemoveAt(i);
        }
        var show = new ChamberSealShow(chunks, rises);
        _shows.Add(show);
        return show;
    }

    // Sand from the crack between the slab and the lintel, down both faces
    private void Trickle(ChamberSealShow show, float deltaTime)
    {
        _trickle += PharaohFightConfig.SlabTrickleChips * deltaTime;
        for (; _trickle >= 1f; _trickle -= 1f)
            Puff(show, up: 1.42f, count: 1, speed: 0.35f);
    }

    private void Land(ChamberSealShow show)
    {
        for (var i = 0; i < PharaohFightConfig.SlabLandChips; i += 3) Puff(show, up: -1.42f, count: 3, speed: 2.1f);
        Shake(PharaohFightConfig.SlabLandShake, show);
    }

    private void Puff(ChamberSealShow show, float up, int count, float speed)
    {
        var front = show.Front;
        var across = new Vector3(-front.Z, 0f, front.X) * ((_random.NextSingle() - 0.5f) * 2.8f);
        var face = front * (_random.Next(2) == 0 ? 0.6f : -0.6f);
        var at = show.Middle + across + face + new Vector3(0f, up, 0f);
        chips.Puff(at, show.Middle, _sand, count, speed, PharaohFightConfig.SlabChipSize, _random, chunks.ColumnSource, face);
    }

    private void Shake(float strength, ChamberSealShow show) =>
        camera.AddShake(ShakeFalloff.Trauma(strength, PharaohFightConfig.SlabShakeNearBlocks, PharaohFightConfig.SlabShowBlocks,
            Vector3.Distance(camera.Position, show.Middle)));
}
