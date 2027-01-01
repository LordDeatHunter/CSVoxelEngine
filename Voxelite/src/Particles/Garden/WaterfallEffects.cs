using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Particles.Garden;

/// <summary>
/// The life of a Lost Garden's waterfall room near the camera: faint jade and gold stars drift up from the pool, mist hangs
/// where the fall lands, the water murmurs, and the petrified key on its pedestal glimmers now and then while it is there.
/// Read off the room as it was laid out and the pedestal's cell. Never on a server. Main thread only.
/// </summary>
internal sealed class WaterfallEffects(World world, ChunkManager chunks, FireParticleSystem particles)
{
    private const float StarsPerSecond = 3.2f;
    private const float MistPerSecond = 2f;
    private const float KeyGlimmersPerSecond = 0.7f;
    // The murmur's clip fades in and out, and the next begins before it has gone
    private const float MurmurSeconds = 3f;
    private const float MurmurVolume = 0.45f;

    private static readonly (byte R, byte G, byte B) Jade = (126, 224, 190);
    private static readonly (byte R, byte G, byte B) Gold = (255, 220, 150);
    private static readonly (byte R, byte G, byte B) PaleStone = (190, 206, 198);

    private float _untilMurmur;

    internal void Update(GardenSite site, GardenPuzzleRoom room, float deltaTime)
    {
        if (room.KeyOver is not { } middle || room.Kind is not Waterfall) return;
        Glimmer(site, room.Pieces[Waterfall.PedestalPiece][0], deltaTime);
        var foot = MiddleOf(site, middle);
        if (!IsNear(foot)) return;

        _untilMurmur -= deltaTime;
        if (_untilMurmur <= 0f)
        {
            _untilMurmur = MurmurSeconds;
            world.Sounds.PlayAt("garden_falls_murmur", foot, volume: MurmurVolume);
        }
        var water = room.Pieces[Waterfall.WaterPiece];
        if (Random.Shared.NextSingle() < StarsPerSecond * deltaTime)
        {
            var at = MiddleOf(site, water[Random.Shared.Next(water.Length)]);
            particles.Glints(at + new Vector3(0f, 0.55f, 0f), Random.Shared.Next(3) == 0 ? Gold : Jade, 1, 0.8f, 0f);
        }
        if (Random.Shared.NextSingle() >= MistPerSecond * deltaTime) return;
        // Where the fall meets the pool: a cell of its lowest row
        var landing = water[Random.Shared.Next(water.Length)];
        if (landing.Y == middle.Y) particles.Puff(MiddleOf(site, landing) + new Vector3(0f, 0.45f, 0f), 1, 0.35f, FireParticleKind.Steam);
    }

    private void Glimmer(GardenSite site, GardenCell pedestal, float deltaTime)
    {
        if (Random.Shared.NextSingle() >= KeyGlimmersPerSecond * deltaTime) return;
        var at = MiddleOf(site, pedestal);
        var (x, y, z) = at.BlockCell();
        if (!IsNear(at) || !chunks.TryGetCell(x, y, z, out var id, out var state)
            || id != WaterfallBlocks.Pedestal || state != WaterfallBlocks.KeyThere) return;
        particles.Glints(at + new Vector3(0f, 0.4f, 0f), PaleStone, 1, 0.5f, 0f);
    }

    private static Vector3 MiddleOf(GardenSite site, GardenCell cell)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        return new Vector3(x + 0.5f, cell.Y + 0.5f, z + 0.5f);
    }

    private bool IsNear(Vector3 at) =>
        Vector3.DistanceSquared(at, world.Camera.Position) < GardenPlayConfig.WaterfallEffectBlocks * GardenPlayConfig.WaterfallEffectBlocks;
}
