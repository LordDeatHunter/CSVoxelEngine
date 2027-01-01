using System;
using System.IO;
using Voxelite.Content;
using Voxelite.Graphics;

namespace Voxelite.WikiExport;

/// <summary>
/// Headless exporter for the wiki: <c>dotnet run --project Voxelite.WikiExport -- treesDir [sheetsDir]</c>
/// writes one growth file per tree species into <c>treesDir</c> and, when given, the lava spritesheet, the filled
/// buckets' sprites and the block tiles made at load as the game shows them into <c>sheetsDir</c>.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            Console.Error.WriteLine("usage: Voxelite.WikiExport <treesDir> [<sheetsDir>]");
            return 2;
        }

        // Both before the working directory moves below, which a relative path would follow
        var outDir = Path.GetFullPath(args[0]);
        var sheetsDir = args.Length > 1 ? Path.GetFullPath(args[1]) : null;
        var assets = AssetRoot.Find();
        // Content is opened by the relative path "assets/...", exactly like the game and the server.
        Directory.SetCurrentDirectory(Path.GetDirectoryName(assets)!);
        ContentRegistry.Load(assets);
        TextureAtlas.RegisterTilesWithoutUpload(Path.Combine(assets, "textures", "blocks"));
        ContentRegistry.BakeModels();

        var count = TreeExporter.WriteAll(outDir, WorldSeed.Default);
        Console.WriteLine($"Wrote {count} tree growth files to {outDir}");
        if (sheetsDir == null) return 0;

        var sheets = SheetExporter.WriteAll(sheetsDir, Path.Combine(assets, "textures", "blocks"));
        Console.WriteLine($"Wrote {sheets} shown spritesheets to {sheetsDir}");
        var buckets = BucketSpriteExporter.WriteAll(Path.Combine(sheetsDir, "items"));
        Console.WriteLine($"Wrote {buckets} filled bucket sprites to {sheetsDir}");
        var made = MadeTileExporter.WriteAll(Path.Combine(sheetsDir, "blocks"), Path.Combine(assets, "textures", "blocks"));
        Console.WriteLine($"Wrote {made} made block tiles to {sheetsDir}");
        return 0;
    }
}
