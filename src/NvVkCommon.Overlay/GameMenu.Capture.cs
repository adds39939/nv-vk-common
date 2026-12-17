using NvVkCommon.Core.Settings;
using NvVkCommon.Input;

namespace NvVkCommon.Overlay;

// The look at the game's keyboards, and the menu's capture: the keyboard and the pointer taken from the game while the
// menu is open.
#pragma warning disable CA1001 // Its timer goes with the capture it watches. The object itself is there for as long as the game is.
public abstract partial class GameMenu
#pragma warning restore CA1001
{
    /// <summary>
    /// The menu's capture (<see cref="MenuCapture"/>) is given up when the game has not presented for this long: it is
    /// polled only as the game presents, and a game that has stopped (hung, or busy loading) would otherwise keep the
    /// desktop's keyboard and pointer, which reach nothing else while it has them. A timer looks this often, and only
    /// while there is a capture.
    /// </summary>
    public const int CaptureTimeoutMs = 1000;

    /// <summary>
    /// A capture that took the keyboard is given up this soon when the game stopped presenting as it lost the
    /// keyboard (within <see cref="KeyboardSettleMs"/> of the capture being shown): some games draw nothing while
    /// their window is not the active one, and would show no menu to work. The game has its keyboard back, and from
    /// then on the menu takes the pointer alone in this process (<see cref="KeyboardStaysWithGame"/>). A game that
    /// merely stalls for this long just after the menu opened is taken for one too, and keeps its keyboard for nothing.
    /// </summary>
    public const int DefaultKeyboardTimeoutMs = 300;

    /// <summary>A game that last presented within this long of losing the keyboard stopped because it lost it.</summary>
    public const int KeyboardSettleMs = 500;

    // The menu's capture. Touched only by whoever holds _looking: a present, or the timer that gives it up.
    private int _looking;
    private int _captureWanted = 1;
    private MenuCapture? _capture;
    private bool _captureTried;
    private bool _captureSaid;
    private long _capturePolledMs;
    private long _captureShownMs;
    private Timer? _captureTimer;
    private long _captures;
    private int _keyboardStays;

    /// <summary>How many times the menu has had the keyboard and the pointer to itself.</summary>
    public long Captures => Interlocked.Read(ref _captures);

    /// <summary>The menu takes the keyboard and the pointer while it is open, where the desktop lets it. It does, unless the layer was told otherwise.</summary>
    public bool CaptureWanted
    {
        get => Volatile.Read(ref _captureWanted) != 0;
        set => Volatile.Write(ref _captureWanted, value ? 1 : 0);
    }

    /// <summary>
    /// The game stopped presenting when the menu took the keyboard from it, so the menu leaves it the keyboard from
    /// now on and takes the pointer alone: the game is sent the menu's keys too, as on a desktop with no capture.
    /// </summary>
    public bool KeyboardStaysWithGame
    {
        get => Volatile.Read(ref _keyboardStays) != 0;
        set => Volatile.Write(ref _keyboardStays, value ? 1 : 0);
    }

    /// <summary>
    /// <see cref="DefaultKeyboardTimeoutMs"/>, but for tests, whose presents are a test's steps and may be far apart: more
    /// than <see cref="CaptureTimeoutMs"/> and no capture is given up for the keyboard's sake.
    /// </summary>
    public int KeyboardTimeoutMs { get; set; } = DefaultKeyboardTimeoutMs;

    /// <summary>
    /// Makes the menu's capture when the menu opens: by default a Wayland surface of the layer's own, where the game is on
    /// Wayland. Null where there is none to be had. Its second argument is false for a capture of the pointer alone
    /// (<see cref="KeyboardStaysWithGame"/>). Tests give one of their own.
    /// </summary>
    public Func<GameKeyboard[], bool, MenuCapture?> CaptureFactory { get; set; }

    /// <summary>
    /// One look at the game's keyboards, and while the menu is open at its capture: what they say is kept for the menu's
    /// next frame. Called by the thread that presents, before the present; allocates nothing but when the menu opens or
    /// closes.
    /// </summary>
    /// <param name="keyboards">The keyboards of the game's windows. Each is polled.</param>
    /// <param name="menuKey">The key that opens and closes the menu.</param>
    /// <param name="toggleKey">The key that switches what the layer does on and off.</param>
    /// <param name="nowNs">The time.</param>
    /// <returns>
    /// The hotkeys that were pressed, for the layer to act on: <see cref="Set"/> for the menu's, and then
    /// <see cref="EndCapture"/> if that closed it.
    /// </returns>
    public HotkeyActions Look(GameKeyboard[] keyboards, KeyChord menuKey, KeyChord toggleKey, long nowNs)
    {
        ArgumentNullException.ThrowIfNull(keyboards);
        if (Interlocked.CompareExchange(ref _looking, 1, 0) != 0)
        {
            // The timer is giving a capture up at this moment: the next present looks.
            return HotkeyActions.None;
        }

        try
        {
            var tracker = new HotkeyTracker(menuKey, toggleKey);
            var fired = HotkeyActions.None;
            var held = MenuKeys.None;
            var mouse = default(PointerState);
            GameKeyboard? over = null;
            var wheel = 0;

            // The pointer is followed only while the menu is open; a keyboard told otherwise gives its own back.
            // While the menu is open it takes the keyboard and the pointer from the game, where it can: what the
            // capture has, the game's keyboards are not told of.
            var open = IsOpen;
            MenuCapture? capture = null;
            if (open)
            {
                capture = PollCapture(keyboards);
            }
            else
            {
                EndCaptureOfClosedMenu();
            }

            // While one of the menu's key controls listens, the next key pressed is for it alone: it neither fires
            // a hotkey nor works the menu.
            var listening = open && IsListening(nowNs);
            foreach (var keyboard in keyboards)
            {
                keyboard.WatchPointer = open;
                keyboard.Poll(nowNs);
                if (listening)
                {
                    Hear(in keyboard.State);
                }
                else
                {
                    fired |= tracker.Update(in keyboard.State);
                }

                if (open)
                {
                    held |= listening ? Down(in keyboard.State) : Keys(in keyboard.State);
                    ref readonly var pointed = ref keyboard.Mouse;
                    wheel += pointed.Wheel;
                    if (pointed.Inside && !mouse.Inside)
                    {
                        mouse = pointed;
                        over = keyboard;
                    }
                }
            }

            if (capture is { State: CaptureState.Captured })
            {
                if (listening)
                {
                    Hear(in capture.Keys);
                    held |= Down(in capture.Keys);
                }
                else
                {
                    fired |= tracker.Update(in capture.Keys);
                    held |= Keys(in capture.Keys);
                }
            }

            if (capture is { State: CaptureState.Captured, Mouse.Inside: true })
            {
                Steer(in capture.Mouse, capture.SurfaceWidth);
            }
            else if (open)
            {
                // Not the capture's pointer (yet, or not at all: its surface is on another display than the
                // pointer, where the desktop put it): the game's works the menu as it does without one.
                Unsteer();
                Point(in mouse, wheel, over);
            }

            Hold(held, listening);
            return fired;
        }
        finally
        {
            Volatile.Write(ref _looking, 0);
        }
    }

    /// <summary>
    /// Gives the game its keyboard and pointer back now, not at the next look: for a menu that a hotkey has just closed,
    /// and for a game whose last device is gone, after which nothing looks.
    /// </summary>
    public void EndCapture()
    {
        if (Interlocked.CompareExchange(ref _looking, 1, 0) != 0)
        {
            return;
        }

        try
        {
            EndCaptureOfClosedMenu();
        }
        finally
        {
            Volatile.Write(ref _looking, 0);
        }
    }

    /// <summary>This process is the child of a fork: a look the parent was in the middle of then is no thread's of this one.</summary>
    public void OnFork() => Volatile.Write(ref _looking, 0);

    /// <summary>
    /// The menu's capture, once the menu is open: made the first time (once for each opening of the menu: one the
    /// desktop refuses is not asked for again until the menu opens again), and polled. One that has failed is given up,
    /// and the game has its keyboard and pointer back. Called by the present that holds <c>_looking</c>.
    /// </summary>
    private MenuCapture? PollCapture(GameKeyboard[] keyboards)
    {
        var capture = _capture;
        if (capture is null)
        {
            if (_captureTried)
            {
                return null;
            }

            _captureTried = true;
            try
            {
                capture = CaptureWanted ? CaptureFactory(keyboards, !KeyboardStaysWithGame) : null;
            }
#pragma warning disable CA1031 // The menu works without it.
            catch (Exception e)
#pragma warning restore CA1031
            {
                CountFailure();
                Log($"menu: the keyboard and the pointer are the game's too: {e.Message}", warning: true);
                return null;
            }

            if (capture is null)
            {
                return null;
            }

            _capture = capture;
            _captureSaid = false;
            Volatile.Write(ref _capturePolledMs, Environment.TickCount64);

            // One that has the keyboard is looked at sooner: a game that stops when it loses it shows nothing meanwhile.
            var every = (capture.TakesKeyboard ? Math.Min(KeyboardTimeoutMs, CaptureTimeoutMs) : CaptureTimeoutMs) / 4;
            _captureTimer = new Timer(static menu => ((GameMenu)menu!).WatchCapture(), this, every, every);
        }

        capture.Poll();
        var now = Environment.TickCount64;
        Volatile.Write(ref _capturePolledMs, now);
        switch (capture.State)
        {
            case CaptureState.Captured when !_captureSaid:
                _captureSaid = true;
                _captureShownMs = now;
                Interlocked.Increment(ref _captures);
                Log(
                    capture.TakesKeyboard
                        ? "menu: has the keyboard and the pointer while it is open: the game is sent neither"
                        : "menu: has the pointer while it is open: the keyboard stays with the game, which is sent the menu's keys too",
                    warning: false);
                break;
            case CaptureState.Unavailable or CaptureState.Lost:
                DropCapture($"menu: the keyboard and the pointer are the game's too: {capture.Problem ?? "the capture ended"}");
                return null;
        }

        return capture;
    }

    /// <summary>The menu is closed: its capture goes, and the next opening asks for one again.</summary>
    private void EndCaptureOfClosedMenu()
    {
        DropCapture(null);
        _captureTried = false;
    }

    /// <summary>Gives the game its keyboard and pointer back, saying why where there is something to say.</summary>
    private void DropCapture(string? why)
    {
        var capture = _capture;
        if (capture is null)
        {
            return;
        }

        _capture = null;
        _captureTimer?.Dispose();
        _captureTimer = null;
        capture.Dispose();
        Unsteer();
        if (why is not null)
        {
            Log(why, warning: true);
        }
    }

    /// <summary>
    /// The timer's look: a capture the game has stopped polling is given up, unless a present is polling it now. One
    /// that the game stopped polling as it lost the keyboard is given up sooner, and the next is of the pointer alone:
    /// the menu, still open, asks for it as soon as the game presents again.
    /// </summary>
    private void WatchCapture()
    {
        if (Environment.TickCount64 - Volatile.Read(ref _capturePolledMs) < Math.Min(KeyboardTimeoutMs, CaptureTimeoutMs) || Interlocked.CompareExchange(ref _looking, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var polled = Volatile.Read(ref _capturePolledMs);
            var idle = Environment.TickCount64 - polled;
            if (_capture is { TakesKeyboard: true } && _captureSaid && idle >= KeyboardTimeoutMs && polled - _captureShownMs < KeyboardSettleMs)
            {
                KeyboardStaysWithGame = true;
                DropCapture(FormattableString.Invariant($"menu: the game stopped presenting when the menu took the keyboard ({idle} ms without a present): it has the keyboard back, and the menu takes the pointer alone from now on"));
                _captureTried = false;
            }
            else if (_capture is not null && idle >= CaptureTimeoutMs)
            {
                var what = _capture.TakesKeyboard ? "the keyboard and the pointer are" : "the pointer is";
                DropCapture(FormattableString.Invariant($"menu: the game has not presented for {CaptureTimeoutMs} ms: {what} given back to the desktop"));
            }
        }
#pragma warning disable CA1031 // A timer's thread has nobody to throw to.
        catch (Exception)
#pragma warning restore CA1031
        {
            CountFailure();
        }
        finally
        {
            Volatile.Write(ref _looking, 0);
        }
    }

    /// <summary>
    /// The default capture: a surface of the layer's own on the desktop's Wayland connection, where the game is on
    /// Wayland (one of its keyboards is a Wayland one), at the socket libwayland would connect to. The layer is in the
    /// game's process, so this is the environment the game's own libwayland read.
    /// </summary>
    private WaylandMenuCapture? StartCapture(GameKeyboard[] keyboards, bool keyboardToo)
    {
        foreach (var keyboard in keyboards)
        {
            if (keyboard is WaylandKeyboard)
            {
                return WaylandMenuCapture.TryStart(WaylandMenuCapture.SocketPath(Environment.GetEnvironmentVariable), _name, keyboardToo);
            }
        }

        return null;
    }
}
