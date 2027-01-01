using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Outposts;

/// <summary>One hut of an outpost: an <c>outpost</c> structure template, its quarter turns and the world cell of its
/// west-north bottom corner (its ground layer on the hall's floor).</summary>
public readonly record struct OutpostHut(StructureTemplate Template, int Turns, int OriginX, int OriginY, int OriginZ);
