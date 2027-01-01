namespace VoxelEngine.UI.Menus;

/// <summary>How many tiles the loading picture is divided into (<see cref="LoadingMosaic.GridFor"/>).</summary>
public readonly record struct MosaicGrid(int Columns, int Rows)
{
    public int Count => Columns * Rows;
}
