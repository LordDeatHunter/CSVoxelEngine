using System;
using System.IO;
using System.Linq;

namespace VoxelEngine.Graphics;

/// <summary>
/// The block tiles' folder, whose subfolders only sort the files for people: a tile's file name alone is its name, so the
/// order (and with it the atlas layout) does not depend on them, and two files may not share a name.
/// </summary>
public static class TextureFolder
{
    /// <summary>Every <c>*.png</c> in <paramref name="folder"/> and its subfolders, by file name.</summary>
    public static string[] FilesUnder(string folder)
    {
        var files = Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
        for (var i = 1; i < files.Length; i++)
            if (Path.GetFileName(files[i]) == Path.GetFileName(files[i - 1]))
                throw new InvalidOperationException($"Textures '{files[i - 1]}' and '{files[i]}' share a name.");
        return files;
    }
}
