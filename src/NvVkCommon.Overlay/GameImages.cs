using NvVkCommon.Vulkan;
using NvVkCommon.Vulkan.Dispatch;
using Vortice.Vulkan;

namespace NvVkCommon.Overlay;

/// <summary>
/// The images of a swapchain that is presented as the game made it, as something the menu can be drawn over: what they
/// are, whether they can be drawn over at all, and what submits the drawing (<see cref="Drawing"/>). Nothing is made for
/// them until the menu is first shown there.
/// </summary>
public sealed unsafe class GameImages
{
    /// <summary><c>VK_SWAPCHAIN_CREATE_PROTECTED_BIT_KHR</c>.</summary>
    private const uint ProtectedFlag = 0x2;

    /// <summary>
    /// <c>VK_SWAPCHAIN_CREATE_DEFERRED_MEMORY_ALLOCATION_BIT_EXT</c>: an image has memory only once it has been
    /// acquired, and what draws the menu makes a view of every image at once.
    /// </summary>
    private const uint DeferredMemoryFlag = 0x8;

    private readonly VkImageUsageFlags _usage;
    private readonly VkSwapchainCreateFlagsKHR _flags;
    private readonly VkPresentModeKHR _presentMode;
    private readonly uint _layers;

    /// <param name="swapchain">The swapchain.</param>
    /// <param name="info">What the game made it with.</param>
    public GameImages(VkSwapchainKHR swapchain, VkSwapchainCreateInfoKHR* info)
    {
        Swapchain = swapchain;
        Format = info->imageFormat;
        ColorSpace = info->imageColorSpace;
        Width = (int)Math.Min(info->imageExtent.width, int.MaxValue);
        Height = (int)Math.Min(info->imageExtent.height, int.MaxValue);
        _usage = info->imageUsage;
        _flags = info->flags;
        _presentMode = info->presentMode;
        _layers = info->imageArrayLayers;
    }

    public VkSwapchainKHR Swapchain { get; }

    public int Width { get; }

    public int Height { get; }

    public VkFormat Format { get; }

    public VkColorSpaceKHR ColorSpace { get; }

    /// <summary>What submits the menu's frames for them. Null until the menu is first shown on them.</summary>
    public OverlayBinding? Drawing { get; private set; }

    /// <summary>True when the GPU has finished every frame the menu was drawn into here.</summary>
    public bool OverlaysFinished() => Drawing?.OverlaysFinished() ?? true;

    /// <summary>Whether the images can be drawn over, which needs nothing to be made to find out.</summary>
    /// <param name="encoding">How colours are written to images of this format and colour space, or null when the layer's menu is not drawn in them.</param>
    /// <exception cref="InvalidOperationException">They cannot; the message says why.</exception>
    public MenuEncoding Check(MenuEncoding? encoding)
    {
        if (encoding is not { } known)
        {
            throw new InvalidOperationException($"its pictures are {Format} in {ColorSpace}, which the menu is not drawn in");
        }

        if ((_usage & VkImageUsageFlags.ColorAttachment) == 0 || _layers != 1 || ((uint)_flags & (ProtectedFlag | DeferredMemoryFlag)) != 0
            || _presentMode is VkPresentModeKHR.SharedDemandRefresh or VkPresentModeKHR.SharedContinuousRefresh)
        {
            throw new InvalidOperationException("its pictures cannot be drawn over: they are not colour attachments of one layer, or they are protected, shared with the display, or given their memory only as they are acquired");
        }

        return known;
    }

    /// <summary>What the menu is drawn into: the images themselves. Makes <see cref="Drawing"/>.</summary>
    /// <param name="encoding">How colours are written to them: what <see cref="Check"/> returned.</param>
    /// <param name="device">The device they are of.</param>
    /// <param name="setLoaderData">The loader's <c>pfnSetDeviceLoaderData</c> (see <see cref="OverlayBinding.Create"/>).</param>
    /// <param name="drawFamilies">The queue families of the game's that can draw.</param>
    /// <exception cref="InvalidOperationException">The menu cannot be drawn on them; the message says why.</exception>
    public MenuTarget CreateTarget(MenuEncoding encoding, ChainDevice device, delegate* unmanaged<VkDevice, void*, VkResult> setLoaderData, ReadOnlySpan<uint> drawFamilies)
    {
        ArgumentNullException.ThrowIfNull(device);
        var vk = device.Dispatch;
        if (vk.GetSwapchainImagesKHR == null)
        {
            throw new InvalidOperationException("its pictures cannot be asked for");
        }

        if (drawFamilies.Length == 0)
        {
            throw new InvalidOperationException("none of the game's queues can draw");
        }

        uint count = 0;
        var result = vk.GetSwapchainImagesKHR(device.Handle, Swapchain, &count, null);
        if (result != VkResult.Success || count is 0 or > 32)
        {
            throw new InvalidOperationException($"its pictures could not be counted: {result}, {count} of them");
        }

        var images = new VkImage[count];
        fixed (VkImage* p = images)
        {
            result = vk.GetSwapchainImagesKHR(device.Handle, Swapchain, &count, p);
        }

        if (result != VkResult.Success || count != images.Length)
        {
            throw new InvalidOperationException($"its pictures could not be had: {result}");
        }

        try
        {
            Drawing ??= OverlayBinding.Create(device, setLoaderData, images.Length, drawFamilies);
        }
        catch (Exception e) when (e is VulkanException or ArgumentException)
        {
            throw new InvalidOperationException(e.Message, e);
        }

        return new MenuTarget(Width, Height, Format, images, VkImageLayout.PresentSrcKHR, encoding);
    }
}
