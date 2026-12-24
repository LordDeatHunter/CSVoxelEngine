using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A surface landform reused inside a chamber: any <see cref="ISolidShape"/> whose foot runs straight down (a natural
/// <see cref="ArchRib"/>, a bedded <see cref="LayeredRock"/> stack), so it is rooted in the floor.
/// </summary>
internal sealed class ShapeForm<T>(ChamberBox bounds, T shape) : ChamberForm(bounds) where T : struct, ISolidShape
{
    public override bool Contains(int x, int y, int z, float siteDistance) => shape.Contains(x, y, z);
}
