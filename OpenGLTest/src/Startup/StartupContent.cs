using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VoxelEngine.Content;
using VoxelEngine.Graphics;

namespace VoxelEngine.Startup;

/// <summary>
/// Loads what the renderer builds on and needs no GL (the content tables, the block tiles, the baked models) on a thread
/// of its own from the moment the game starts, while the main one opens the window and its GL context. Nothing on the
/// main thread may read a content table before <see cref="Finish"/>.
/// </summary>
internal static class StartupContent
{
    private static Task _loading = Task.CompletedTask;

    internal static void Begin(string assets) =>
        _loading = Task.Factory.StartNew(() => Load(assets), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>Waits until everything is loaded; an error in the content is thrown here, as it was.</summary>
    internal static void Finish() => _loading.GetAwaiter().GetResult();

    private static void Load(string assets)
    {
        StartupFiles.Begin(assets);
        ContentRegistry.Load(assets);
        TextureAtlas.Prepare(Path.Combine(assets, "textures", "blocks"));
        ContentRegistry.BakeModels();
        // After the bake, the first point that knows which tiles cutout blocks wear
        TextureAtlas.PrepareCutoutMips(BlockType.CutoutTiles(), LightingConfig.AlphaCutoff);
    }
}
