using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Particles;

/// <summary>
/// The life of the water column around a submerged eye, drawn with the bubble billboards: marine
/// snow (faint motes that drift and sink, as many as the water is open) and the bubble streams of
/// sea-floor vents. A vent is a pure hash of its cell and the seed, so it stands in the same place
/// every visit and for every player; its floor is read from the loaded blocks under it. Cosmetic
/// and client-side: nothing here touches a block. Main thread only.
/// </summary>
public sealed class UnderwaterAmbience
{
    private const int VentSalt = 0x56454E54; // VENT

    private float _moteDebt;
    private float _ventDebt;

    /// <summary>
    /// Spawns this frame's motes and vent bubbles into <paramref name="bubbles"/>. Nothing spawns
    /// with a dry eye; motes scale with <paramref name="openWater"/> (0 a pond, 1 a sea).
    /// </summary>
    public void Update(float deltaTime, Vector3 eye, bool eyeInWater, float openWater, ChunkManager chunks,
        BubbleParticleSystem bubbles, Random? random = null)
    {
        if (deltaTime <= 0f || !eyeInWater)
        {
            _moteDebt = 0f;
            _ventDebt = 0f;
            return;
        }
        var rng = random ?? Random.Shared;

        _moteDebt += deltaTime * MotesPerSecond(openWater);
        for (; _moteDebt >= 1f; _moteDebt -= 1f)
        {
            var radius = ParticleConfig.MoteRadius;
            var at = eye + new Vector3(Spread(rng) * radius, Spread(rng) * radius * 0.6f, Spread(rng) * radius);
            if (IsWater(chunks, at)) bubbles.Add(new BubbleParticle(at, BubbleProfile.Mote, rng));
        }

        // Every vent in reach lets off the same share of bubbles: one pass per whole bubble owed
        _ventDebt += deltaTime * ParticleConfig.VentBubblesPerSecond;
        for (; _ventDebt >= 1f; _ventDebt -= 1f)
            EmitVents(eye, chunks, bubbles, rng);
    }

    /// <summary>Motes spawned per second so that <see cref="ParticleConfig.MoteCount"/> live at full open water.</summary>
    internal static float MotesPerSecond(float openWater) =>
        ParticleConfig.MoteCount / ParticleConfig.MoteLifetime * MathUtils.Clamp01(openWater);

    /// <summary>The vent a cell holds: its column, or false for the cells without one. A pure hash of (cell, seed).</summary>
    internal static bool TryGetVent(int cellX, int cellZ, out int x, out int z)
    {
        x = 0;
        z = 0;
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ VentSalt);
        if (SplitMix64.Unit(h, 0) >= ParticleConfig.VentChance) return false;
        x = cellX * ParticleConfig.VentCellBlocks + (int)(SplitMix64.Mix(h + 1) % ParticleConfig.VentCellBlocks);
        z = cellZ * ParticleConfig.VentCellBlocks + (int)(SplitMix64.Mix(h + 2) % ParticleConfig.VentCellBlocks);
        return true;
    }

    private static void EmitVents(Vector3 eye, ChunkManager chunks, BubbleParticleSystem bubbles, Random rng)
    {
        var reach = ParticleConfig.VentReach;
        var cell = ParticleConfig.VentCellBlocks;
        var maxX = (int)MathF.Floor((eye.X + reach) / cell);
        var maxZ = (int)MathF.Floor((eye.Z + reach) / cell);
        for (var cx = (int)MathF.Floor((eye.X - reach) / cell); cx <= maxX; cx++)
        for (var cz = (int)MathF.Floor((eye.Z - reach) / cell); cz <= maxZ; cz++)
        {
            if (!TryGetVent(cx, cz, out var x, out var z)) continue;
            if (!TryFindFloor(chunks, x, (int)MathF.Floor(eye.Y), z, out var floorY)) continue;
            bubbles.Add(new BubbleParticle(
                new Vector3(x + 0.5f + Spread(rng) * 0.3f, floorY + 1.1f, z + 0.5f + Spread(rng) * 0.3f),
                BubbleProfile.Vent, rng));
        }
    }

    // The first solid cell under water in the column, searched down from a little over the eye
    private static bool TryFindFloor(ChunkManager chunks, int x, int eyeY, int z, out int floorY)
    {
        floorY = 0;
        var wet = false;
        for (var y = eyeY + 8; y >= eyeY - ParticleConfig.VentFloorSearch; y--)
        {
            var id = chunks.GetBlockGlobal(x, y, z);
            if (BlockType.IsFluid(id))
            {
                wet = true;
                continue;
            }
            if (!wet || id == BlockType.Air) continue;
            floorY = y;
            return true;
        }
        return false;
    }

    private static bool IsWater(ChunkManager chunks, Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return BlockType.IsFluid(chunks.GetBlockGlobal(x, y, z));
    }

    private static float Spread(Random rng) => rng.NextSingle() * 2f - 1f;
}
