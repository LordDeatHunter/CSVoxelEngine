using System;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>Which attachments of a pass its draws also sample.</summary>
[Flags]
internal enum FeedbackLoops : byte { None = 0, Color0 = 1, Color1 = 2, Depth = 4 }

/// <summary>
/// The dynamic rendering passes: opened by the first draw into a framebuffer, closed by whatever cannot run inside one,
/// with the clears asked for in between folded into the load. Main thread only.
/// </summary>
internal sealed unsafe class RenderPasses(VulkanDevice device, CommandStream stream, VulkanTextures textures)
{
    private GlFramebuffer? _open;

    /// <summary>The loops the open pass was begun with.</summary>
    internal FeedbackLoops Loops { get; private set; }

    internal bool IsOpen => _open != null;

    internal bool IsOpenOn(GlFramebuffer target, FeedbackLoops loops) => _open == target && (Loops & loops) == loops;

    internal void Begin(GlFramebuffer target, FeedbackLoops loops)
    {
        End();
        var commands = stream.Main;
        var colors = stackalloc RenderingAttachmentInfo[GlFramebuffer.MaxColors];
        var colorCount = 0u;
        for (var i = 0; i < GlFramebuffer.MaxColors; i++)
        {
            colors[i] = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo };
            if (target.Colors[i] is not { Image: { } image } texture) continue;
            var loops1 = (loops & (FeedbackLoops)(1 << i)) != 0;
            colors[i] = Attach(commands, texture, image, target.ColorLevels[i], loops1 ? ImageUse.ColorFeedback : ImageUse.Color);
            if (target.PendingColor[i] is { } clear)
            {
                colors[i].LoadOp = AttachmentLoadOp.Clear;
                colors[i].ClearValue.Color = clear;
                target.PendingColor[i] = null;
            }
            colorCount = (uint)i + 1;
        }

        var depth = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo };
        if (target.Depth is { Image: { } depthImage } depthTexture)
        {
            depth = Attach(commands, depthTexture, depthImage, 0,
                (loops & FeedbackLoops.Depth) != 0 ? ImageUse.DepthFeedback : ImageUse.Depth);
            if (target.PendingDepth is { } clear)
            {
                depth.LoadOp = AttachmentLoadOp.Clear;
                depth.ClearValue.DepthStencil = new ClearDepthStencilValue(clear, 0);
            }
        }
        target.PendingDepth = null;

        var (width, height) = target.Size;
        var info = new RenderingInfo
        {
            SType = StructureType.RenderingInfo, RenderArea = new Rect2D(default, new Extent2D(width, height)), LayerCount = 1,
            ColorAttachmentCount = colorCount, PColorAttachments = colors, PDepthAttachment = target.Depth?.Image != null ? &depth : null,
        };
        device.Vk.CmdBeginRendering(commands, &info);
        (_open, Loops) = (target, loops);
    }

    private RenderingAttachmentInfo Attach(CommandBuffer commands, GlTexture texture, VulkanImage image, int level, ImageUse use)
    {
        var fresh = image.Uses[level] == ImageUse.Undefined;
        ImageBarriers.Transition(device, commands, image, level, 1, use);
        image.LastMainUse = stream.Serial;
        return new RenderingAttachmentInfo
        {
            SType = StructureType.RenderingAttachmentInfo, ImageView = textures.LevelView(texture, level),
            ImageLayout = ImageBarriers.LayoutOf(use, device.HasFeedbackLoops),
            LoadOp = fresh ? AttachmentLoadOp.DontCare : AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store,
        };
    }

    internal void End()
    {
        if (_open == null) return;
        device.Vk.CmdEndRendering(stream.Main);
        _open = null;
        Loops = FeedbackLoops.None;
    }
}
