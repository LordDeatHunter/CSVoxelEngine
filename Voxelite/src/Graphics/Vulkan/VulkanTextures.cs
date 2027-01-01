using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;
using Sampler = Silk.NET.Vulkan.Sampler;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The GL texture and sampler objects: storage, uploads, mipmaps, copies, clears and views. Like the buffers, an upload
/// into an image this submission has not used in call order runs ahead of it. Main thread only.
/// </summary>
internal sealed unsafe class VulkanTextures : IDisposable
{
    private readonly VulkanDevice _device;
    private readonly VulkanMemory _memory;
    private readonly CommandStream _stream;
    private readonly Dictionary<uint, GlTexture> _textures = [];
    private readonly Dictionary<uint, GlSampler> _samplers = [];
    private readonly Dictionary<SamplingState, Sampler> _samplerCache = [];
    private uint _nextTexture = 1, _nextSampler = 1;

    internal VulkanTextures(VulkanDevice device, VulkanMemory memory, CommandStream stream)
    {
        (_device, _memory, _stream) = (device, memory, stream);
        Blank = CreateBlank(false, false);
        BlankArray = CreateBlank(true, false);
        BlankShadow = CreateBlank(false, true);
    }

    /// <summary>Raised before work in call order that may not sit inside a render pass.</summary>
    internal event Action? Interrupting;

    /// <summary>What a sampler with nothing fitting bound reads: one black texel, of the kind the shader declares.</summary>
    internal GlTexture Blank { get; }
    internal GlTexture BlankArray { get; }
    internal GlTexture BlankShadow { get; }

    private GlTexture CreateBlank(bool array, bool shadow)
    {
        var texture = new GlTexture { IsArray = array };
        texture.Sampling.MinFilter = GLEnum.Nearest;
        if (shadow) texture.Sampling.CompareMode = GLEnum.CompareRefToTexture;
        Allocate(texture, shadow ? _device.DepthFormat : Format.R8G8B8A8Unorm, 1, 1, 1, 1);
        Clear(texture, new ClearColorValue(0f, 0f, 0f, 1f), 1f);
        return texture;
    }

    internal uint Create(bool array)
    {
        _textures[_nextTexture] = new GlTexture { IsArray = array };
        return _nextTexture++;
    }

    internal GlTexture? Find(uint name) => name != 0 && _textures.TryGetValue(name, out var texture) ? texture : null;

    internal uint CreateSampler()
    {
        _samplers[_nextSampler] = new GlSampler();
        return _nextSampler++;
    }

    internal GlSampler? FindSampler(uint name) => name != 0 && _samplers.TryGetValue(name, out var sampler) ? sampler : null;

    internal void DeleteSampler(uint name) => _samplers.Remove(name);

    internal GlTexture? Delete(uint name)
    {
        if (!_textures.Remove(name, out var texture)) return null;
        Release(texture);
        return texture;
    }

    internal Format FormatOf(GLEnum internalFormat) => internalFormat switch
    {
        GLEnum.Rgba or GLEnum.Rgba8 => Format.R8G8B8A8Unorm,
        GLEnum.Srgb8Alpha8 => Format.R8G8B8A8Srgb,
        GLEnum.Rgba16f => Format.R16G16B16A16Sfloat,
        GLEnum.R11fG11fB10f => Format.B10G11R11UfloatPack32,
        GLEnum.R8 => Format.R8Unorm,
        GLEnum.R16f => Format.R16Sfloat,
        GLEnum.R32f => Format.R32Sfloat,
        GLEnum.DepthComponent24 or GLEnum.DepthComponent or GLEnum.DepthComponent32f => _device.DepthFormat,
        _ => throw new VulkanException($"texture format {internalFormat} is not mapped to a Vulkan one"),
    };

    private static uint TexelBytes(Format format) => format switch
    {
        Format.R8Unorm => 1,
        Format.R16Sfloat => 2,
        Format.R16G16B16A16Sfloat => 8,
        _ => 4,
    };

    /// <summary>Gives a texture fresh storage, dropping what it had.</summary>
    internal void Allocate(GlTexture texture, Format format, uint width, uint height, int levels, int layers)
    {
        Release(texture);
        var depth = format == _device.DepthFormat;
        var usage = ImageUsageFlags.SampledBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit;
        if (depth) usage |= ImageUsageFlags.DepthStencilAttachmentBit;
        else if (format != Format.R8G8B8A8Srgb) usage |= ImageUsageFlags.ColorAttachmentBit;
        if (format == Format.R32Sfloat) usage |= ImageUsageFlags.StorageBit;
        if (_device.HasFeedbackLoops && (usage & (ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.DepthStencilAttachmentBit)) != 0)
            usage |= ImageUsageFlags.AttachmentFeedbackLoopBitExt;
        var info = new ImageCreateInfo
        {
            SType = StructureType.ImageCreateInfo, ImageType = ImageType.Type2D, Format = format,
            Extent = new Extent3D(width, height, 1), MipLevels = (uint)levels, ArrayLayers = (uint)layers,
            Samples = SampleCountFlags.Count1Bit, Tiling = ImageTiling.Optimal, Usage = usage,
        };
        VulkanException.Check(_device.Vk.CreateImage(_device.Device, &info, null, out var handle), "vkCreateImage");
        _device.Vk.GetImageMemoryRequirements(_device.Device, handle, out var needs);
        var memory = _memory.Allocate(needs, MemoryUse.Device, true);
        VulkanException.Check(_device.Vk.BindImageMemory(_device.Device, handle, memory.Memory, memory.Offset), "vkBindImageMemory");
        texture.Image = new VulkanImage
        {
            Handle = handle, Memory = memory, Format = format, Width = width, Height = height, Levels = levels, Layers = layers,
            Aspect = depth ? ImageAspectFlags.DepthBit : ImageAspectFlags.ColorBit, Uses = new ImageUse[levels],
        };
        texture.BaseLayer = 0;
        texture.Layers = layers;
    }

    /// <summary><c>glTextureView</c>: a texture over some layers of another's image.</summary>
    internal static void ShareImage(GlTexture view, GlTexture source, int firstLayer, int layers)
    {
        view.Image = source.Image;
        view.Image!.Holders++;
        view.IsArray = true;
        view.BaseLayer = source.BaseLayer + firstLayer;
        view.Layers = layers;
    }

    // The command buffer an upload into the image goes to: ahead of the submission unless it was used in it already
    private CommandBuffer UploadsFor(VulkanImage image)
    {
        if (image.LastMainUse != _stream.Serial) return _stream.Uploads;
        Interrupting?.Invoke();
        return _stream.Main;
    }

    /// <summary>Writes a box of texels, tightly packed or with rows padded to <paramref name="rowAlignment"/>.</summary>
    internal void Upload(GlTexture texture, int level, int x, int y, int layer, uint width, uint height, uint layers, void* texels,
        uint rowAlignment)
    {
        if (texture.Image is not { } image) return;
        var texel = TexelBytes(image.Format);
        // Half floats arrive as floats, the one conversion the engine leaves to the driver
        var narrow = image.Format == Format.R16Sfloat;
        var sourceTexel = narrow ? 4 : texel;
        var sourceRow = (width * sourceTexel + rowAlignment - 1) / rowAlignment * rowAlignment;
        var row = width * texel;
        var bytes = (ulong)row * height * layers;
        var staged = _stream.Allocate(bytes, 16, MemoryUse.Staging, out var source, out var offset);
        for (var r = 0u; r < height * layers; r++)
        {
            var from = (byte*)texels + (ulong)r * sourceRow;
            var to = staged + (ulong)r * row;
            if (narrow)
                for (var i = 0; i < width; i++) ((Half*)to)[i] = (Half)((float*)from)[i];
            else
                System.Buffer.MemoryCopy(from, to, row, row);
        }

        var commands = UploadsFor(image);
        ImageBarriers.Transition(_device, commands, image, level, 1, ImageUse.CopyTarget);
        var region = new BufferImageCopy
        {
            BufferOffset = offset,
            ImageSubresource = new ImageSubresourceLayers(image.Aspect, (uint)level, (uint)(texture.BaseLayer + layer), layers),
            ImageOffset = new Offset3D(x, y, 0), ImageExtent = new Extent3D(width, height, 1),
        };
        _device.Vk.CmdCopyBufferToImage(commands, source, image.Handle, ImageLayout.TransferDstOptimal, 1, &region);
        // Left ready to sample, so the first draw that does need not break its pass
        ImageBarriers.Transition(_device, commands, image, level, 1, ImageUse.Sampled);
    }

    /// <summary><c>glGenerateMipmap</c>: every level from the one above, linearly filtered.</summary>
    internal void GenerateMipmaps(GlTexture texture)
    {
        if (texture.Image is not { Levels: > 1 } image) return;
        var commands = UploadsFor(image);
        for (var level = 1; level < image.Levels; level++)
        {
            ImageBarriers.Transition(_device, commands, image, level - 1, 1, ImageUse.CopySource);
            ImageBarriers.Transition(_device, commands, image, level, 1, ImageUse.CopyTarget, discard: true);
            var (fromWidth, fromHeight) = image.SizeOf(level - 1);
            var (width, height) = image.SizeOf(level);
            var blit = new ImageBlit
            {
                SrcSubresource = new ImageSubresourceLayers(image.Aspect, (uint)level - 1, 0, (uint)image.Layers),
                DstSubresource = new ImageSubresourceLayers(image.Aspect, (uint)level, 0, (uint)image.Layers),
            };
            blit.SrcOffsets[1] = new Offset3D((int)fromWidth, (int)fromHeight, 1);
            blit.DstOffsets[1] = new Offset3D((int)width, (int)height, 1);
            _device.Vk.CmdBlitImage(commands, image.Handle, ImageLayout.TransferSrcOptimal, image.Handle, ImageLayout.TransferDstOptimal,
                1, &blit, Filter.Linear);
        }
        ImageBarriers.Transition(_device, commands, image, 0, image.Levels, ImageUse.Sampled);
    }

    /// <summary><c>glCopyTexSubImage2D</c>: a corner of one image into the same place of another of its format.</summary>
    internal void Copy(VulkanImage from, int fromLevel, GlTexture texture, uint width, uint height)
    {
        if (texture.Image is not { } to) return;
        Interrupting?.Invoke();
        var commands = _stream.Main;
        ImageBarriers.Transition(_device, commands, from, fromLevel, 1, ImageUse.CopySource);
        ImageBarriers.Transition(_device, commands, to, 0, 1, ImageUse.CopyTarget, discard: width == to.Width && height == to.Height);
        var region = new ImageCopy
        {
            SrcSubresource = new ImageSubresourceLayers(from.Aspect, (uint)fromLevel, 0, 1),
            DstSubresource = new ImageSubresourceLayers(to.Aspect, 0, (uint)texture.BaseLayer, 1),
            Extent = new Extent3D(width, height, 1),
        };
        _device.Vk.CmdCopyImage(commands, from.Handle, ImageLayout.TransferSrcOptimal, to.Handle, ImageLayout.TransferDstOptimal, 1, &region);
        ImageBarriers.Transition(_device, commands, to, 0, 1, ImageUse.Sampled);
        from.LastMainUse = to.LastMainUse = _stream.Serial;
    }

    /// <summary>Readies the window's color image for the present's blit.</summary>
    internal void PrepareCopy(VulkanImage image)
    {
        Interrupting?.Invoke();
        ImageBarriers.Transition(_device, _stream.Main, image, 0, 1, ImageUse.CopySource);
        image.LastMainUse = _stream.Serial;
    }

    /// <summary><c>glClearTexImage</c> of the whole first level.</summary>
    internal void Clear(GlTexture texture, ClearColorValue color, float depth)
    {
        if (texture.Image is not { } image) return;
        Interrupting?.Invoke();
        ImageBarriers.Transition(_device, _stream.Main, image, 0, 1, ImageUse.CopyTarget, discard: true);
        var range = new ImageSubresourceRange(image.Aspect, 0, 1, 0, (uint)image.Layers);
        if (image.Aspect == ImageAspectFlags.DepthBit)
        {
            var value = new ClearDepthStencilValue(depth, 0);
            _device.Vk.CmdClearDepthStencilImage(_stream.Main, image.Handle, ImageLayout.TransferDstOptimal, &value, 1, &range);
        }
        else
        {
            _device.Vk.CmdClearColorImage(_stream.Main, image.Handle, ImageLayout.TransferDstOptimal, &color, 1, &range);
        }
        ImageBarriers.Transition(_device, _stream.Main, image, 0, 1, ImageUse.Sampled);
        image.LastMainUse = _stream.Serial;
    }

    /// <summary>Reads a corner of an RGBA8 image back, waiting for the GPU (<c>glReadPixels</c>).</summary>
    internal void Read(VulkanImage image, int level, int x, int y, uint width, uint height, void* pixels)
    {
        if (TexelBytes(image.Format) != 4) throw new VulkanException($"cannot read {image.Format} pixels back");
        Interrupting?.Invoke();
        var bytes = (ulong)width * height * 4;
        var mapped = _stream.Allocate(bytes, 16, MemoryUse.Readback, out var buffer, out var offset);
        ImageBarriers.Transition(_device, _stream.Main, image, level, 1, ImageUse.CopySource);
        var region = new BufferImageCopy
        {
            BufferOffset = offset, ImageSubresource = new ImageSubresourceLayers(image.Aspect, (uint)level, 0, 1),
            ImageOffset = new Offset3D(x, y, 0), ImageExtent = new Extent3D(width, height, 1),
        };
        _device.Vk.CmdCopyImageToBuffer(_stream.Main, image.Handle, ImageLayout.TransferSrcOptimal, buffer, 1, &region);
        ImageBarriers.Memory(_device, _stream.Main, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit,
            PipelineStageFlags2.HostBit, AccessFlags2.HostReadBit);
        image.LastMainUse = _stream.Serial;
        // The arena is reused only by a later recording, so what the wait finds there stays until the copy below
        _stream.Wait(_stream.Serial);
        System.Buffer.MemoryCopy(mapped, pixels, bytes, bytes);
    }

    internal ImageView SampledView(GlTexture texture)
    {
        if (texture.SampledView.Handle == 0)
            texture.SampledView = CreateView(texture, 0, texture.Image!.Levels, texture.IsArray);
        return texture.SampledView;
    }

    /// <summary>The view of one level and its first layer, for an attachment or a storage image.</summary>
    internal ImageView LevelView(GlTexture texture, int level)
    {
        if (texture.LevelViews.TryGetValue(level, out var view)) return view;
        return texture.LevelViews[level] = CreateView(texture, level, 1, false);
    }

    private ImageView CreateView(GlTexture texture, int level, int levels, bool array)
    {
        var image = texture.Image!;
        var info = new ImageViewCreateInfo
        {
            SType = StructureType.ImageViewCreateInfo, Image = image.Handle, Format = image.Format,
            ViewType = array ? ImageViewType.Type2DArray : ImageViewType.Type2D,
            SubresourceRange = new ImageSubresourceRange(image.Aspect, (uint)level, (uint)levels, (uint)texture.BaseLayer,
                array ? (uint)texture.Layers : 1),
        };
        VulkanException.Check(_device.Vk.CreateImageView(_device.Device, &info, null, out var view), "vkCreateImageView");
        return view;
    }

    /// <summary>The Vulkan sampler for a GL sampling state; equal states share one.</summary>
    internal Sampler SamplerFor(in SamplingState state)
    {
        if (_samplerCache.TryGetValue(state, out var sampler)) return sampler;
        var mips = state.MinFilter is not (GLEnum.Nearest or GLEnum.Linear);
        var linearMin = state.MinFilter is GLEnum.Linear or GLEnum.LinearMipmapNearest or GLEnum.LinearMipmapLinear;
        var linearMips = state.MinFilter is GLEnum.NearestMipmapLinear or GLEnum.LinearMipmapLinear;
        var anisotropy = Math.Min(state.Anisotropy, _device.Properties.Limits.MaxSamplerAnisotropy);
        var info = new SamplerCreateInfo
        {
            SType = StructureType.SamplerCreateInfo,
            MinFilter = linearMin ? Filter.Linear : Filter.Nearest,
            MagFilter = state.MagFilter == GLEnum.Linear ? Filter.Linear : Filter.Nearest,
            MipmapMode = linearMips ? SamplerMipmapMode.Linear : SamplerMipmapMode.Nearest,
            AddressModeU = WrapOf(state.WrapS), AddressModeV = WrapOf(state.WrapT), AddressModeW = SamplerAddressMode.ClampToEdge,
            AnisotropyEnable = anisotropy > 1f, MaxAnisotropy = Math.Max(1f, anisotropy),
            CompareEnable = state.CompareMode == GLEnum.CompareRefToTexture, CompareOp = PipelineStates.CompareOf(state.CompareFunc),
            // A quarter level is what the specification gives for a GL filter that ignores the mipmaps
            MaxLod = mips ? state.MaxLevel : 0.25f,
            BorderColor = state.WhiteBorder ? BorderColor.FloatOpaqueWhite : BorderColor.FloatTransparentBlack,
        };
        VulkanException.Check(_device.Vk.CreateSampler(_device.Device, &info, null, out sampler), "vkCreateSampler");
        return _samplerCache[state] = sampler;
    }

    private static SamplerAddressMode WrapOf(GLEnum wrap) => wrap switch
    {
        GLEnum.ClampToEdge => SamplerAddressMode.ClampToEdge,
        GLEnum.ClampToBorder => SamplerAddressMode.ClampToBorder,
        GLEnum.MirroredRepeat => SamplerAddressMode.MirroredRepeat,
        _ => SamplerAddressMode.Repeat,
    };

    private void Release(GlTexture texture)
    {
        if (texture.Image is not { } image) return;
        List<ImageView> views = [.. texture.LevelViews.Values];
        if (texture.SampledView.Handle != 0) views.Add(texture.SampledView);
        texture.LevelViews.Clear();
        texture.SampledView = default;
        texture.Image = null;
        var last = --image.Holders == 0;
        _stream.Retire(() =>
        {
            foreach (var view in views) _device.Vk.DestroyImageView(_device.Device, view, null);
            if (!last) return;
            _device.Vk.DestroyImage(_device.Device, image.Handle, null);
            _memory.Free(image.Memory);
        });
    }

    /// <summary>Drops the storage of a texture the caller owns outside the GL names (the window's own targets).</summary>
    internal void ReleaseStorage(GlTexture texture) => Release(texture);

    public void Dispose()
    {
        foreach (var texture in _textures.Values) Release(texture);
        Release(Blank);
        Release(BlankArray);
        Release(BlankShadow);
        foreach (var sampler in _samplerCache.Values) _device.Vk.DestroySampler(_device.Device, sampler, null);
    }
}
