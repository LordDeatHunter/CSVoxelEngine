using System;
using System.IO;
using VoxelEngine.Content;
using VoxelEngine.Graphics;

namespace VoxelEngine.WikiExport;

/// <summary>
/// Headless exporter for the wiki: <c>dotnet run --project OpenGLTest.WikiExport -- treesDir [sheetsDir]</c>
/// writes one growth file per tree species into <c>treesDir</c> and, when given, the lava spritesheet, the filled
/// buckets' sprites and the block tiles made at load as the game shows them into <c>sheetsDir</c>.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            Console.Error.WriteLine("usage: VoxelEngine.WikiExport <treesDir> [<sheetsDir>]");
            return 2;
        }

        var outDir = Path.GetFullPath(args[0]);
        var assets = AssetRoot.Find();
        // Content is opened by the relative path "assets/...", exactly like the game and the server.
        Directory.SetCurrentDirectory(Path.GetDirectoryName(assets)!);
        ContentRegistry.Load(assets);
        TextureAtlas.RegisterTilesWithoutUpload(Path.Combine(assets, "textures", "blocks"));
        ContentRegistry.BakeModels();

        var count = TreeExporter.WriteAll(outDir, WorldSeed.Default);
        Console.WriteLine($"Wrote {count} tree growth files to {outDir}");
        if (args.Length < 2) return 0;

        var sheetsDir = Path.GetFullPath(args[1]);
        var sheets = SheetExporter.WriteAll(sheetsDir, Path.Combine(assets, "textures", "blocks"));
        Console.WriteLine($"Wrote {sheets} shown spritesheets to {sheetsDir}");
        var buckets = BucketSpriteExporter.WriteAll(Path.Combine(sheetsDir, "items"));
        Console.WriteLine($"Wrote {buckets} filled bucket sprites to {sheetsDir}");
        var made = MadeTileExporter.WriteAll(Path.Combine(sheetsDir, "blocks"), Path.Combine(assets, "textures", "blocks"));
        Console.WriteLine($"Wrote {made} made block tiles to {sheetsDir}");
        return 0;
    }
}
