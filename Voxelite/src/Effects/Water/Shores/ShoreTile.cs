using System;
using System.Collections.Generic;

namespace VoxelEngine.Effects.Water.Shores;

/// <summary>One chunk column's part of the <see cref="ShoreField"/>: the still surfaces found in it and the columns solved from
/// them and their neighbors', as the world shader's two textures hold them.</summary>
internal sealed class ShoreTile
{
    internal const int Columns = ShoreSolver.Tile * ShoreSolver.Tile;

    internal int X, Z;
    internal bool IsPlaced;

    /// <summary>What is still to do: look for the surfaces, solve the columns, hand them to the textures.</summary>
    internal bool ScanDue, SolveDue, UploadDue;

    /// <summary>The surfaces by x * 16 + z (<see cref="ShoreSolver.Level"/>, <see cref="ShoreSolver.Fluid"/>).</summary>
    internal readonly int[] Level = new int[Columns];
    internal readonly byte[] Fluid = new byte[Columns];
    internal bool HasSurface;

    /// <summary>Whether any column has waves; the texels are all <see cref="ShoreColumn.None"/> otherwise.</summary>
    internal bool HasWaves;

    /// <summary>Texels in rows of z: distance, strength, spill and 0 (<c>uShoreMap</c>), and level * 8 + fluid (<c>uShoreLevel</c>).</summary>
    internal readonly Half[] Map = new Half[Columns * 4];
    internal readonly float[] Levels = new float[Columns];

    /// <summary>The land a wave can lie on: its local column (x * 16 + z), the row of the surface and the fluid.</summary>
    internal readonly List<(byte Column, int Level, byte Fluid)> Washed = [];

    /// <summary>The walls a wave washes up.</summary>
    internal readonly List<ShoreWall> Walls = [];

    /// <summary>Moves the tile to a new chunk column, of which nothing is known yet.</summary>
    internal void Place(int x, int z)
    {
        (X, Z, IsPlaced) = (x, z, true);
        Array.Fill(Level, ShoreSolver.NoLevel);
        HasSurface = false;
        (ScanDue, SolveDue) = (true, false);
        Clear();
    }

    /// <summary>Takes the waves away.</summary>
    internal void Clear()
    {
        HasWaves = false;
        Washed.Clear();
        Walls.Clear();
        for (var i = 0; i < Columns; i++) Write(i, ShoreColumn.None);
        UploadDue = true;
    }

    /// <summary>Takes the solved columns and walls.</summary>
    internal void Take(ShoreColumn[] columns, List<ShoreWall> walls)
    {
        Walls.Clear();
        Walls.AddRange(walls);
        HasWaves = true;
        Washed.Clear();
        for (var i = 0; i < Columns; i++)
        {
            Write(i, columns[i]);
            if (columns[i].Washed) Washed.Add(((byte)i, columns[i].Level, columns[i].Fluid));
        }

        UploadDue = true;
    }

    private void Write(int column, in ShoreColumn value)
    {
        var texel = column % ShoreSolver.Tile * ShoreSolver.Tile + column / ShoreSolver.Tile;
        Map[texel * 4] = (Half)value.Distance;
        Map[texel * 4 + 1] = (Half)value.Strength;
        Map[texel * 4 + 2] = (Half)value.Spill;
        Levels[texel] = value.Level * ShoreFluids.Max + value.Fluid;
    }
}
