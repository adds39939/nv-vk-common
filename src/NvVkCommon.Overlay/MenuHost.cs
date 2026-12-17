using NvVkCommon.Input;

namespace NvVkCommon.Overlay;

/// <summary>
/// What a layer knows of a surface from its creation: which window system, and the game's connection to it and window on
/// it, which input is listened for on.
/// </summary>
public sealed class GameSurface(WindowSystem windowSystem, nint display, nint window)
{
    /// <summary>What the menu's pointer has shown of this surface's size in its own units. The menu's, under its gate.</summary>
    internal SurfaceUnits Units;

    public WindowSystem WindowSystem { get; } = windowSystem;

    /// <summary>The game's <c>wl_display*</c>, <c>xcb_connection_t*</c> or <c>Display*</c>.</summary>
    public nint Display { get; } = display;

    /// <summary>The <c>wl_surface*</c>, or the X11 window's id.</summary>
    public nint Window { get; } = window;

    /// <summary>
    /// The keyboard of the game's window, for the hotkeys and the menu, when there is one to be had. The layer makes it
    /// and disposes of it.
    /// </summary>
    public GameKeyboard? Keyboard { get; set; }

    /// <summary>A keyboard has been asked for once: a surface that has none is not asked again at every swapchain.</summary>
    public bool KeyboardTried { get; set; }
}

/// <summary>Something the menu can be drawn on: one of the game's swapchains, as the layer keeps it.</summary>
public abstract class MenuHost
{
    /// <summary>The width of its pictures in pixels.</summary>
    public abstract int Width { get; }

    /// <summary>Their height.</summary>
    public abstract int Height { get; }

    /// <summary>
    /// The surface the swapchain is on, when the layer saw it made: its keyboard is the one whose pointer is the
    /// menu's while the menu is here.
    /// </summary>
    public GameSurface? Surface { get; set; }

    /// <summary>
    /// Why the menu is not drawn here, once that has been found out: it is not tried again on this swapchain, and
    /// another one of the game's may have it. Written and read with the menu's gate held.
    /// </summary>
    public string? NoMenu { get; internal set; }

    /// <summary>
    /// True when the GPU has finished every frame the menu was drawn into here: what drew it may then be destroyed.
    /// Any thread; it waits for nothing.
    /// </summary>
    public abstract bool OverlaysFinished();
}
