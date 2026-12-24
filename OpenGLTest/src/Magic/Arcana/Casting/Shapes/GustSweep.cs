using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Particles;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>
/// What a gust tears off the ground as it passes, where frames are drawn: every <see cref="SpellBodyShape.Gust"/>
/// crescent in the views throws torn grass where it crosses a plant and a little dust off bare ground at a few spots
/// across its front, blown along its way. A plant's chips wear the top of the ground it grows from (a grass block's
/// green), since a cross plant's own tile is mostly holes and would draw as specks on a chip's cube. Purely cosmetic and read from the posted views, so
/// a client sees the same sweep as singleplayer; no cell is changed.
/// </summary>
internal sealed class GustSweep(ChunkManager chunks, BlockDebrisSystem debris)
{
    private float _wait;

    /// <summary>Throws this update's chips for every gust crescent in <paramref name="views"/>.</summary>
    internal void Update(float deltaTime, IReadOnlyList<SpellBodyView> views)
    {
        _wait -= deltaTime;
        if (_wait > 0f) return;
        _wait = FormFlightConfig.GustSweepSeconds;
        foreach (var view in views)
            if (view.Shape == SpellBodyShape.Gust)
                Sweep(view);
    }

    private void Sweep(in SpellBodyView view)
    {
        var flat = new Vector3(view.Velocity.X, 0f, view.Velocity.Z);
        if (flat.LengthSquared() < 1e-6f) return;
        flat = Vector3.Normalize(flat);
        var right = new Vector3(-flat.Z, 0f, flat.X);
        var drift = flat * FormFlightConfig.GustSweepDrift + Vector3.UnitY * FormFlightConfig.GustSweepLift;
        const int spots = FormFlightConfig.GustSweepSpots;
        for (var i = 0; i < spots; i++)
        {
            var across = (i + 0.5f) / spots * 2f - 1f;
            var spot = view.Position + right * (across * view.Radius);
            if (!GroundUnder(spot, out var cell, out var id)) continue;
            var plant = BlockType.ById[id] is { Solid: false, Sway: true };
            var origin = new Vector3(spot.X, cell.Y + (plant ? 0.85f : 1.02f), spot.Z);
            var chip = plant ? SoilUnder(cell, id) : id;
            debris.Puff(origin, cell, chip,
                plant ? FormFlightConfig.GustSweepPlantChips : FormFlightConfig.GustSweepGroundChips,
                FormFlightConfig.GustSweepSpeed, FormFlightConfig.GustSweepSize, columns: chunks.ColumnSource,
                drift: drift);
        }
    }

    // The block a plant grows from, its own id when it floats (a vine on a wall)
    private ushort SoilUnder(Vector3 plant, ushort plantId) =>
        chunks.TryGetCell((int)plant.X, (int)plant.Y - 1, (int)plant.Z, out var below, out _)
        && BlockType.ById[below] is { Solid: true }
            ? below
            : plantId;

    // The first cell under the spot that is not air, within reach; water and lava throw nothing
    private bool GroundUnder(Vector3 spot, out Vector3 cell, out ushort id)
    {
        cell = default;
        id = 0;
        int x = (int)MathF.Floor(spot.X), top = (int)MathF.Floor(spot.Y), z = (int)MathF.Floor(spot.Z);
        for (var y = top; y > top - FormFlightConfig.GustSweepDepth; y--)
        {
            if (!chunks.TryGetCell(x, y, z, out id, out _)) return false;
            if (id == 0) continue;
            cell = new Vector3(x, y, z);
            return !BlockType.ById[id]!.Fluid;
        }
        return false;
    }
}
