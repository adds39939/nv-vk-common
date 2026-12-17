using NvVkCommon.Core.Settings;
using NvVkCommon.Input;

namespace NvVkCommon.Overlay;

// What the keys and the pointer say to the menu, kept for its next frame: written by the present that looks at the
// keyboards (Look), read by the one that draws the menu, which may be another thread's.
public abstract partial class GameMenu
{
    /// <summary>
    /// A frame that says a control listens holds for this long. A menu open but not drawn (on a swapchain it cannot
    /// be drawn on, say) would otherwise keep every key from the hotkeys, its own included, with nothing to hear them.
    /// </summary>
    public const long ListenLapseNs = 1_000_000_000;

    private const int EscapeCode = 1;

    /// <summary>The keys the menu is worked with, as evdev numbers them, and what each means to it.</summary>
    private static readonly (int Code, MenuKeys Key)[] Keyboard =
    [
        (103, MenuKeys.Up), (108, MenuKeys.Down), (105, MenuKeys.Left), (106, MenuKeys.Right),
        (28, MenuKeys.Accept), (96, MenuKeys.Accept), (57, MenuKeys.Press), (1, MenuKeys.Cancel), (15, MenuKeys.Next),
        (104, MenuKeys.PageUp), (109, MenuKeys.PageDown), (102, MenuKeys.Home), (107, MenuKeys.End),
        (42, MenuKeys.Shift), (54, MenuKeys.Shift),
    ];

    /// <summary>
    /// Held for the few words of the pointer as they are written and as they are read: where it is and whether it
    /// is inside are one fact, and a place read from one poll with "inside, nothing held" from the next would be
    /// taken for a place inside the window (<see cref="SurfaceUnits"/> keeps the farthest it has seen).
    /// </summary>
    private readonly Lock _mouseGate = new();

    private int _held;
    private int _pressed;

    /// <summary>The key control that listens for a key, as its <see cref="Hotkey"/> plus one; 0 while none does.</summary>
    private int _listening;

    /// <summary>When a frame last said a control listens: a listening that no frame renews lapses (<see cref="ListenLapseNs"/>).</summary>
    private long _listenedNs;

    /// <summary>
    /// The menu's keys that were down while a key control listened. The toolkit is not told of them until they have
    /// been let go of: it would take a key it hears is down for a key that has just been pressed.
    /// </summary>
    private int _swallowed;

    /// <summary>The key heard for it since the menu's last frame (<see cref="Pack"/>); 0 while none has been.</summary>
    private long _heard;

    private GameKeyboard? _mouseOver;
    private int _mouseInside;
    private float _mouseX;
    private float _mouseY;
    private int _mouseButtons;
    private int _steered;
    private float _steeredX = float.NaN;
    private float _steeredY;
    private float _movedX;
    private float _movedY;
    private int _steeredWidth;
    private int _wheel;
    private long _pointed;

    /// <summary>How many frames of the menu had the game's pointer over them, and so the layer's cursor in them.</summary>
    public long Pointed => Interlocked.Read(ref _pointed);

    /// <summary>
    /// Whether one of the menu's key controls listens for a key. While it does, the next key pressed is for it alone
    /// (<see cref="Hear"/>): it is not a hotkey, and not a key that works the menu.
    /// </summary>
    private bool IsListening(long nowNs) =>
        IsOpen && Volatile.Read(ref _listening) != 0 && nowNs - Volatile.Read(ref _listenedNs) < ListenLapseNs;

    private protected void StopListening() => Volatile.Write(ref _listening, 0);

    /// <summary>What the menu's frame says of its key controls: which of them listens, if any.</summary>
    private protected void Listen(Hotkey? which, long nowNs)
    {
        Volatile.Write(ref _listenedNs, nowNs);
        Volatile.Write(ref _listening, which is { } recording && IsOpen ? (int)recording + 1 : 0);
    }

    /// <summary>The key heard since the last frame, for the control that listens. False when there was none.</summary>
    private protected bool TakeHeard(out KeyChord chord)
    {
        var heard = Interlocked.Exchange(ref _heard, 0);
        chord = heard == 0 ? KeyChord.Unbound : Unpack(heard);
        return heard != 0;
    }

    /// <summary>Escape alone, which is no hotkey: it is what stops the listening.</summary>
    private protected static bool IsEscape(KeyChord chord) => chord == new KeyChord(KeyModifiers.None, EscapeCode);

    /// <summary>Whether a key is one the menu is worked with, whatever is held with it.</summary>
    private protected static bool WorksTheMenu(KeyChord chord)
    {
        foreach (var (code, key) in Keyboard)
        {
            if (code == chord.KeyCode && key != MenuKeys.Shift)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What the keys and the pointer have said since the menu's last frame, for a picture it is drawn in.</summary>
    /// <param name="shownOn">What the menu is drawn on.</param>
    /// <param name="pointerScale">The scale of the display, as the user states it (<see cref="OverlayOptions.PointerScale"/>).</param>
    /// <param name="seconds">How long since the last frame.</param>
    private protected MenuInput TakeInput(MenuHost shownOn, float pointerScale, float seconds)
    {
        // The pointer counts while it is over the picture the menu is drawn in. On Wayland its place is in the
        // surface's own units, which are the picture's pixels only where neither the desktop nor the game scales:
        // SurfaceUnits has how they are told apart. The layer's own cursor, drawn with the menu, shows where the
        // menu takes the pointer to be.
        float mouseX;
        float mouseY;
        PointerButtons buttons;
        bool over;
        bool steered;
        var (width, height) = (shownOn.Width, shownOn.Height);

        // A window whose keyboard is not listened to has no pointer of its own to compare with: any will do.
        var own = shownOn.Surface?.Keyboard;
        lock (_mouseGate)
        {
            steered = _steered != 0;
            if (steered)
            {
                // Moved by the capture, so that the cursor crosses the picture as the desktop's would cross the
                // display: a fullscreen game's picture is the display. Until the desktop has said how wide that is,
                // the display's scale is the best guess (a picture of the display's pixels).
                var scale = _steeredWidth > 0 ? width / (float)_steeredWidth : pointerScale;
                if (float.IsNaN(_steeredX))
                {
                    _steeredX = width * 0.5f;
                    _steeredY = height * 0.5f;
                }

                _steeredX = Math.Clamp(_steeredX + (_movedX * scale), 0f, Math.Max(width - 1, 0));
                _steeredY = Math.Clamp(_steeredY + (_movedY * scale), 0f, Math.Max(height - 1, 0));
                _movedX = 0f;
                _movedY = 0f;
                mouseX = _steeredX;
                mouseY = _steeredY;
                over = _mouseInside != 0;
            }
            else
            {
                mouseX = _mouseX;
                mouseY = _mouseY;
                over = _mouseInside != 0 && (own is null || ReferenceEquals(own, _mouseOver));
            }

            buttons = (PointerButtons)_mouseButtons;
        }

        var wheel = Interlocked.Exchange(ref _wheel, 0);
        if (!steered && shownOn.Surface is { WindowSystem: WindowSystem.Wayland } surface)
        {
            var units = surface.Units.Scale(pointerScale, width, height, mouseX, mouseY, over, buttons != PointerButtons.None);
            mouseX *= units;
            mouseY *= units;
        }

        var pointed = over && mouseX >= 0f && mouseY >= 0f && mouseX < width && mouseY < height;
        if (pointed)
        {
            Interlocked.Increment(ref _pointed);
        }

        return new MenuInput
        {
            Width = width,
            Height = height,
            Seconds = seconds,
            Held = (MenuKeys)Volatile.Read(ref _held),
            Pressed = (MenuKeys)Interlocked.Exchange(ref _pressed, 0),
            HasPointer = pointed,
            PointerX = pointed ? mouseX : 0f,
            PointerY = pointed ? mouseY : 0f,
            Buttons = !pointed ? MenuButtons.None
                : ((buttons & PointerButtons.Left) != 0 ? MenuButtons.Left : 0)
                | ((buttons & PointerButtons.Right) != 0 ? MenuButtons.Right : 0)
                | ((buttons & PointerButtons.Middle) != 0 ? MenuButtons.Middle : 0),
            Wheel = pointed ? wheel / (float)PointerState.WheelNotch : 0f,
        };
    }

    private static long Pack(KeyChord chord) => (1L << 40) | ((long)chord.Modifiers << 16) | (uint)chord.KeyCode;

    private static KeyChord Unpack(long packed) => new((KeyModifiers)((packed >> 16) & 0xFFFF), (int)(packed & 0xFFFF));

    /// <summary>The menu's keys that are down on a keyboard that has just been polled. Its presses are not kept.</summary>
    private static MenuKeys Down(in KeyboardState keyboard)
    {
        var held = MenuKeys.None;
        foreach (var (code, key) in Keyboard)
        {
            if (keyboard.IsDown(code))
            {
                held |= key;
            }
        }

        return held;
    }

    /// <summary>The menu is being opened: whatever the keys and the pointer said before is not said to it.</summary>
    private void ForgetInput()
    {
        Interlocked.Exchange(ref _pressed, 0);
        Interlocked.Exchange(ref _wheel, 0);
        lock (_mouseGate)
        {
            _mouseInside = 0;
            _mouseOver = null;
            _mouseButtons = 0;
            _steered = 0;
            _steeredX = float.NaN;
            _movedX = 0f;
            _movedY = 0f;
        }

        Interlocked.Exchange(ref _heard, 0);
        StopListening();
    }

    /// <summary>
    /// What a keyboard that has just been polled says to the menu: its presses are kept for the menu's next frame.
    /// </summary>
    /// <returns>The menu's keys that are down on it, for <see cref="Hold"/> once every keyboard has been asked.</returns>
    private MenuKeys Keys(in KeyboardState keyboard)
    {
        var held = Down(in keyboard);
        var pressed = MenuKeys.None;
        var count = Math.Min(keyboard.PressCount, KeyboardState.PressCapacity);
        for (var i = 0; i < count; i++)
        {
            var code = keyboard.GetPress(i).KeyCode;
            foreach (var (known, key) in Keyboard)
            {
                if (known == code && key != MenuKeys.Shift)
                {
                    pressed |= key;
                }
            }
        }

        if (pressed != MenuKeys.None)
        {
            Interlocked.Or(ref _pressed, (int)pressed);
        }

        return held;
    }

    /// <summary>
    /// The menu's keys that are down now, on any keyboard (<see cref="Down"/>). While a key control listens
    /// (<paramref name="listening"/>) none of them is the menu's, and those are kept from it until they are let go of.
    /// </summary>
    private void Hold(MenuKeys held, bool listening)
    {
        if (listening)
        {
            Interlocked.Or(ref _swallowed, (int)held);
            Volatile.Write(ref _held, 0);
            return;
        }

        var swallowed = (MenuKeys)Volatile.Read(ref _swallowed);
        if (swallowed != MenuKeys.None)
        {
            Volatile.Write(ref _swallowed, (int)(held & swallowed));
        }

        Volatile.Write(ref _held, (int)(held & ~swallowed));
    }

    /// <summary>
    /// What a keyboard that has just been polled says while a key control listens: its first key that is not a
    /// modifier, with the modifiers held, is kept for the menu's next frame, which makes it the hotkey. The first
    /// key heard is the one kept. Allocates nothing.
    /// </summary>
    private void Hear(in KeyboardState keyboard)
    {
        var chord = HotkeyRecorder.Heard(in keyboard);
        if (chord.IsBound)
        {
            Interlocked.CompareExchange(ref _heard, Pack(chord), 0);
        }
    }

    /// <summary>
    /// The game's pointer as its keyboards were just told of it, for the menu's next frame: where it is in the
    /// game's window, what is held, and how far the wheel turned since the last time.
    /// </summary>
    /// <param name="mouse">The pointer.</param>
    /// <param name="wheel">How far the wheel turned.</param>
    /// <param name="over">
    /// The keyboard that has the pointer, which is the keyboard of one of the game's windows: where the pointer is,
    /// is counted from that window's corner, and it is the menu's only while the menu is in that window.
    /// </param>
    private void Point(in PointerState mouse, int wheel, GameKeyboard? over)
    {
        lock (_mouseGate)
        {
            _mouseOver = over;
            _mouseX = mouse.X;
            _mouseY = mouse.Y;
            _mouseButtons = (int)mouse.Buttons;
            _mouseInside = mouse.Inside ? 1 : 0;
        }

        if (wheel != 0)
        {
            Interlocked.Add(ref _wheel, wheel);
        }
    }

    /// <summary>
    /// The pointer as the menu's capture has it (<see cref="MenuCapture"/>), for the menu's next frame: the game's
    /// pointer counts for nothing until <see cref="Unsteer"/>. The desktop holds the pointer still and hidden, so the
    /// menu's own cursor is moved by as much as the mouse moved, from the middle of the picture at first.
    /// </summary>
    /// <param name="mouse">How far it moved since the last time, what is held, and how far the wheel turned.</param>
    /// <param name="surfaceWidth">How wide the capture's surface is in the desktop's units: the display's width.</param>
    private void Steer(in CapturedPointer mouse, int surfaceWidth)
    {
        lock (_mouseGate)
        {
            _steered = 1;
            _mouseOver = null;
            _mouseInside = mouse.Inside ? 1 : 0;
            _mouseButtons = (int)mouse.Buttons;
            _movedX += mouse.MovedX;
            _movedY += mouse.MovedY;
            _steeredWidth = surfaceWidth;
        }

        if (mouse.Wheel != 0)
        {
            Interlocked.Add(ref _wheel, mouse.Wheel);
        }
    }

    /// <summary>The capture is over: the game's pointer is the menu's again, as <see cref="Point"/> tells it.</summary>
    private void Unsteer()
    {
        lock (_mouseGate)
        {
            _steered = 0;
            _mouseInside = 0;
            _mouseButtons = 0;
            _movedX = 0f;
            _movedY = 0f;
        }
    }
}
