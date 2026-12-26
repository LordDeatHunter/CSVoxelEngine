using System;
using System.Collections.Generic;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using VoxelEngine.Graphics.Vulkan.Objects;
using VoxelEngine.Graphics.Vulkan.Shaders;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The Vulkan instance, the picked GPU and its one queue, which does graphics, compute, transfers and presents. Needs
/// Vulkan 1.3 (dynamic rendering, synchronization2, timeline semaphores) and push descriptors; attachment feedback loops
/// and sparse buffers are used when the GPU has them. <see cref="Unsupported"/> answers whether this machine can run it
/// before a window exists. Main thread only.
/// </summary>
internal sealed unsafe class VulkanDevice : IDisposable
{
    private const string PushDescriptorExtension = "VK_KHR_push_descriptor";
    private const string SwapchainExtension = "VK_KHR_swapchain";
    private const string FeedbackLoopExtension = "VK_EXT_attachment_feedback_loop_layout";
    private const string PortabilityEnumerationExtension = "VK_KHR_portability_enumeration";
    private const string PortabilitySubsetExtension = "VK_KHR_portability_subset";

    /// <summary>Descriptors one program may use, the least a push descriptor implementation offers.</summary>
    internal const uint MaxPushDescriptors = 32;

    private readonly Instance _instance;
    private readonly KhrSurface? _surfaces;
    private Queue _queue;

    private VulkanDevice(Vk vk, Instance instance, Func<Instance, SurfaceKHR>? createSurface)
    {
        Vk = vk;
        _instance = instance;
        if (createSurface != null)
        {
            if (!vk.TryGetInstanceExtension(instance, out _surfaces)) throw new VulkanException("VK_KHR_surface is missing");
            Surface = createSurface(instance);
        }
        (Physical, QueueFamily) = Pick();
        vk.GetPhysicalDeviceProperties(Physical, out var properties);
        Properties = properties;
        Name = SilkMarshal.PtrToString((nint)properties.DeviceName) ?? "Vulkan device";
        vk.GetPhysicalDeviceMemoryProperties(Physical, out var memory);
        MemoryProperties = memory;
    }

    internal Vk Vk { get; }
    internal PhysicalDevice Physical { get; }
    internal Device Device { get; private set; }
    /// <summary>The one queue, free to use: a present still running on its thread is waited for.</summary>
    internal Queue Queue
    {
        get
        {
            Presents.Wait();
            return _queue;
        }
    }

    /// <summary>Shows the frames, on its own thread.</summary>
    internal PresentThread Presents { get; private set; } = null!;
    internal uint QueueFamily { get; }
    internal SurfaceKHR Surface { get; }
    internal KhrSurface Surfaces => _surfaces!;
    internal KhrSwapchain Swapchains { get; private set; } = null!;
    internal KhrPushDescriptor PushDescriptors { get; private set; } = null!;
    internal PhysicalDeviceProperties Properties { get; }
    internal PhysicalDeviceMemoryProperties MemoryProperties { get; }
    internal string Name { get; }

    /// <summary>Whether a pass may sample the image it draws into through the layout made for it.</summary>
    internal bool HasFeedbackLoops { get; private set; }

    /// <summary>Whether a buffer may reserve addresses and take memory for them later.</summary>
    internal bool HasSparseBuffers { get; private set; }

    /// <summary>The depth format: 24 bits as OpenGL allocates it, or 32-bit float on a GPU without that (AMD).</summary>
    internal Format DepthFormat { get; private set; }

    internal string VendorName => Properties.VendorID switch
    {
        0x10DE => "NVIDIA Corporation",
        0x1002 => "AMD",
        0x8086 => "Intel",
        var id => $"Vendor 0x{id:X4}",
    };

    internal string ApiVersion =>
        $"{Properties.ApiVersion >> 22 & 0x7F}.{Properties.ApiVersion >> 12 & 0x3FF}.{Properties.ApiVersion & 0xFFF}";

    /// <summary>The largest device-local heap, which is the card's own memory.</summary>
    internal ulong DeviceLocalBytes
    {
        get
        {
            var memory = MemoryProperties;
            var most = 0ul;
            for (var i = 0; i < memory.MemoryHeapCount; i++)
                if (memory.MemoryHeaps[i].Flags.HasFlag(MemoryHeapFlags.DeviceLocalBit))
                    most = Math.Max(most, memory.MemoryHeaps[i].Size);
            return most;
        }
    }

    /// <summary>Why this machine cannot run the backend, or null when it can. Creates and drops an instance, so it is for
    /// a choice (the launch, the settings toggle), not for every frame.</summary>
    internal static string? Unsupported()
    {
        try
        {
            var vk = Vk.GetApi();
            var instance = CreateInstance(vk, []);
            try
            {
                _ = new VulkanDevice(vk, instance, null);
                return null;
            }
            finally
            {
                vk.DestroyInstance(instance, null);
            }
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    /// <summary>The device for a window whose surface needs <paramref name="instanceExtensions"/>.</summary>
    internal static VulkanDevice Create(string[] instanceExtensions, Func<Instance, SurfaceKHR> createSurface)
    {
        var vk = Vk.GetApi();
        var device = new VulkanDevice(vk, CreateInstance(vk, instanceExtensions), createSurface);
        device.CreateDevice();
        return device;
    }

    private static Instance CreateInstance(Vk vk, string[] extensions)
    {
        // The loader hides a driver over another API (MoltenVK over Metal) from a program that does not ask for it
        var portable = OperatingSystem.IsMacOS() && InstanceExtensions(vk).Contains(PortabilityEnumerationExtension);
        if (portable) extensions = [.. extensions, PortabilityEnumerationExtension];
        var name = (byte*)SilkMarshal.StringToPtr("CSVoxelEngine");
        var names = (byte**)SilkMarshal.StringArrayToPtr(extensions);
        try
        {
            var app = new ApplicationInfo
            {
                SType = StructureType.ApplicationInfo, PApplicationName = name, PEngineName = name, ApiVersion = Vk.Version13,
            };
            var info = new InstanceCreateInfo
            {
                SType = StructureType.InstanceCreateInfo, PApplicationInfo = &app,
                Flags = portable ? InstanceCreateFlags.EnumeratePortabilityBitKhr : InstanceCreateFlags.None,
                EnabledExtensionCount = (uint)extensions.Length, PpEnabledExtensionNames = names,
            };
            VulkanException.Check(vk.CreateInstance(&info, null, out var instance), "vkCreateInstance");
            vk.CurrentInstance = instance;
            return instance;
        }
        finally
        {
            SilkMarshal.Free((nint)name);
            SilkMarshal.Free((nint)names);
        }
    }

    // The best kind of GPU that has everything, the first of several; the exception names what the last one lacked
    private (PhysicalDevice, uint) Pick()
    {
        uint count = 0;
        Vk.EnumeratePhysicalDevices(_instance, &count, null);
        var devices = new PhysicalDevice[count];
        fixed (PhysicalDevice* first = devices) Vk.EnumeratePhysicalDevices(_instance, &count, first);

        var lacking = "no Vulkan GPU found";
        (PhysicalDevice, uint)? best = null;
        var bestRank = -1;
        foreach (var device in devices)
        {
            if (Lacks(device, out var family) is { } missing)
            {
                lacking = missing;
                continue;
            }
            var driver = new PhysicalDeviceDriverProperties { SType = StructureType.PhysicalDeviceDriverProperties };
            var properties = new PhysicalDeviceProperties2 { SType = StructureType.PhysicalDeviceProperties2, PNext = &driver };
            Vk.GetPhysicalDeviceProperties2(device, &properties);
            var rank = Rank(properties.Properties.DeviceType, driver.DriverID);
            if (rank <= bestRank) continue;
            (best, bestRank) = ((device, family), rank);
        }
        return best ?? throw new VulkanException(lacking);
    }

    /// <summary>How much a GPU is preferred. A driver that draws on the CPU (llvmpipe, which Mesa installs beside the real
    /// ones) comes last. A Mac with both drivers for its one GPU lists it twice: MoltenVK draws about twice as fast as
    /// KosmicKrisp (see "OpenGL against Vulkan on macOS" in PERF.md).</summary>
    internal static int Rank(PhysicalDeviceType type, DriverId driver)
    {
        var kind = type switch
        {
            PhysicalDeviceType.DiscreteGpu => 3,
            PhysicalDeviceType.IntegratedGpu => 2,
            PhysicalDeviceType.Cpu => 0,
            _ => 1,
        };
        return kind * 2 + (driver == DriverId.Moltenvk ? 1 : 0);
    }

    private string? Lacks(PhysicalDevice device, out uint family)
    {
        family = 0;
        Vk.GetPhysicalDeviceProperties(device, out var properties);
        if (properties.ApiVersion < Vk.Version13) return "the GPU driver has no Vulkan 1.3";
        var extensions = Extensions(device);
        if (!extensions.Contains(PushDescriptorExtension)) return $"{PushDescriptorExtension} is missing";
        if (!extensions.Contains(SwapchainExtension)) return $"{SwapchainExtension} is missing";

        var push = new PhysicalDevicePushDescriptorPropertiesKHR { SType = StructureType.PhysicalDevicePushDescriptorPropertiesKhr };
        var properties2 = new PhysicalDeviceProperties2 { SType = StructureType.PhysicalDeviceProperties2, PNext = &push };
        Vk.GetPhysicalDeviceProperties2(device, &properties2);
        if (push.MaxPushDescriptors < MaxPushDescriptors) return "too few push descriptors";

        var v13 = new PhysicalDeviceVulkan13Features { SType = StructureType.PhysicalDeviceVulkan13Features };
        var v12 = new PhysicalDeviceVulkan12Features { SType = StructureType.PhysicalDeviceVulkan12Features, PNext = &v13 };
        var v11 = new PhysicalDeviceVulkan11Features { SType = StructureType.PhysicalDeviceVulkan11Features, PNext = &v12 };
        var features = new PhysicalDeviceFeatures2 { SType = StructureType.PhysicalDeviceFeatures2, PNext = &v11 };
        Vk.GetPhysicalDeviceFeatures2(device, &features);
        if (!v13.DynamicRendering || !v13.Synchronization2 || !v12.TimelineSemaphore || !v12.HostQueryReset
            || !v11.ShaderDrawParameters || !features.Features.MultiDrawIndirect || !features.Features.SamplerAnisotropy
            || !features.Features.IndependentBlend || !features.Features.DrawIndirectFirstInstance)
            return "a needed Vulkan feature is missing";

        return FindQueue(device, out family) ? null : "no queue draws, computes and presents";
    }

    private bool FindQueue(PhysicalDevice device, out uint family)
    {
        uint count = 0;
        Vk.GetPhysicalDeviceQueueFamilyProperties(device, &count, null);
        var families = new QueueFamilyProperties[count];
        fixed (QueueFamilyProperties* first = families) Vk.GetPhysicalDeviceQueueFamilyProperties(device, &count, first);
        const QueueFlags needed = QueueFlags.GraphicsBit | QueueFlags.ComputeBit;
        for (family = 0; family < count; family++)
        {
            if ((families[family].QueueFlags & needed) != needed || families[family].TimestampValidBits == 0) continue;
            if (_surfaces == null) return true;
            _surfaces.GetPhysicalDeviceSurfaceSupport(device, family, Surface, out var presents);
            if (presents) return true;
        }
        return false;
    }

    private HashSet<string> Extensions(PhysicalDevice device)
    {
        uint count = 0;
        Vk.EnumerateDeviceExtensionProperties(device, (byte*)null, &count, null);
        var all = new ExtensionProperties[count];
        fixed (ExtensionProperties* first = all) Vk.EnumerateDeviceExtensionProperties(device, (byte*)null, &count, first);
        return Names(all);
    }

    private static HashSet<string> InstanceExtensions(Vk vk)
    {
        uint count = 0;
        vk.EnumerateInstanceExtensionProperties((byte*)null, &count, null);
        var all = new ExtensionProperties[count];
        fixed (ExtensionProperties* first = all) vk.EnumerateInstanceExtensionProperties((byte*)null, &count, first);
        return Names(all);
    }

    private static HashSet<string> Names(ExtensionProperties[] all)
    {
        var names = new HashSet<string>();
        foreach (var extension in all) names.Add(SilkMarshal.PtrToString((nint)extension.ExtensionName) ?? "");
        return names;
    }

    private void CreateDevice()
    {
        var available = Extensions(Physical);
        List<string> extensions = [PushDescriptorExtension, SwapchainExtension];
        // Vulkan wants this one enabled wherever a driver lists it
        if (available.Contains(PortabilitySubsetExtension)) extensions.Add(PortabilitySubsetExtension);

        var feedback = new PhysicalDeviceAttachmentFeedbackLoopLayoutFeaturesEXT
        {
            SType = StructureType.PhysicalDeviceAttachmentFeedbackLoopLayoutFeaturesExt,
        };
        var offered = new PhysicalDeviceFeatures2 { SType = StructureType.PhysicalDeviceFeatures2 };
        if (available.Contains(FeedbackLoopExtension)) offered.PNext = &feedback;
        Vk.GetPhysicalDeviceFeatures2(Physical, &offered);
        HasFeedbackLoops = feedback.AttachmentFeedbackLoopLayout;
        if (HasFeedbackLoops) extensions.Add(FeedbackLoopExtension);

        uint families = 0;
        Vk.GetPhysicalDeviceQueueFamilyProperties(Physical, &families, null);
        var queues = stackalloc QueueFamilyProperties[(int)families];
        Vk.GetPhysicalDeviceQueueFamilyProperties(Physical, &families, queues);
        HasSparseBuffers = offered.Features.SparseBinding
                           && queues[QueueFamily].QueueFlags.HasFlag(QueueFlags.SparseBindingBit);

        var v13 = new PhysicalDeviceVulkan13Features
        {
            SType = StructureType.PhysicalDeviceVulkan13Features, DynamicRendering = true, Synchronization2 = true,
            PNext = HasFeedbackLoops ? &feedback : null,
        };
        var v12 = new PhysicalDeviceVulkan12Features
        {
            SType = StructureType.PhysicalDeviceVulkan12Features, TimelineSemaphore = true, HostQueryReset = true, PNext = &v13,
        };
        var v11 = new PhysicalDeviceVulkan11Features
        {
            SType = StructureType.PhysicalDeviceVulkan11Features, ShaderDrawParameters = true, PNext = &v12,
        };
        var features = new PhysicalDeviceFeatures2
        {
            SType = StructureType.PhysicalDeviceFeatures2, PNext = &v11,
            Features = new PhysicalDeviceFeatures
            {
                MultiDrawIndirect = true, SamplerAnisotropy = true, IndependentBlend = true, DrawIndirectFirstInstance = true,
                SparseBinding = HasSparseBuffers,
                ShaderStorageImageArrayDynamicIndexing = offered.Features.ShaderStorageImageArrayDynamicIndexing,
            },
        };

        var priority = 1f;
        var queueInfo = new DeviceQueueCreateInfo
        {
            SType = StructureType.DeviceQueueCreateInfo, QueueFamilyIndex = QueueFamily, QueueCount = 1, PQueuePriorities = &priority,
        };
        var names = (byte**)SilkMarshal.StringArrayToPtr(extensions);
        var info = new DeviceCreateInfo
        {
            SType = StructureType.DeviceCreateInfo, PNext = &features, QueueCreateInfoCount = 1, PQueueCreateInfos = &queueInfo,
            EnabledExtensionCount = (uint)extensions.Count, PpEnabledExtensionNames = names,
        };
        var result = Vk.CreateDevice(Physical, &info, null, out var device);
        SilkMarshal.Free((nint)names);
        VulkanException.Check(result, "vkCreateDevice");

        Device = device;
        Vk.CurrentDevice = device;
        Vk.GetDeviceQueue(device, QueueFamily, 0, out var queue);
        _queue = queue;
        if (!Vk.TryGetDeviceExtension(_instance, device, out KhrPushDescriptor push)) throw new VulkanException($"{PushDescriptorExtension} did not load");
        if (!Vk.TryGetDeviceExtension(_instance, device, out KhrSwapchain swapchains)) throw new VulkanException($"{SwapchainExtension} did not load");
        PushDescriptors = push;
        Swapchains = swapchains;
        Presents = new PresentThread(swapchains, queue);

        Vk.GetPhysicalDeviceFormatProperties(Physical, Format.X8D24UnormPack32, out var depth);
        const FormatFeatureFlags depthUse = FormatFeatureFlags.DepthStencilAttachmentBit | FormatFeatureFlags.SampledImageBit;
        DepthFormat = (depth.OptimalTilingFeatures & depthUse) == depthUse ? Format.X8D24UnormPack32 : Format.D32Sfloat;
    }

    /// <summary>Waits until the GPU has nothing left to do.</summary>
    internal void WaitIdle()
    {
        Presents.Wait();
        Vk.DeviceWaitIdle(Device);
    }

    public void Dispose()
    {
        Presents?.Dispose();
        if (Device.Handle != 0) Vk.DestroyDevice(Device, null);
        if (Surface.Handle != 0) Surfaces.DestroySurface(_instance, Surface, null);
        Vk.DestroyInstance(_instance, null);
    }
}
