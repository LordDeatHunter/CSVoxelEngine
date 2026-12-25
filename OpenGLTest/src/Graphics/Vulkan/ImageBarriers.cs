using System;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>What an image level is used for; each use has one layout and one set of stages (<see cref="ImageBarriers"/>).</summary>
internal enum ImageUse : byte
{
    Undefined,
    /// <summary>Sampled by any shader stage.</summary>
    Sampled,
    /// <summary>Read or written by a compute shader.</summary>
    Storage,
    Color,
    Depth,
    /// <summary>Drawn into and sampled by the same draws.</summary>
    ColorFeedback,
    DepthFeedback,
    CopySource,
    CopyTarget,
}

/// <summary>
/// Turns the order OpenGL promises into image barriers: a level's last use is kept on the image, and asking for the next
/// one (<see cref="Transition"/>) emits a barrier when the layout changes or either use writes. Barriers may not sit
/// inside a render pass, so a caller asks <see cref="Needs"/> first.
/// </summary>
internal static unsafe class ImageBarriers
{
    private readonly record struct Access(ImageLayout Layout, PipelineStageFlags2 Stages, AccessFlags2 Accesses, bool Writes);

    private const PipelineStageFlags2 Shaders =
        PipelineStageFlags2.VertexShaderBit | PipelineStageFlags2.FragmentShaderBit | PipelineStageFlags2.ComputeShaderBit;
    private const PipelineStageFlags2 DepthTests =
        PipelineStageFlags2.EarlyFragmentTestsBit | PipelineStageFlags2.LateFragmentTestsBit;

    private static Access Of(ImageUse use, bool feedbackLoops) => use switch
    {
        ImageUse.Sampled => new(ImageLayout.ShaderReadOnlyOptimal, Shaders, AccessFlags2.ShaderSampledReadBit, false),
        ImageUse.Storage => new(ImageLayout.General, PipelineStageFlags2.ComputeShaderBit,
            AccessFlags2.ShaderStorageReadBit | AccessFlags2.ShaderStorageWriteBit, true),
        ImageUse.Color => new(ImageLayout.ColorAttachmentOptimal, PipelineStageFlags2.ColorAttachmentOutputBit,
            AccessFlags2.ColorAttachmentReadBit | AccessFlags2.ColorAttachmentWriteBit, true),
        ImageUse.Depth => new(ImageLayout.DepthStencilAttachmentOptimal, DepthTests,
            AccessFlags2.DepthStencilAttachmentReadBit | AccessFlags2.DepthStencilAttachmentWriteBit, true),
        ImageUse.ColorFeedback => new(feedbackLoops ? ImageLayout.AttachmentFeedbackLoopOptimalExt : ImageLayout.General,
            PipelineStageFlags2.ColorAttachmentOutputBit | PipelineStageFlags2.FragmentShaderBit,
            AccessFlags2.ColorAttachmentReadBit | AccessFlags2.ColorAttachmentWriteBit | AccessFlags2.ShaderSampledReadBit, true),
        ImageUse.DepthFeedback => new(feedbackLoops ? ImageLayout.AttachmentFeedbackLoopOptimalExt : ImageLayout.General,
            DepthTests | PipelineStageFlags2.FragmentShaderBit,
            AccessFlags2.DepthStencilAttachmentReadBit | AccessFlags2.DepthStencilAttachmentWriteBit | AccessFlags2.ShaderSampledReadBit, true),
        ImageUse.CopySource => new(ImageLayout.TransferSrcOptimal, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferReadBit, false),
        ImageUse.CopyTarget => new(ImageLayout.TransferDstOptimal, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit, true),
        _ => new(ImageLayout.Undefined, PipelineStageFlags2.None, AccessFlags2.None, false),
    };

    internal static ImageLayout LayoutOf(ImageUse use, bool feedbackLoops) => Of(use, feedbackLoops).Layout;

    /// <summary>Whether the levels are not ready for <paramref name="use"/>. An attachment stays ready while its pass runs.</summary>
    internal static bool Needs(VulkanImage image, int firstLevel, int levels, ImageUse use)
    {
        for (var level = firstLevel; level < firstLevel + levels; level++)
            if (image.Uses[level] != use) return true;
        return false;
    }

    /// <summary>Makes the levels ready for <paramref name="use"/>, after everything that used them before.
    /// <paramref name="discard"/> drops what they held.</summary>
    internal static void Transition(VulkanDevice device, CommandBuffer commands, VulkanImage image, int firstLevel, int levels,
        ImageUse use, bool discard = false)
    {
        var barriers = stackalloc ImageMemoryBarrier2[levels];
        var count = 0u;
        var next = Of(use, device.HasFeedbackLoops);
        for (var level = firstLevel; level < firstLevel + levels; level++)
        {
            var last = Of(image.Uses[level], device.HasFeedbackLoops);
            if (image.Uses[level] == use && !next.Writes) continue;
            // A run of levels in the same state shares one barrier
            if (count > 0 && level > firstLevel && image.Uses[level] == image.Previous
                && barriers[count - 1].SubresourceRange.BaseMipLevel + barriers[count - 1].SubresourceRange.LevelCount == level)
            {
                barriers[count - 1].SubresourceRange.LevelCount++;
                image.Uses[level] = use;
                continue;
            }
            image.Previous = image.Uses[level];
            barriers[count++] = new ImageMemoryBarrier2
            {
                SType = StructureType.ImageMemoryBarrier2,
                SrcStageMask = last.Stages, SrcAccessMask = last.Writes ? last.Accesses : AccessFlags2.None,
                DstStageMask = next.Stages, DstAccessMask = next.Accesses,
                OldLayout = discard ? ImageLayout.Undefined : last.Layout, NewLayout = next.Layout,
                SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored,
                Image = image.Handle, SubresourceRange = new ImageSubresourceRange(image.Aspect, (uint)level, 1, 0, Vk.RemainingArrayLayers),
            };
            image.Uses[level] = use;
        }
        if (count == 0) return;
        var info = new DependencyInfo { SType = StructureType.DependencyInfo, ImageMemoryBarrierCount = count, PImageMemoryBarriers = barriers };
        device.Vk.CmdPipelineBarrier2(commands, &info);
    }

    /// <summary>One barrier over all memory, for buffers.</summary>
    internal static void Memory(VulkanDevice device, CommandBuffer commands, PipelineStageFlags2 from, AccessFlags2 written,
        PipelineStageFlags2 to, AccessFlags2 read)
    {
        var barrier = new MemoryBarrier2
        {
            SType = StructureType.MemoryBarrier2, SrcStageMask = from, SrcAccessMask = written, DstStageMask = to, DstAccessMask = read,
        };
        var info = new DependencyInfo { SType = StructureType.DependencyInfo, MemoryBarrierCount = 1, PMemoryBarriers = &barrier };
        device.Vk.CmdPipelineBarrier2(commands, &info);
    }
}
