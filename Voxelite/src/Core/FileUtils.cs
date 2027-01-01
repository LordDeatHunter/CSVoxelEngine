using System.IO;

namespace Voxelite.Core;

public static class FileUtils
{
    public static string ReadFile(string path) => File.ReadAllText(path);
}