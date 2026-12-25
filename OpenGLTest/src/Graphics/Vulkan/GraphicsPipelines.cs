using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using BlendFactor = Silk.NET.Vulkan.BlendFactor;
using DynamicState = Silk.NET.Vulkan.DynamicState;
using PolygonMode = Silk.NET.Vulkan.PolygonMode;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>Everything a pipeline is built for; what is not here (viewport, culling, depth state, depth bias) is set while
/// recording.</summary>
internal readonly record struct PipelineKey(int Program, int VertexLayout, uint Blend, ColorComponentFlags Mask0,
    ColorComponentFlags Mask1, Format Color0, Format Color1, Format Depth, PipelineCreateFlags Loops);

/// <summary>
/// The graphics pipelines, made the first time a combination of program, vertex layout, blending and target formats is
/// drawn with and kept for good. Vulkan's own pipeline cache is saved on disk, so only the first launch compiles them from
/// scratch, and the ones a program will need are built ahead on worker threads (<see cref="Warm"/>). Main thread only.
/// </summary>
internal sealed unsafe class GraphicsPipelines : IDisposable
{
    private readonly VulkanDevice _device;
    private readonly string _cachePath;
    private readonly PipelineCache _cache;
    private readonly Dictionary<PipelineKey, Pipeline> _pipelines = [];
    private readonly Dictionary<PipelineKey, Task<Pipeline>> _warming = [];
    private readonly PipelineArchive _archive;

    private static readonly RenderState AlphaBlending = new()
    {
        Blend = true, BlendSrcRgb = GLEnum.SrcAlpha, BlendDstRgb = GLEnum.OneMinusSrcAlpha,
        BlendSrcAlpha = GLEnum.SrcAlpha, BlendDstAlpha = GLEnum.OneMinusSrcAlpha,
    };

    internal GraphicsPipelines(VulkanDevice device, string cacheFolder)
    {
        _device = device;
        _archive = new PipelineArchive(Path.Combine(cacheFolder, "pipelines.json"));
        _cachePath = Path.Combine(cacheFolder, "pipelines.bin");
        byte[] saved = [];
        try
        {
            if (File.Exists(_cachePath)) saved = File.ReadAllBytes(_cachePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Start without it
        }
        // The driver checks the header itself and ignores data of another GPU or version
        fixed (byte* data = saved)
        {
            var info = new PipelineCacheCreateInfo { SType = StructureType.PipelineCacheCreateInfo, InitialDataSize = (nuint)saved.Length, PInitialData = data };
            VulkanException.Check(device.Vk.CreatePipelineCache(device.Device, &info, null, out _cache), "vkCreatePipelineCache");
        }
    }

    internal VertexLayouts Layouts { get; } = new();

    /// <summary>The blend state of a key: 0 when off, else a bit and the four factors.</summary>
    internal static uint PackBlend(RenderState state) => !state.Blend ? 0 : 1u << 31
        | (uint)PipelineStates.BlendOf(state.BlendSrcRgb) | (uint)PipelineStates.BlendOf(state.BlendDstRgb) << 5
        | (uint)PipelineStates.BlendOf(state.BlendSrcAlpha) << 10 | (uint)PipelineStates.BlendOf(state.BlendDstAlpha) << 15;

    /// <summary>Starts building, on worker threads, what a program just linked will be drawn with: the pipelines of earlier
    /// runs, or for a program never seen the two setups the slow world shaders are used in.</summary>
    internal void Warm(GlProgram program)
    {
        var known = _archive.For(program, Layouts).ToArray();
        if (known.Length == 0) known = Guesses(program);
        foreach (var (key, layout) in known)
            if (!_pipelines.ContainsKey(key) && !_warming.ContainsKey(key))
                _warming[key] = Task.Run(() => Create(key, program, layout));
    }

    // The driver compiles per shader and target formats, so a stand-in vertex layout warms it as well as the real one
    private (PipelineKey, VertexLayout)[] Guesses(GlProgram program)
    {
        var layout = Layouts.Constant(program);
        const Format scene = Format.R16G16B16A16Sfloat;
        var frame = new PipelineKey(program.Id, layout.Id, PackBlend(AlphaBlending), PipelineStates.AllColors, PipelineStates.AllColors,
            scene, Format.B10G11R11UfloatPack32, _device.DepthFormat, 0);
        var mirror = frame with { Blend = 0, Mask1 = 0, Color1 = Format.Undefined };
        return [(frame, layout), (mirror, layout)];
    }

    internal Pipeline PipelineFor(in PipelineKey key, GlProgram program, VertexLayout layout)
    {
        if (_pipelines.TryGetValue(key, out var pipeline)) return pipeline;
        pipeline = _warming.Remove(key, out var warmed) ? warmed.GetAwaiter().GetResult() : Create(key, program, layout);
        _archive.Add(program, key, layout);
        return _pipelines[key] = pipeline;
    }

    // Runs on worker threads too: everything it touches is fixed once the program is linked, and the cache locks itself
    private Pipeline Create(in PipelineKey key, GlProgram program, VertexLayout layout)
    {
        var blends = stackalloc PipelineColorBlendAttachmentState[2];
        blends[0] = BlendState(key.Blend, key.Mask0);
        blends[1] = BlendState(key.Blend, key.Mask1);
        var formats = stackalloc Format[2] { key.Color0, key.Color1 };
        var colors = key.Color1 != Format.Undefined ? 2u : key.Color0 != Format.Undefined ? 1u : 0u;
        var dynamics = stackalloc DynamicState[]
        {
            DynamicState.Viewport, DynamicState.Scissor, DynamicState.DepthBias, DynamicState.DepthBiasEnable, DynamicState.CullMode,
            DynamicState.DepthTestEnable, DynamicState.DepthWriteEnable, DynamicState.DepthCompareOp, DynamicState.PrimitiveTopology,
        };

        fixed (byte* entry = "main\0"u8)
        fixed (VertexInputBindingDescription* bindings = layout.Bindings)
        fixed (VertexInputAttributeDescription* attributes = layout.Attributes)
        {
            var stages = stackalloc PipelineShaderStageCreateInfo[2];
            stages[0] = new PipelineShaderStageCreateInfo
            {
                SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.VertexBit, Module = program.Modules[0], PName = entry,
            };
            stages[1] = stages[0] with { Stage = ShaderStageFlags.FragmentBit, Module = program.Modules[1] };
            var input = new PipelineVertexInputStateCreateInfo
            {
                SType = StructureType.PipelineVertexInputStateCreateInfo,
                VertexBindingDescriptionCount = (uint)layout.Bindings.Length, PVertexBindingDescriptions = bindings,
                VertexAttributeDescriptionCount = (uint)layout.Attributes.Length, PVertexAttributeDescriptions = attributes,
            };
            var assembly = new PipelineInputAssemblyStateCreateInfo
            {
                SType = StructureType.PipelineInputAssemblyStateCreateInfo, Topology = PrimitiveTopology.TriangleList,
            };
            var viewport = new PipelineViewportStateCreateInfo { SType = StructureType.PipelineViewportStateCreateInfo, ViewportCount = 1, ScissorCount = 1 };
            // Row 0 of every target is OpenGL's bottom row, so nothing is flipped until the present, and a triangle that is
            // counter-clockwise with y up is clockwise with y down
            var raster = new PipelineRasterizationStateCreateInfo
            {
                SType = StructureType.PipelineRasterizationStateCreateInfo, PolygonMode = PolygonMode.Fill, FrontFace = FrontFace.Clockwise, LineWidth = 1f,
            };
            var samples = new PipelineMultisampleStateCreateInfo
            {
                SType = StructureType.PipelineMultisampleStateCreateInfo, RasterizationSamples = SampleCountFlags.Count1Bit,
            };
            var depth = new PipelineDepthStencilStateCreateInfo { SType = StructureType.PipelineDepthStencilStateCreateInfo };
            var blend = new PipelineColorBlendStateCreateInfo
            {
                SType = StructureType.PipelineColorBlendStateCreateInfo, AttachmentCount = colors, PAttachments = blends,
            };
            var dynamic = new PipelineDynamicStateCreateInfo
            {
                SType = StructureType.PipelineDynamicStateCreateInfo, DynamicStateCount = 9, PDynamicStates = dynamics,
            };
            var targets = new PipelineRenderingCreateInfo
            {
                SType = StructureType.PipelineRenderingCreateInfo, ColorAttachmentCount = colors, PColorAttachmentFormats = formats,
                DepthAttachmentFormat = key.Depth,
            };
            var info = new GraphicsPipelineCreateInfo
            {
                SType = StructureType.GraphicsPipelineCreateInfo, PNext = &targets, Flags = key.Loops, StageCount = 2, PStages = stages,
                PVertexInputState = &input, PInputAssemblyState = &assembly, PViewportState = &viewport, PRasterizationState = &raster,
                PMultisampleState = &samples, PDepthStencilState = &depth, PColorBlendState = &blend, PDynamicState = &dynamic,
                Layout = program.Layout,
            };
            VulkanException.Check(_device.Vk.CreateGraphicsPipelines(_device.Device, _cache, 1, &info, null, out var pipeline), "vkCreateGraphicsPipelines");
            return pipeline;
        }
    }

    private static PipelineColorBlendAttachmentState BlendState(uint blend, ColorComponentFlags mask) => new()
    {
        BlendEnable = blend != 0,
        SrcColorBlendFactor = (BlendFactor)(blend & 31), DstColorBlendFactor = (BlendFactor)(blend >> 5 & 31),
        SrcAlphaBlendFactor = (BlendFactor)(blend >> 10 & 31), DstAlphaBlendFactor = (BlendFactor)(blend >> 15 & 31),
        ColorBlendOp = BlendOp.Add, AlphaBlendOp = BlendOp.Add, ColorWriteMask = mask,
    };

    /// <summary>Drops the pipelines of a deleted program.</summary>
    internal void Forget(int program, CommandStream stream)
    {
        foreach (var key in _warming.Keys.Where(k => k.Program == program).ToArray())
            if (_warming.Remove(key, out var warmed)) _pipelines[key] = warmed.GetAwaiter().GetResult();
        foreach (var (key, pipeline) in _pipelines.Where(p => p.Key.Program == program).ToArray())
        {
            _pipelines.Remove(key);
            stream.Retire(() => _device.Vk.DestroyPipeline(_device.Device, pipeline, null));
        }
    }

    private void Save()
    {
        nuint size = 0;
        _device.Vk.GetPipelineCacheData(_device.Device, _cache, &size, null);
        if (size == 0) return;
        var data = new byte[size];
        fixed (byte* first = data)
            if (_device.Vk.GetPipelineCacheData(_device.Device, _cache, &size, first) != Result.Success) return;
        try
        {
            File.WriteAllBytes(_cachePath, data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.WriteLine($"Vulkan pipeline cache not written ({e.Message})");
        }
    }

    public void Dispose()
    {
        foreach (var warmed in _warming.Values) _device.Vk.DestroyPipeline(_device.Device, warmed.GetAwaiter().GetResult(), null);
        Save();
        _archive.Save();
        foreach (var pipeline in _pipelines.Values) _device.Vk.DestroyPipeline(_device.Device, pipeline, null);
        _device.Vk.DestroyPipelineCache(_device.Device, _cache, null);
    }
}
