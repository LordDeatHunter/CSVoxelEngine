using System;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;
using VoxelEngine.Graphics.Vulkan.Shaders;
using Sampler = Silk.NET.Vulkan.Sampler;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// What GL has bound, and the draws, dispatches and clears made with it. A draw records only what changed since the last
/// one: the pass, the pipeline, the dynamic state, the vertex buffers and the pushed descriptors each have a dirty flag.
/// Main thread only.
/// </summary>
internal sealed unsafe class DrawRecorder : IDisposable
{
    private const int MaxUnits = 32;
    private const int MaxStorageBuffers = 16;
    private const int MaxImageUnits = 8;

    [Flags]
    private enum Dirty
    {
        None = 0, Pipeline = 1, Raster = 2, Viewport = 4, Scissor = 8, Vertices = 16, Indices = 32, Textures = 64, Storage = 128,
        Program = 256, All = 511,
    }

    private readonly VulkanDevice _device;
    private readonly CommandStream _stream;
    private readonly VulkanTextures _textures;
    private readonly GraphicsPipelines _pipelines;
    private readonly RenderPasses _passes;
    private readonly VkBuffer _constants;
    private readonly GlBuffer _blankStorage;

    private readonly GlTexture?[] _units2D = new GlTexture?[MaxUnits];
    private readonly GlTexture?[] _unitsArray = new GlTexture?[MaxUnits];
    private readonly GlSampler?[] _samplers = new GlSampler?[MaxUnits];
    private readonly (GlTexture? Texture, int Level)[] _images = new (GlTexture?, int)[MaxImageUnits];
    private readonly GlBuffer?[] _storage = new GlBuffer?[MaxStorageBuffers];

    private Dirty _dirty = Dirty.All;
    private FeedbackLoops _loops;
    private Pipeline _boundPipeline;
    private PrimitiveTopology _boundTopology = (PrimitiveTopology)(-1);
    private IndexType _boundIndexType;
    private VertexLayout? _boundLayout;
    private GlFramebuffer _target;
    private GlProgram? _program;
    private GlVertexArray? _array;

    internal DrawRecorder(VulkanDevice device, CommandStream stream, VulkanBuffers buffers, VulkanTextures textures,
        GraphicsPipelines pipelines, GlFramebuffer window)
    {
        (_device, _stream, _textures, _pipelines, _target) = (device, stream, textures, pipelines, window);
        _passes = new RenderPasses(device, stream, textures);
        buffers.Interrupting += Interrupt;
        buffers.Renamed += () => _dirty |= Dirty.Vertices | Dirty.Indices | Dirty.Storage;
        textures.Interrupting += Interrupt;
        stream.Submitting += () =>
        {
            Interrupt();
            buffers.EndUploads();
            // The next command buffer starts with nothing bound
            _dirty = Dirty.All;
            _boundPipeline = default;
            _boundTopology = (PrimitiveTopology)(-1);
            _boundLayout = null;
        };

        // (0, 0, 0, 1) as floats and as integers: what an attribute without data reads
        var constants = new GlBuffer();
        var values = stackalloc uint[8] { 0, 0, 0, BitConverter.SingleToUInt32Bits(1f), 0, 0, 0, 1 };
        buffers.Allocate(constants, 32, values, false);
        _constants = constants.Handle;
        _blankStorage = new GlBuffer();
        var zeros = stackalloc byte[256];
        new Span<byte>(zeros, 256).Clear();
        buffers.Allocate(_blankStorage, 256, zeros, false);
    }

    internal RenderState State { get; } = new();

    /// <summary>Between a conditional render's begin and end when its query saw nothing: draws and clears do nothing.</summary>
    internal bool Skipping { get; set; }

    internal GlFramebuffer Target
    {
        get => _target;
        set
        {
            if (_target == value) return;
            Interrupt();
            _target = value;
            _dirty |= Dirty.Pipeline | Dirty.Scissor | Dirty.Textures;
        }
    }

    internal GlProgram? Program
    {
        get => _program;
        set
        {
            if (_program == value) return;
            _program = value;
            _dirty |= Dirty.Program | Dirty.Pipeline | Dirty.Vertices | Dirty.Textures | Dirty.Storage;
        }
    }

    internal GlVertexArray? Array
    {
        get => _array;
        set
        {
            if (_array == value) return;
            _array = value;
            _dirty |= Dirty.Vertices | Dirty.Indices | Dirty.Pipeline;
        }
    }

    internal void PipelineChanged() => _dirty |= Dirty.Pipeline;
    internal void RasterChanged() => _dirty |= Dirty.Raster;
    internal void ViewportChanged() => _dirty |= Dirty.Viewport;
    internal void ScissorChanged() => _dirty |= Dirty.Scissor;
    internal void ArrayChanged(GlVertexArray array)
    {
        array.Layouts.Clear();
        if (array == _array) _dirty |= Dirty.Vertices | Dirty.Indices | Dirty.Pipeline;
    }

    /// <summary>The array reads the same layout from another buffer.</summary>
    internal void VerticesChanged(GlVertexArray array)
    {
        if (array == _array) _dirty |= Dirty.Vertices;
    }

    internal void IndicesChanged(GlVertexArray array)
    {
        if (array == _array) _dirty |= Dirty.Indices;
    }

    internal void TexturesChanged() => _dirty |= Dirty.Textures;

    /// <summary>The target's attachments, their size or its draw buffers changed.</summary>
    internal void TargetChanged() => _dirty |= Dirty.Pipeline | Dirty.Scissor | Dirty.Textures;

    internal void BindTexture(int unit, bool array, GlTexture? texture)
    {
        ref var bound = ref (array ? _unitsArray : _units2D)[unit];
        if (bound == texture) return;
        bound = texture;
        _dirty |= Dirty.Textures;
    }

    internal GlTexture? BoundTexture(int unit, bool array) => (array ? _unitsArray : _units2D)[unit];

    internal void BindSampler(int unit, GlSampler? sampler)
    {
        _samplers[unit] = sampler;
        _dirty |= Dirty.Textures;
    }

    internal void BindImage(int unit, GlTexture? texture, int level) => _images[unit] = (texture, level);

    internal void BindStorage(int binding, GlBuffer? buffer)
    {
        if (_storage[binding] == buffer) return;
        _storage[binding] = buffer;
        _dirty |= Dirty.Storage;
    }

    /// <summary>A deleted texture leaves every unit it was bound to.</summary>
    internal void Unbind(GlTexture texture)
    {
        for (var i = 0; i < MaxUnits; i++)
        {
            if (_units2D[i] == texture) _units2D[i] = null;
            if (_unitsArray[i] == texture) _unitsArray[i] = null;
        }
        for (var i = 0; i < MaxImageUnits; i++)
            if (_images[i].Texture == texture) _images[i] = default;
        _dirty |= Dirty.Textures;
    }

    /// <summary>Closes the open pass, doing the clears still owed to the target first: called before anything that may not
    /// run inside a pass, or that reads what the pass drew.</summary>
    internal void Interrupt()
    {
        if (_target.HasPending) _passes.Begin(_target, FeedbackLoops.None);
        _passes.End();
        _dirty |= Dirty.Textures;
    }

    /// <summary><c>glTextureBarrier</c>: later draws of a pass that samples its own target see the earlier ones.</summary>
    internal void TextureBarrier()
    {
        if (_passes.Loops != FeedbackLoops.None) Interrupt();
    }

    /// <summary><c>glClear</c>: a load operation when no pass is open yet, else a clear inside it.</summary>
    internal void Clear(bool color, bool depth, ClearColorValue value)
    {
        if (Skipping) return;
        depth &= State.DepthMask && _target.Depth != null;
        color &= State.ColorMask != 0;
        if (!color && !depth) return;
        var wholeTarget = !State.ScissorTest && (!color || State.ColorMask == PipelineStates.AllColors);
        if (!_passes.IsOpen && wholeTarget)
        {
            for (var i = 0; i < GlFramebuffer.MaxColors; i++)
                if (color && _target.Drawn[i] && _target.Colors[i] != null) _target.PendingColor[i] = value;
            if (depth) _target.PendingDepth = 1f;
            return;
        }

        if (!_passes.IsOpenOn(_target, FeedbackLoops.None)) _passes.Begin(_target, FeedbackLoops.None);
        var clears = stackalloc ClearAttachment[3];
        var count = 0u;
        for (var i = 0; i < GlFramebuffer.MaxColors; i++)
            if (color && _target.Drawn[i] && _target.Colors[i] != null)
                clears[count++] = new ClearAttachment(ImageAspectFlags.ColorBit, (uint)i, new ClearValue(value));
        if (depth) clears[count++] = new ClearAttachment(ImageAspectFlags.DepthBit, 0, new ClearValue(null, new ClearDepthStencilValue(1f, 0)));
        var rect = new ClearRect(ScissorRect(), 0, 1);
        if (count > 0 && rect.Rect.Extent is { Width: > 0, Height: > 0 })
            _device.Vk.CmdClearAttachments(_stream.Main, count, clears, 1, &rect);
    }

    internal void Draw(GLEnum mode, uint first, uint count, uint instances)
    {
        if (count == 0 || instances == 0 || !Prepare(mode)) return;
        _device.Vk.CmdDraw(_stream.Main, count, instances, first, 0);
    }

    internal void DrawIndexed(GLEnum mode, uint count, GLEnum type, ulong offset, uint instances, int baseVertex, uint baseInstance)
    {
        if (count == 0 || instances == 0 || !Prepare(mode) || !BindIndices(type)) return;
        _device.Vk.CmdDrawIndexed(_stream.Main, count, instances, (uint)(offset / (type == GLEnum.UnsignedShort ? 2u : 4u)), baseVertex, baseInstance);
    }

    internal void DrawIndirect(GLEnum mode, GLEnum type, GlBuffer? commands, ulong offset, uint count, uint stride)
    {
        if (count == 0 || commands == null || !Prepare(mode) || !BindIndices(type)) return;
        commands.LastUse = commands.LastMainUse = _stream.Serial;
        _device.Vk.CmdDrawIndexedIndirect(_stream.Main, commands.Handle, offset, count, stride == 0 ? 20 : stride);
    }

    // Everything a draw needs, in the order the parts depend on each other; false when there is nothing to draw into
    private bool Prepare(GLEnum mode)
    {
        if (Skipping || _program is not { IsCompute: false } program || _array is not { } array) return false;
        if (State.Viewport.Width <= 0 || State.Viewport.Height <= 0 || _target.Size.Width == 0) return false;

        if ((_dirty & Dirty.Textures) != 0 || program.UnitsDirty) PrepareTextures(program);
        if (!_passes.IsOpenOn(_target, _loops)) _passes.Begin(_target, _loops);

        var commands = _stream.Main;
        if ((_dirty & Dirty.Pipeline) != 0) BindPipeline(commands, program, array);
        if ((_dirty & (Dirty.Raster | Dirty.Viewport | Dirty.Scissor)) != 0) SetDynamicState(commands);
        var topology = PipelineStates.TopologyOf(mode);
        if (topology != _boundTopology)
        {
            _boundTopology = topology;
            _device.Vk.CmdSetPrimitiveTopology(commands, topology);
        }
        if ((_dirty & Dirty.Vertices) != 0) BindVertices(commands, array);
        PushDescriptors(commands, program, PipelineBindPoint.Graphics);
        _dirty &= Dirty.Indices;
        return true;
    }

    // Gets every texture the program samples ready, which may close the pass, and finds the ones it also draws into
    private void PrepareTextures(GlProgram program)
    {
        _dirty |= Dirty.Textures;
        var before = _loops;
        _loops = FeedbackLoops.None;
        for (var o = 0; o < program.Interface.Opaques.Length; o++)
        {
            var opaque = program.Interface.Opaques[o];
            if (opaque.IsImage) continue;
            for (var i = 0; i < opaque.Count; i++)
            {
                var image = TextureFor(program, o, i).Image!;
                var loop = !program.IsCompute && _target.Holds(image) ? LoopOf(image) : FeedbackLoops.None;
                _loops |= loop;
                image.LastMainUse = _stream.Serial;
                if (loop != FeedbackLoops.None || !ImageBarriers.Needs(image, 0, image.Levels, ImageUse.Sampled)) continue;
                _passes.End();
                ImageBarriers.Transition(_device, _stream.Main, image, 0, image.Levels, ImageUse.Sampled);
            }
        }
        if (_loops != before) _dirty |= Dirty.Pipeline;
    }

    private FeedbackLoops LoopOf(VulkanImage image) =>
        _target.Depth?.Image == image ? FeedbackLoops.Depth
        : _target.Colors[0]?.Image == image ? FeedbackLoops.Color0 : FeedbackLoops.Color1;

    // The texture an opaque's element reads, or a blank of its kind when the unit holds none that fits
    private GlTexture TextureFor(GlProgram program, int opaque, int element)
    {
        var declared = program.Interface.Opaques[opaque];
        var bound = (declared.IsArray ? _unitsArray : _units2D)[program.Units[opaque][element]];
        if (bound?.Image != null) return bound;
        return declared.IsArray ? _textures.BlankArray : declared.IsShadow ? _textures.BlankShadow : _textures.Blank;
    }

    private void BindPipeline(CommandBuffer commands, GlProgram program, GlVertexArray array)
    {
        var layout = _pipelines.Layouts.For(array, program);
        if (layout != _boundLayout)
        {
            _boundLayout = layout;
            _dirty |= Dirty.Vertices;
        }
        var flags = PipelineCreateFlags.None;
        if (_device.HasFeedbackLoops)
        {
            if ((_loops & (FeedbackLoops.Color0 | FeedbackLoops.Color1)) != 0) flags |= PipelineCreateFlags.CreateColorAttachmentFeedbackLoopBitExt;
            if ((_loops & FeedbackLoops.Depth) != 0) flags |= PipelineCreateFlags.CreateDepthStencilAttachmentFeedbackLoopBitExt;
        }
        var key = new PipelineKey(program.Id, layout.Id, GraphicsPipelines.PackBlend(State),
            _target.Drawn[0] ? State.ColorMask : 0, _target.Drawn[1] ? State.ColorMask : 0,
            _target.Colors[0]?.Image?.Format ?? Format.Undefined, _target.Colors[1]?.Image?.Format ?? Format.Undefined,
            _target.Depth?.Image?.Format ?? Format.Undefined, flags);
        var pipeline = _pipelines.PipelineFor(key, program, layout);
        if (pipeline.Handle == _boundPipeline.Handle) return;
        _boundPipeline = pipeline;
        _device.Vk.CmdBindPipeline(commands, PipelineBindPoint.Graphics, pipeline);
    }

    private void SetDynamicState(CommandBuffer commands)
    {
        var vk = _device.Vk;
        if ((_dirty & Dirty.Viewport) != 0)
        {
            var (x, y, width, height) = State.Viewport;
            var viewport = new Viewport(x, y, width, height, State.DepthNear, State.DepthFar);
            vk.CmdSetViewport(commands, 0, 1, &viewport);
        }
        if ((_dirty & Dirty.Scissor) != 0)
        {
            var scissor = ScissorRect();
            vk.CmdSetScissor(commands, 0, 1, &scissor);
        }
        if ((_dirty & Dirty.Raster) == 0) return;
        vk.CmdSetCullMode(commands, PipelineStates.CullOf(State));
        vk.CmdSetDepthTestEnable(commands, State.DepthTest);
        // GL writes no depth with the depth test off
        vk.CmdSetDepthWriteEnable(commands, State.DepthTest && State.DepthMask);
        vk.CmdSetDepthCompareOp(commands, PipelineStates.CompareOf(State.DepthFunc));
        vk.CmdSetDepthBiasEnable(commands, State.PolygonOffset);
        vk.CmdSetDepthBias(commands, State.OffsetUnits, 0f, State.OffsetFactor);
    }

    // The scissor box inside the target, or the whole target
    private Rect2D ScissorRect()
    {
        var (width, height) = _target.Size;
        if (!State.ScissorTest) return new Rect2D(default, new Extent2D(width, height));
        var left = Math.Clamp(State.Scissor.X, 0, (int)width);
        var bottom = Math.Clamp(State.Scissor.Y, 0, (int)height);
        var right = Math.Clamp(State.Scissor.X + State.Scissor.Width, left, (int)width);
        var top = Math.Clamp(State.Scissor.Y + State.Scissor.Height, bottom, (int)height);
        return new Rect2D(new Offset2D(left, bottom), new Extent2D((uint)(right - left), (uint)(top - bottom)));
    }

    private void BindVertices(CommandBuffer commands, GlVertexArray array)
    {
        var sources = _boundLayout!.Sources;
        if (sources.Length == 0) return;
        var buffers = stackalloc VkBuffer[sources.Length];
        var offsets = stackalloc ulong[sources.Length];
        for (var i = 0; i < sources.Length; i++)
        {
            var (attribute, start) = sources[i];
            var buffer = attribute < 0 ? null : array.Attributes[attribute].Buffer;
            // A buffer whose storage is gone reads as the constant
            buffers[i] = buffer is { Handle.Handle: not 0 } ? buffer.Handle : _constants;
            offsets[i] = start;
            if (buffer != null) buffer.LastUse = buffer.LastMainUse = _stream.Serial;
        }
        _device.Vk.CmdBindVertexBuffers(commands, 0, (uint)sources.Length, buffers, offsets);
    }

    private bool BindIndices(GLEnum type)
    {
        if (_array!.Indices is not { Handle.Handle: not 0 } indices) return false;
        var indexType = type == GLEnum.UnsignedShort ? IndexType.Uint16 : IndexType.Uint32;
        if ((_dirty & Dirty.Indices) == 0 && indexType == _boundIndexType) return true;
        _boundIndexType = indexType;
        _dirty &= ~Dirty.Indices;
        indices.LastUse = indices.LastMainUse = _stream.Serial;
        _device.Vk.CmdBindIndexBuffer(_stream.Main, indices.Handle, 0, indexType);
        return true;
    }

    // Pushes the descriptors that changed; after a program change that is all of them. The arrays are written before they
    // are read, and clearing their 3 KB for every draw would cost more than the rest of it.
    [SkipLocalsInit]
    private void PushDescriptors(CommandBuffer commands, GlProgram program, PipelineBindPoint bindPoint)
    {
        var writes = stackalloc WriteDescriptorSet[(int)VulkanDevice.MaxPushDescriptors];
        var images = stackalloc DescriptorImageInfo[(int)VulkanDevice.MaxPushDescriptors];
        var buffers = stackalloc DescriptorBufferInfo[MaxStorageBuffers + 2];
        uint count = 0, imageCount = 0, bufferCount = 0;
        var all = (_dirty & Dirty.Program) != 0;

        if (CopyBlock(program.Values, all, out buffers[bufferCount]))
            writes[count++] = Write(program.Values.Binding, DescriptorType.UniformBuffer, 1, null, &buffers[bufferCount++]);
        if (CopyBlock(program.Arrays, all, out buffers[bufferCount]))
            writes[count++] = Write(program.Arrays.Binding, DescriptorType.UniformBuffer, 1, null, &buffers[bufferCount++]);
        if (all || (_dirty & Dirty.Storage) != 0)
            foreach (var binding in program.Interface.StorageBindings)
            {
                var buffer = _storage[binding] is { Handle.Handle: not 0 } bound ? bound : _blankStorage;
                buffer.LastUse = buffer.LastMainUse = _stream.Serial;
                buffers[bufferCount] = new DescriptorBufferInfo(buffer.Handle, 0, Vk.WholeSize);
                writes[count++] = Write(binding, DescriptorType.StorageBuffer, 1, null, &buffers[bufferCount++]);
            }
        if (all || (_dirty & Dirty.Textures) != 0)
            for (var o = 0; o < program.Interface.Opaques.Length; o++)
            {
                var opaque = program.Interface.Opaques[o];
                var first = &images[imageCount];
                for (var i = 0; i < opaque.Count; i++)
                    images[imageCount++] = opaque.IsImage ? StorageImage(program, o, i) : SampledImage(program, o, i);
                writes[count++] = Write(opaque.Binding, opaque.IsImage ? DescriptorType.StorageImage : DescriptorType.CombinedImageSampler,
                    (uint)opaque.Count, first, null);
            }
        program.UnitsDirty = false;
        if (count > 0) _device.PushDescriptors.CmdPushDescriptorSet(commands, bindPoint, program.Layout, 0, count, writes);
    }

    private static WriteDescriptorSet Write(int binding, DescriptorType type, uint count, DescriptorImageInfo* images, DescriptorBufferInfo* buffer) => new()
    {
        SType = StructureType.WriteDescriptorSet, DstBinding = (uint)binding, DescriptorCount = count, DescriptorType = type,
        PImageInfo = images, PBufferInfo = buffer,
    };

    // Copies a uniform block for the GPU when its values changed; true when its descriptor must be written
    private bool CopyBlock(UniformBlock block, bool always, out DescriptorBufferInfo info)
    {
        info = default;
        var size = block.Bytes.Length;
        var stale = block.Dirty || block.Serial != _stream.Serial;
        if (size == 0 || !stale && !always) return false;
        if (stale)
        {
            var target = _stream.Allocate((ulong)size, Math.Max(16, _device.Properties.Limits.MinUniformBufferOffsetAlignment),
                MemoryUse.Upload, out block.Buffer, out block.Offset);
            block.Bytes.CopyTo(new Span<byte>(target, size));
            block.Serial = _stream.Serial;
            block.Dirty = false;
        }
        info = new DescriptorBufferInfo(block.Buffer, block.Offset, (ulong)size);
        return true;
    }

    private DescriptorImageInfo SampledImage(GlProgram program, int opaque, int element)
    {
        var texture = TextureFor(program, opaque, element);
        var sampler = _samplers[program.Units[opaque][element]] is { } own
            ? own.Sampler.Handle != 0 ? own.Sampler : own.Sampler = _textures.SamplerFor(own.Sampling)
            : texture.Sampler.Handle != 0 ? texture.Sampler : texture.Sampler = _textures.SamplerFor(texture.Sampling);
        var image = texture.Image!;
        var use = !program.IsCompute && _target.Holds(image)
            ? image.Aspect == ImageAspectFlags.DepthBit ? ImageUse.DepthFeedback : ImageUse.ColorFeedback
            : ImageUse.Sampled;
        return new DescriptorImageInfo(sampler, _textures.SampledView(texture), ImageBarriers.LayoutOf(use, _device.HasFeedbackLoops));
    }

    // An array element nothing is bound for repeats the first: the shader never touches it, but the set must be whole
    private DescriptorImageInfo StorageImage(GlProgram program, int opaque, int element)
    {
        var (texture, level) = _images[program.Units[opaque][element]];
        if (texture?.Image == null) (texture, level) = _images[program.Units[opaque][0]];
        if (texture?.Image == null) throw new VulkanException("a compute program ran with no image bound");
        return new DescriptorImageInfo(default, _textures.LevelView(texture, level), ImageLayout.General);
    }

    internal void Dispatch(uint x, uint y, uint z)
    {
        if (_program is not { IsCompute: true } program) return;
        Interrupt();
        PrepareTextures(program);
        for (var o = 0; o < program.Interface.Opaques.Length; o++)
        {
            if (!program.Interface.Opaques[o].IsImage) continue;
            foreach (var unit in program.Units[o])
            {
                if (_images[unit] is not ({ Image: { } image }, var level)) continue;
                ImageBarriers.Transition(_device, _stream.Main, image, level, 1, ImageUse.Storage);
                image.LastMainUse = _stream.Serial;
            }
        }
        var commands = _stream.Main;
        _device.Vk.CmdBindPipeline(commands, PipelineBindPoint.Compute, program.ComputePipeline);
        _dirty |= Dirty.Program;
        PushDescriptors(commands, program, PipelineBindPoint.Compute);
        _device.Vk.CmdDispatch(commands, x, y, z);
        _dirty |= Dirty.Program | Dirty.Textures | Dirty.Storage;
    }

    /// <summary><c>glMemoryBarrier</c> after a compute write: images carry their own barriers, so this is for buffers.</summary>
    internal void MemoryBarrier()
    {
        Interrupt();
        ImageBarriers.Memory(_device, _stream.Main, PipelineStageFlags2.ComputeShaderBit, AccessFlags2.ShaderStorageWriteBit,
            PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryReadBit | AccessFlags2.MemoryWriteBit);
    }

    public void Dispose()
    {
        _device.Vk.DestroyBuffer(_device.Device, _constants, null);
        _device.Vk.DestroyBuffer(_device.Device, _blankStorage.Handle, null);
    }
}
