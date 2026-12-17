using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay;

/// <summary>
/// The menu drawn with Dear ImGui: a <see cref="MenuModel"/> and a <see cref="MenuInput"/> in, lists of triangles out
/// (<see cref="DrawData"/>) for <see cref="MenuRenderer"/> or any renderer. This and the renderer are all that knows
/// the toolkit.
/// <para>
/// Dear ImGui keeps one context for the process here, and everything is called from one thread at a time: the host
/// draws under the lock it presents under. A frame makes no managed object: labels are UTF-8 held by the model, and
/// text that changes is written into a buffer on the stack.
/// </para>
/// </summary>
public sealed unsafe class ImGuiMenu : IDisposable
{
    /// <summary>The height of the text at scale 1 on a picture 1080 pixels high, in pixels.</summary>
    private const float TextHeight = 18f;

    /// <summary>The gap between the menu and the picture's edge, likewise.</summary>
    private const float Margin = 24f;

    /// <summary>The least and the most the menu is scaled by, whatever the setting and the picture's size come to.</summary>
    private const float MinimumScale = 0.7f;

    private const float MaximumScale = 8f;

    private static long _toolkitErrors;

    private readonly nint _font;
    private ImGuiContextPtr _context;
    private ImGuiStyle _plainStyle;
    private float _scale;
    private bool _focus = true;
    private bool _highlightFirst = true;
    private MenuPage? _drawn;

    /// <summary>Escape stopped a key control's listening, and is nobody else's until it has been let go of.</summary>
    private bool _escapeTaken;

    private ImGuiMenu(ImGuiContextPtr context, nint font)
    {
        _context = context;
        _font = font;
    }

    /// <summary>What the last <see cref="Frame"/> drew, until the next one. Null before the first.</summary>
    public ImDrawData* DrawData { get; private set; }

    /// <summary>Makes the menu with the font this library carries. <see cref="ImGuiLibrary.TryLoad"/> must have succeeded.</summary>
    public static ImGuiMenu Create() => Create(MenuResources.Font());

    /// <summary>Makes the menu. <see cref="ImGuiLibrary.TryLoad"/> must have succeeded.</summary>
    /// <param name="font">A TrueType font, whole. It is copied.</param>
    public static ImGuiMenu Create(ReadOnlySpan<byte> font)
    {
        if (!ImGuiLibrary.IsLoaded)
        {
            throw new InvalidOperationException("Dear ImGui's library is not loaded.");
        }

        var context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);
        var io = ImGui.GetIO();

        // Nothing is read from or written to the game's directory.
        io.IniFilename = null;
        io.LogFilename = null;
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard | ImGuiConfigFlags.NoMouseCursorChange;

        // What the toolkit can put right itself (a window or a list left open at the end of a frame) it puts right
        // and counts: its other ways of saying so are an assertion, and a failed assertion ends the game, or a
        // note drawn over the menu. It insists on being heard somewhere, so it is given somebody to tell.
        io.ConfigErrorRecovery = true;
        io.ConfigErrorRecoveryEnableAssert = false;
        io.ConfigErrorRecoveryEnableDebugLog = false;
        io.ConfigErrorRecoveryEnableTooltip = false;
        context.Handle->ErrorCallback = (void*)(delegate* unmanaged<ImGuiContext*, void*, byte*, void>)&OnToolkitError;
        io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures | ImGuiBackendFlags.RendererHasVtxOffset;

        // The font's bytes stay where they are for as long as the context lives: the atlas reads them whenever a
        // size it has not drawn yet is asked for.
        var copy = (nint)NativeMemory.Alloc((nuint)font.Length);
        font.CopyTo(new Span<byte>((void*)copy, font.Length));
        var config = ImGui.ImFontConfig();
        config.FontDataOwnedByAtlas = false;
        io.Fonts.AddFontFromMemoryTTF((void*)copy, font.Length, TextHeight, config);
        config.Destroy();

        ImGui.StyleColorsDark();
        var style = ImGui.GetStyle();
        style.WindowRounding = 6f;
        style.FrameRounding = 4f;
        style.GrabRounding = 4f;
        style.WindowBorderSize = 1f;
        style.FontSizeBase = TextHeight;

        var menu = new ImGuiMenu(context, copy);
        menu._plainStyle = *style.Handle;
        return menu;
    }

    /// <summary>How many pieces of memory the toolkit holds at this moment: for tests that look for one that is never given back.</summary>
    internal int ToolkitAllocations
    {
        get
        {
            ref var counted = ref _context.Handle->DebugAllocInfo;
            return counted.TotalAllocCount - counted.TotalFreeCount;
        }
    }

    /// <summary>The menu has just been opened: the next frame gives it the keyboard's attention.</summary>
    public void Opened()
    {
        _focus = true;
        _highlightFirst = true;
    }

    /// <summary>
    /// Draws one frame of the menu: tells the toolkit what <paramref name="input"/> says, shows
    /// <paramref name="model"/>, writes what the person changed back into it, and leaves the triangles in
    /// <see cref="DrawData"/>. Allocates nothing on the managed heap.
    /// </summary>
    public void Frame(MenuModel model, in MenuInput input)
    {
        ArgumentNullException.ThrowIfNull(model);
        ObjectDisposedException.ThrowIf(_context.IsNull, this);
        ImGui.SetCurrentContext(_context);
        var io = ImGui.GetIO();
        io.DisplaySize = new Vector2(Math.Max(input.Width, 1), Math.Max(input.Height, 1));
        io.DeltaTime = float.IsFinite(input.Seconds) ? Math.Clamp(input.Seconds, 1e-4f, 1f) : 1f / 60f;

        // Escape while a key control listens stops it, and while it is held it is neither the toolkit's (which would
        // take the highlight away) nor the menu's (which would close).
        var keys = input;
        if (_escapeTaken && ((keys.Held | keys.Pressed) & MenuKeys.Cancel) == 0)
        {
            _escapeTaken = false;
        }

        if ((keys.Pressed & MenuKeys.Cancel) != 0 && model.Recording is not null)
        {
            model.Recording = null;
            _escapeTaken = true;
        }

        if (_escapeTaken)
        {
            keys.Pressed &= ~MenuKeys.Cancel;
            keys.Held &= ~MenuKeys.Cancel;
        }

        Tell(io, keys);

        // Sized for the picture: the same share of a 2160-line picture as of a 1080-line one. Never so small that
        // its letters cannot be read (thirteen pixels), nor bigger than anything could want.
        var scale = Math.Clamp(model.Overlay.Scale * input.Height / 1080f, MinimumScale, MaximumScale);
        if (scale != _scale)
        {
            _scale = scale;
            var style = ImGui.GetStyle();
            *style.Handle = _plainStyle;
            style.ScaleAllSizes(scale);
            style.FontScaleDpi = scale;

            // Scaling rounds sizes down, and the toolkit asserts that these two have not reached nothing. Its
            // assertions are in the library as packaged, and one that fails ends the game.
            style.WindowBorderHoverPadding = Math.Max(style.WindowBorderHoverPadding, 1f);
            style.WindowMinSize = Vector2.Max(style.WindowMinSize, Vector2.One);
        }

        // Asked before the toolkit hears of the keys: Escape closes what is open inside the menu first (a list of
        // choices, a slider that was pressed), and the menu itself only when nothing is.
        var inside = ImGuiP.GetActiveID() != 0 || ImGui.IsPopupOpen((byte*)null, ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);

        ImGui.NewFrame();
        try
        {
            Draw(model, in keys, io, scale, inside);
        }
        catch
        {
            // The frame is ended whatever happened in it, or the next one would begin inside this one.
            ImGui.EndFrame();
            throw;
        }

        ImGui.Render();
        DrawData = ImGui.GetDrawData().Handle;
    }

    /// <summary>How many times the toolkit put right a mistake in how it was called. None is expected.</summary>
    public static long ToolkitErrors => Interlocked.Read(ref _toolkitErrors);

    [UnmanagedCallersOnly]
    private static void OnToolkitError(ImGuiContext* context, void* userData, byte* message) => Interlocked.Increment(ref _toolkitErrors);

    private void Draw(MenuModel model, in MenuInput input, ImGuiIOPtr io, float scale, bool inside)
    {
        Place(model.Overlay.Position, io.DisplaySize, Margin * scale);
        ImGui.SetNextWindowBgAlpha(model.Overlay.Opacity);
        if (_focus)
        {
            ImGui.SetNextWindowFocus();
            _focus = false;
        }

        const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        if (ImGui.Begin(model.Title, Flags))
        {
            Pages(model, input);
        }

        var left = ImGui.GetWindowPos().X;
        var right = left + ImGui.GetWindowSize().X;
        ImGui.End();

        // After the pages: which of them is open is known now, and the list it goes into is drawn first whenever
        // it is filled.
        var lit = false;
        var behind = new MenuBackdrop(io.DisplaySize, left, right, ref lit);
        model.DrawBehind(behind);
        behind.End();

        if ((input.Pressed & MenuKeys.Cancel) != 0 && !inside)
        {
            model.Requests |= MenuRequests.Close;
        }

        // A press of the pointer beside the menu takes the keys from it, and there is nothing else here to have them.
        if (_context.Handle->NavWindow == null)
        {
            _focus = true;
        }

        if (!input.HasPointer)
        {
            // With the keys alone the highlight is the only sign of where they are: it is always shown. (The
            // toolkit hides it until a key has moved it, which is right only where there is a pointer.)
            ImGui.SetNavCursorVisible(true);
        }
    }

    public void Dispose()
    {
        if (_context.IsNull)
        {
            return;
        }

        DrawData = null;
        ImGui.DestroyContext(_context);
        _context = default;
        NativeMemory.Free((void*)_font);
    }

    private static void Tell(ImGuiIOPtr io, in MenuInput input)
    {
        Key(io, input, MenuKeys.Up, ImGuiKey.UpArrow);
        Key(io, input, MenuKeys.Down, ImGuiKey.DownArrow);
        Key(io, input, MenuKeys.Left, ImGuiKey.LeftArrow);
        Key(io, input, MenuKeys.Right, ImGuiKey.RightArrow);
        Key(io, input, MenuKeys.Accept, ImGuiKey.Enter);
        Key(io, input, MenuKeys.Press, ImGuiKey.Space);
        Key(io, input, MenuKeys.Cancel, ImGuiKey.Escape);
        Key(io, input, MenuKeys.Home, ImGuiKey.Home);
        Key(io, input, MenuKeys.End, ImGuiKey.End);

        // Tab and the page keys turn the menu's pages (Pages); the toolkit would do other things with them.

        io.MouseDrawCursor = input.HasPointer;
        if (input.HasPointer)
        {
            io.AddMousePosEvent(input.PointerX, input.PointerY);
            io.AddMouseButtonEvent(0, (input.Buttons & MenuButtons.Left) != 0);
            io.AddMouseButtonEvent(1, (input.Buttons & MenuButtons.Right) != 0);
            io.AddMouseButtonEvent(2, (input.Buttons & MenuButtons.Middle) != 0);
            if (input.Wheel != 0f)
            {
                io.AddMouseWheelEvent(0f, input.Wheel);
            }
        }
        else
        {
            // Gone, and with it whatever it held: a slider that was being dragged is let go of where it is. Told of
            // the buttons first, the toolkit lets go before it hears that the pointer is nowhere; told only that,
            // it would take the pointer to be at the slider's far left with the button still down.
            io.AddMouseButtonEvent(0, false);
            io.AddMouseButtonEvent(1, false);
            io.AddMouseButtonEvent(2, false);
            io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
        }
    }

    private static void Key(ImGuiIOPtr io, in MenuInput input, MenuKeys key, ImGuiKey toolkitKey)
    {
        var held = (input.Held & key) != 0;
        if (!held && (input.Pressed & key) != 0)
        {
            // Down and up again between two frames: the toolkit is told both, and takes them a frame apart.
            io.AddKeyEvent(toolkitKey, true);
        }

        // Telling it what it already knows adds nothing to its queue.
        io.AddKeyEvent(toolkitKey, held);
    }

    private static void Place(OverlayPosition position, Vector2 picture, float margin)
    {
        var (x, y) = position switch
        {
            OverlayPosition.TopRight => (1f, 0f),
            OverlayPosition.BottomLeft => (0f, 1f),
            OverlayPosition.BottomRight => (1f, 1f),
            OverlayPosition.Center => (0.5f, 0.5f),
            _ => (0f, 0f),
        };
        var at = new Vector2(margin + ((picture.X - (2 * margin)) * x), margin + ((picture.Y - (2 * margin)) * y));
        ImGui.SetNextWindowPos(at, ImGuiCond.Always, new Vector2(x, y));
    }

    private void Pages(MenuModel model, in MenuInput input)
    {
        if (!ImGui.BeginTabBar("pages"u8))
        {
            return;
        }

        // Tab and Page Down turn to the next page, Shift with Tab and Page Up to the one before, round and round.
        var turn = (input.Pressed & (MenuKeys.Next | MenuKeys.PageDown | MenuKeys.PageUp)) switch
        {
            MenuKeys.Next => (input.Held & MenuKeys.Shift) != 0 ? -1 : 1,
            MenuKeys.PageDown => 1,
            MenuKeys.PageUp => -1,
            _ => 0,
        };
        var pages = model.Pages;
        var turned = turn == 0 ? -1 : (pages.IndexOf(model.Page) + turn + pages.Length) % pages.Length;
        for (var i = 0; i < pages.Length; i++)
        {
            if (ImGui.BeginTabItem(pages[i].Title, turned == i ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
            {
                Turned(model, pages[i]);
                pages[i].Draw(new MenuPen(model, input));
                ImGui.EndTabItem();
            }
        }

        ImGui.EndTabBar();
    }

    /// <summary>
    /// A page is about to be drawn, its tab having just been. When it is not the page drawn last, or the menu has
    /// just been opened, the highlight is sent to the first control on it, or to its tab when it has none: where it
    /// was is no longer there.
    /// </summary>
    private void Turned(MenuModel model, MenuPage page)
    {
        model.Page = page;
        if (!ReferenceEquals(_drawn, page))
        {
            // A key control that listens is on the page that was left.
            _drawn = page;
            _highlightFirst = true;
            model.Recording = null;
        }

        // Only of the window the keys are in, which the menu's is from the frame after it was last given them: the
        // toolkit asserts it, and its assertions are in the library as packaged. One that fails ends the game.
        var window = ImGuiP.GetCurrentWindow();
        if (_highlightFirst && _context.Handle->NavWindow == window.Handle)
        {
            _highlightFirst = false;
            if (page.HasControls)
            {
                ImGuiP.NavInitWindow(window, true);
            }
            else
            {
                // The last thing drawn is the page's own tab.
                ImGuiP.FocusItem();
            }
        }
    }
}
