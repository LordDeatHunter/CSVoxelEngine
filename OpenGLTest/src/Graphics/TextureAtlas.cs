using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Content;

namespace VoxelEngine.Graphics;

/// <summary>
/// Loads the individual block textures in <c>assets/textures/blocks/&lt;group&gt;/*.png</c> into one
/// <c>TEXTURE_2D_ARRAY</c> at startup — one slice per file, in sorted file-name order — and
/// uploads it as the world texture. Block types reference textures by file name (see
/// <see cref="BlockType"/>) and resolve to a slice through <see cref="TileOf"/> once the atlas
/// is built. Because every tile is its own slice, UVs are plain 0..1 (or 0..N for a quad that
/// tiles) and the sampler's REPEAT wraps them; nothing ever bleeds across tiles, at any mip
/// level. All source textures must share one size (currently 32x32) but the sheets, which are cut into tiles of it
/// (<see cref="TextureSheetRegistry"/>, <see cref="EdgeSheets"/>); the <see cref="PaintedTiles"/> follow the files' slices.
/// Rows are uploaded top-first exactly as decoded.
///
/// Startup-owned: <see cref="Prepare"/> runs once on the content thread and <see cref="Upload"/> on the main one, before
/// the <see cref="World"/> and its generation workers exist; afterwards the layout is read-only
/// and safe to read from meshing threads.
/// </summary>
public static class TextureAtlas
{
    /// <summary>Number of slices in the last built atlas (tests, diagnostics).</summary>
    public static int LayerCount { get; private set; }

    /// <summary>Pixel size of one tile; every tile shares it (tests, particle UV crops).</summary>
    public static int TileWidth { get; private set; }
    public static int TileHeight { get; private set; }

    /// <summary>Tile names in slice order, so a parallel array texture (see
    /// <see cref="BuildMaterial"/>) can be built against the exact same layout.</summary>
    public static IReadOnlyList<string> TileNames { get; private set; } = [];

    /// <summary>Each slice's mean color in linear RGB, weighted by texel alpha (a cutout tile's holes count for
    /// nothing): what the map paints a block's top face with (<c>MapColors</c>). Black for a fully clear tile.</summary>
    public static IReadOnlyList<Vector3> TileMeanLinear { get; private set; } = [];

    /// <summary>Whether each slice is fully opaque: every level-0 texel has alpha 255, so no sample at any mip
    /// or filter can fail the shadow pass's alpha test. Lets the shadow caster mesh merge such faces without
    /// their texture (<c>ShadowCasterMesh</c>). Empty until a build or <see cref="RegisterTilesWithoutUpload"/>.</summary>
    public static IReadOnlyList<bool> TileOpaque { get; private set; } = [];

    /// <summary>Which quarters of each slice hold any texel that is not fully clear, a bit per quarter: 1 = left, 2 = right
    /// in the top half, 4 and 8 below them.</summary>
    internal static IReadOnlyList<byte> TileQuarters { get; private set; } = [];

    /// <summary>Whether the tile has texels in that half across (0 = left) and down (0 = top).</summary>
    internal static bool HasTexels(ushort tile, int across, int down) => (TileQuarters[tile] >> (down * 2 + across) & 1) != 0;

    private static readonly Dictionary<string, ushort> Tiles = new();

    /// <summary>The decoded level-0 tiles of the last <see cref="Prepare"/>, kept only until
    /// <see cref="PrepareCutoutMips"/> has built the cutout tiles' mip chains from them.</summary>
    private static List<byte[]>? _levelZero;

    /// <summary>The mip chains of the cutout tiles, kept only until <see cref="ApplyCutoutMips"/> has uploaded them.</summary>
    private static (ushort Slice, byte[][] Mips)[]? _cutoutMips;

    /// <summary>Every frame of every spritesheet, in <see cref="TextureSheetRegistry.All"/>'s order, kept only until
    /// <see cref="BuildSheets"/> has uploaded them.</summary>
    private static List<byte[]>? _sheetLayers;

    /// <summary>The slices of an array texture every GL 4.6 driver takes; many take no more.</summary>
    private const int MaxSlices = 2048;
    private const int MaxSheetLayers = 2 * MaxSlices;

    /// <summary>
    /// Builds the atlas from every <c>*.png</c> under <paramref name="folder"/>, uploads it,
    /// and records each file's slice under its name without extension. <paramref name="srgb"/>
    /// uploads it as <c>SRGB8_ALPHA8</c> so the world shader samples linear albedo; the game
    /// passes true (it tonemaps), a tool with no post pass passes false.
    /// </summary>
    /// <returns>The uploaded GL texture handle.</returns>
    public static uint Build(GL gl, string folder, bool srgb)
    {
        Prepare(folder);
        return Upload(gl, srgb);
    }

    /// <summary>The part of <see cref="Build"/> without GL, for any thread: decodes the tiles and records their slices.</summary>
    internal static void Prepare(string folder) => (_levelZero, _sheetLayers) = Load(folder);

    /// <summary>The rest of <see cref="Build"/>: uploads the prepared tiles.</summary>
    internal static uint Upload(GL gl, bool srgb) =>
        TextureLoader.UploadArray(gl, _levelZero ?? throw new InvalidOperationException("Prepare the block atlas before its upload."),
            TileWidth, TileHeight, sampleMips: true, srgb: srgb);

    /// <summary>
    /// Uploads the frames in registry order. The shader sees one sequence of layers, even when the
    /// split falls inside a frame. A zero overflow handle means everything fit in the first array.
    /// </summary>
    public static (uint First, uint Overflow) BuildSheets(GL gl, bool srgb)
    {
        var layers = _sheetLayers ?? throw new InvalidOperationException("Build the block atlas before its spritesheets.");
        _sheetLayers = null;
        if (layers.Count <= MaxSlices) return (Upload(layers), 0);

        var first = Upload(layers.GetRange(0, MaxSlices));
        try
        {
            return (first, Upload(layers.GetRange(MaxSlices, layers.Count - MaxSlices)));
        }
        catch
        {
            gl.DeleteTexture(first);
            throw;
        }

        uint Upload(List<byte[]> page) =>
            TextureLoader.UploadArray(gl, page, TileWidth, TileHeight, sampleMips: true, srgb: srgb);
    }

    /// <summary>
    /// Builds a <see cref="CutoutMipmap"/> chain for each slice in <paramref name="slices"/>, whose alpha is rescaled per
    /// level so the fraction of texels passing <paramref name="cutoff"/> matches level 0. GL-free, for any thread; must run
    /// after <see cref="Prepare"/>, and releases the level-0 copies it kept, so it runs once.
    /// </summary>
    internal static void PrepareCutoutMips(IReadOnlyList<ushort> slices, float cutoff)
    {
        var levelZero = _levelZero ?? throw new InvalidOperationException("Prepare the block atlas (once) before its cutout mips.");
        var mips = new (ushort, byte[][])[slices.Count];
        Parallel.For(0, mips.Length, i =>
            mips[i] = (slices[i], CutoutMipmap.BuildChain(levelZero[slices[i]], TileWidth, TileHeight, cutoff)));
        _cutoutMips = mips;
    }

    /// <summary>
    /// Overwrites mip levels 1..n of the cutout slices with their prepared chains. The box-filtered chain
    /// <c>GenerateMipmap</c> wrote averages leaf alpha below the cutoff, which thins canopies
    /// out with distance now that the atlas samples its mips. Main thread only (GL upload); runs once.
    /// </summary>
    public static void ApplyCutoutMips(GL gl, uint texture)
    {
        var cutout = _cutoutMips ?? throw new InvalidOperationException("Prepare the cutout mips before applying them.");
        gl.BindTexture(TextureTarget.Texture2DArray, texture);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        foreach (var (slice, chain) in cutout)
        {
            for (var i = 0; i < chain.Length; i++)
            {
                var level = i + 1;
                var w = Math.Max(1, TileWidth >> level);
                var h = Math.Max(1, TileHeight >> level);
                unsafe
                {
                    fixed (byte* ptr = chain[i])
                    {
                        gl.TexSubImage3D(TextureTarget.Texture2DArray, level, 0, 0, slice,
                            (uint)w, (uint)h, 1, PixelFormat.Rgba, PixelType.UnsignedByte, ptr);
                    }
                }
            }
        }
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4); // GL's default, for every later upload
        gl.BindTexture(TextureTarget.Texture2DArray, 0);
        _cutoutMips = null;
        _levelZero = null;
    }

    /// <summary>
    /// Test seam: decodes the tiles and records the slice layout without uploading, so
    /// headless tests bake models against the exact layout the game uses.
    /// </summary>
    public static void RegisterTilesWithoutUpload(string folder) => Load(folder);

    /// <summary>Every tile's top-first RGBA texels by its atlas name, cut and painted as the atlas holds them. Registers
    /// nothing (the wiki export, tests).</summary>
    public static IReadOnlyDictionary<string, byte[]> Decode(string folder)
    {
        var (layers, names, _, _, _) = Slice(folder);
        return names.Zip(layers).ToDictionary(t => t.First, t => t.Second);
    }

    private static (List<byte[]> Layers, List<byte[]> Sheets) Load(string folder)
    {
        var (layers, names, sheets, tileWidth, tileHeight) = Slice(folder);
        Tiles.Clear();
        for (var i = 0; i < names.Count; i++) Tiles[names[i]] = (ushort)i;
        TileNames = names;
        TileMeanLinear = layers.Select(MeanLinear).ToArray();
        TileOpaque = layers.Select(IsOpaque).ToArray();
        TileQuarters = layers.Select(l => QuartersOf(l, tileWidth, tileHeight)).ToArray();
        LayerCount = layers.Count;
        TileWidth = tileWidth;
        TileHeight = tileHeight;
        return (layers, sheets);
    }

    private static (List<byte[]> Layers, List<string> Names, List<byte[]> Sheets, int Width, int Height) Slice(string folder)
    {
        var files = TextureFolder.FilesUnder(folder);
        if (files.Length == 0)
            throw new InvalidOperationException($"No block textures found in '{folder}'.");
        if (files.Length > ushort.MaxValue)
            throw new InvalidOperationException($"{files.Length} block textures exceed the {ushort.MaxValue} slices a Vertex.Layer can address.");

        var images = new List<(string Name, ImageResult Image)>(files.Length);
        foreach (var file in files)
        {
            images.Add((Path.GetFileNameWithoutExtension(file), ImageFile.Load(file)));
        }
        foreach (var sheet in TextureSheetRegistry.All)
            if (!images.Exists(i => i.Name == sheet.Texture))
                throw new InvalidOperationException($"Spritesheet texture '{sheet.Texture}.png' is not in '{folder}'.");
        foreach (var sheet in EdgeSheets.All)
            if (!images.Exists(i => i.Name == sheet))
                throw new InvalidOperationException($"Edge sheet '{sheet}.png' is not in '{folder}'.");

        // Plain tiles set the atlas tile size; a spritesheet or edge sheet is read as a grid of cells that size.
        var (tileWidth, tileHeight) = TileSizeOf(images);
        var layers = new List<byte[]>(images.Count);
        var names = new List<string>(images.Count);
        foreach (var (name, image) in images)
        {
            if (EdgeSheets.All.Contains(name))
            {
                if (image.Width != EdgeSheets.Cells * tileWidth || image.Height != EdgeSheets.Cells * tileHeight)
                    throw new InvalidOperationException(
                        $"Edge sheet '{name}.png' is {image.Width}x{image.Height}, expected {EdgeSheets.Cells}x{EdgeSheets.Cells} tiles of {tileWidth}x{tileHeight}.");
                for (var row = 0; row < EdgeSheets.Cells; row++)
                for (var column = 0; column < EdgeSheets.Cells; column++)
                    AddLayer(EdgeSheets.CellName(name, column, row),
                        CropTile(image, column * tileWidth, row * tileHeight, tileWidth, tileHeight), layers, names);
                continue;
            }
            if (TextureSheetRegistry.TryGet(name) != null) continue;
            if (image.Width != tileWidth || image.Height != tileHeight)
                throw new InvalidOperationException(
                    $"Block texture '{name}.png' is {image.Width}x{image.Height}, expected {tileWidth}x{tileHeight}: all atlas tiles must share one size.");
            AddLayer(name, image.Data, layers, names);
        }

        foreach (var painted in PaintedTiles.All)
        {
            if (names.Contains(painted.Name))
                throw new InvalidOperationException($"The painted tile '{painted.Name}' has a texture file already.");
            AddLayer(painted.Name, Paint(LayerOf(painted.Gray), painted.Base is { } below ? LayerOf(below) : null, painted.Srgb),
                layers, names);
        }

        // The spritesheets last, so the world shader tells one by a single compare with the first one's layer
        var frames = new List<byte[]>();
        foreach (var sheet in TextureSheetRegistry.All)
        {
            var (name, image) = images.Find(i => i.Name == sheet.Texture);
            var (cellWidth, cellHeight) = (tileWidth * sheet.Span, tileHeight * sheet.Span);
            if (image.Width != sheet.Cols * cellWidth || image.Height != sheet.Rows * cellHeight)
                throw new InvalidOperationException(
                    $"Spritesheet '{name}.png' is {image.Width}x{image.Height}, expected {sheet.Cols}x{sheet.Rows} cells of {cellWidth}x{cellHeight}.");
            for (var frame = 0; frame < sheet.Frames; frame++)
            for (var blockY = 0; blockY < sheet.Span; blockY++)
            for (var blockX = 0; blockX < sheet.Span; blockX++)
            {
                var x = frame % sheet.Cols * cellWidth + blockX * tileWidth;
                var y = frame / sheet.Cols * cellHeight + blockY * tileHeight;
                var tile = CropTile(image, x, y, tileWidth, tileHeight);
                frames.Add(tile); // in TextureSheet.LayerOf's order
                // The first frame is in the block atlas too, for whatever draws a tile without the world shader. Its very
                // first layer keeps the texture's own name, so a block's face names it
                if (frame == 0) AddLayer(SheetLayerName(name, sheet.LayerOf(0, blockX, blockY)), tile, layers, names);
            }
        }
        if (layers.Count > MaxSlices)
            throw new InvalidOperationException($"The block atlas needs {layers.Count} layers, but supports {MaxSlices}.");
        if (frames.Count > MaxSheetLayers)
            throw new InvalidOperationException($"The spritesheets need {frames.Count} layers, but support {MaxSheetLayers}.");
        return (layers, names, frames, tileWidth, tileHeight);

        byte[] LayerOf(string tile) => names.IndexOf(tile) is >= 0 and var at
            ? layers[at]
            : throw new InvalidOperationException($"A painted tile is made of '{tile}', which is not an atlas tile.");
    }

    /// <summary>A gray tile as the world shader draws it under a flat, fully lit tint that lands the reference gray on
    /// <paramref name="srgb"/>, with <paramref name="below"/> showing where it is cut out.</summary>
    private static byte[] Paint(byte[] gray, byte[]? below, Vector3 srgb)
    {
        var scale = ColorSpace.SrgbToLinear(srgb) / ColorSpace.SrgbToLinear(SurfaceShadingConfig.BiomeTintTextureGray);
        var painted = (byte[])(below ?? gray).Clone();
        for (var i = 0; i < gray.Length; i += 4)
        {
            if (gray[i + 3] == 0) continue;
            for (var c = 0; c < 3; c++)
                painted[i + c] = ColorSpace.LinearToSrgbByte(ColorSpace.SrgbToLinear(gray[i + c] / 255f) * scale[c]);
            painted[i + 3] = 255;
        }
        return painted;
    }

    /// <summary>The atlas tile size: the first plain (non-sheet) texture's size, which every plain tile must share.</summary>
    private static (int Width, int Height) TileSizeOf(List<(string Name, ImageResult Image)> images)
    {
        foreach (var (name, image) in images)
            if (TextureSheetRegistry.TryGet(name) == null && !EdgeSheets.All.Contains(name))
                return (image.Width, image.Height);
        throw new InvalidOperationException("The block textures are all spritesheets: at least one plain tile sets the atlas tile size.");
    }

    /// <summary>The alpha-weighted mean of a top-first sRGB RGBA tile, decoded to linear before averaging.</summary>
    private static Vector3 MeanLinear(byte[] rgba)
    {
        var sum = Vector3.Zero;
        var weight = 0f;
        for (var i = 0; i + 3 < rgba.Length; i += 4)
        {
            var alpha = rgba[i + 3] / 255f;
            if (alpha <= 0f) continue;
            sum += ColorSpace.SrgbToLinear(new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]) / 255f) * alpha;
            weight += alpha;
        }
        return weight > 0f ? sum / weight : Vector3.Zero;
    }

    /// <summary>Whether every texel of an RGBA tile has full alpha.</summary>
    private static bool IsOpaque(byte[] rgba)
    {
        for (var i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != 255) return false;
        return true;
    }

    private static byte QuartersOf(byte[] rgba, int width, int height)
    {
        var quarters = 0;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            if (rgba[(y * width + x) * 4 + 3] != 0)
                quarters |= 1 << (y * 2 / height * 2 + x * 2 / width);
        return (byte)quarters;
    }

    private static void AddLayer(string name, byte[] data, List<byte[]> layers, List<string> names)
    {
        layers.Add(data);
        names.Add(name);
    }

    /// <summary>The atlas name of a spritesheet's layer <paramref name="layer"/> (<see cref="TextureSheet.LayerOf"/>):
    /// the texture's own name for the first, a numbered one after it.</summary>
    public static string SheetLayerName(string texture, int layer) => layer == 0 ? texture : $"{texture}_layer_{layer:000}";

    /// <summary>Copies the tile whose top-left pixel is (<paramref name="left"/>, <paramref name="top"/>) out of a
    /// spritesheet as its own RGBA layer.</summary>
    private static byte[] CropTile(ImageResult sheet, int left, int top, int tileWidth, int tileHeight)
    {
        var rowBytes = tileWidth * 4;
        var sheetRowBytes = sheet.Width * 4;
        var cell = new byte[rowBytes * tileHeight];
        for (var y = 0; y < tileHeight; y++)
        {
            var source = (top + y) * sheetRowBytes + left * 4;
            System.Buffer.BlockCopy(sheet.Data, source, cell, y * rowBytes, rowBytes);
        }
        return cell;
    }

    /// <summary>
    /// Builds the material array that sits index-parallel to the block atlas: slice <c>i</c>
    /// describes the same tile as atlas slice <c>i</c>, so the world shader's existing
    /// <c>fLayer</c> addresses both and no per-block plumbing is needed to find it.
    ///
    /// A tile is described by <c>&lt;folder&gt;/&lt;tile name&gt;.png</c> when that file exists and by a
    /// flat default otherwise, which is why only the handful of reflective tiles need art.
    /// RGB is a tangent-space normal and A is a metallic multiplier, so the default
    /// <c>(128, 128, 255, 255)</c> means "flat, and take the block's metallic as written".
    ///
    /// Must run after <see cref="Build"/>, whose slice order and tile size it mirrors.
    /// </summary>
    /// <returns>The uploaded GL texture handle.</returns>
    public static uint BuildMaterial(GL gl, string folder) =>
        // (128, 128, 255): the tangent-space normal straight out of the face; 255: full metallic multiplier
        BuildParallel(gl, folder, "Material", [128, 128, 255, 255]);

    /// <summary>
    /// Builds the emissive mask array, index-parallel to the block atlas exactly like
    /// <see cref="BuildMaterial"/>: <c>&lt;folder&gt;/&lt;tile name&gt;.png</c>'s red channel is how much of
    /// each texel glows (0 none, 255 all), and a tile with no file there is all white, so a whole-tile
    /// emitter (lava, magma) needs no art. Only tiles a block's <c>emissive</c> lights are ever sampled.
    /// Must run after <see cref="Build"/>.
    /// </summary>
    /// <returns>The uploaded GL texture handle.</returns>
    public static uint BuildEmissive(GL gl, string folder) => BuildParallel(gl, folder, "Emissive", [255, 255, 255, 255]);

    // One data texture per atlas slice, from the folder's file of the same tile name or a solid
    // default texel. Plain RGBA, never sRGB: normals, multipliers and masks are data, not color, and
    // an sRGB decode would bend them.
    private static uint BuildParallel(GL gl, string folder, string kind, byte[] defaultTexel)
    {
        if (LayerCount == 0)
            throw new InvalidOperationException($"Build the block atlas before its {kind.ToLowerInvariant()} array.");

        var sliceBytes = TileWidth * TileHeight * 4;
        var layers = new List<byte[]>(LayerCount);

        foreach (var name in TileNames)
        {
            var path = Path.Combine(folder, name + ".png");
            if (!File.Exists(path))
            {
                var flat = new byte[sliceBytes];
                for (var i = 0; i < sliceBytes; i += 4) defaultTexel.CopyTo(flat, i);
                layers.Add(flat);
                continue;
            }

            var image = ImageFile.Load(path);
            if (image.Width != TileWidth || image.Height != TileHeight)
                throw new InvalidOperationException(
                    $"{kind} texture '{name}.png' is {image.Width}x{image.Height}, expected " +
                    $"{TileWidth}x{TileHeight}: it must match the block tile it describes.");
            layers.Add(image.Data);
        }

        return TextureLoader.UploadArray(gl, layers, TileWidth, TileHeight, sampleMips: true);
    }

    /// <summary>Slice of a block texture, by file name without extension.</summary>
    public static ushort TileOf(string name)
    {
        if (!Tiles.TryGetValue(name, out var tile))
            throw new KeyNotFoundException(
                $"Block texture '{name}.png' is not in the atlas. Add the file to assets/textures/blocks/.");
        return tile;
    }
}
