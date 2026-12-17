using NvVkCommon.Core.Control;
using NvVkCommon.Core.Settings;
using NvVkCommon.Vulkan;
using Vortice.Vulkan;

namespace NvVkCommon.Overlay;

/// <summary>
/// A layer's menu, drawn over the game: while it is open it is in every frame of one swapchain. A layer derives from this
/// once and keeps the one object, saying where its swapchains and its settings are and what its pages are to be told;
/// its present then calls <see cref="Begin"/>, has <see cref="Overlay"/> record into the frame, and calls <see cref="End"/>.
/// <para>
/// There is one menu in a process, shown on one swapchain at a time: the first one presented after it was
/// opened, and another only when that one is no longer presented (a window that is resized makes swapchain after
/// swapchain). Two threads that present at once do not both draw it: the toolkit is one, and the one that finds the
/// menu taken presents without it.
/// </para>
/// <para>
/// A frame of the open menu allocates nothing. A change made in it allocates what a change made any other way does
/// (the new settings), which is counted here and kept out of what a present is said to allocate.
/// </para>
/// </summary>
/// <typeparam name="TMenu">What the menu shows.</typeparam>
/// <typeparam name="THost">The layer's swapchains.</typeparam>
/// <typeparam name="TPresent">What the layer knows a present by: its state for the device, say.</typeparam>
public abstract unsafe class GameMenu<TMenu, THost, TPresent> : GameMenu
    where TMenu : MenuModel
    where THost : MenuHost
{
    /// <summary>Held from the menu's frame until that frame's triangles are recorded, and by whatever destroys what draws it.</summary>
    private readonly Lock _gate = new();

    private readonly Drawer _drawn;
    private TMenu? _model;
    private MenuRenderer? _renderer;
    private THost? _shownOn;
    private THost? _describes;
    private long _lastFrameNs;
    private long _statusNs;
    private long _statusFrames;
    private long _messageUntilNs;
    private long _savedUntilNs;

    /// <param name="name">The layer's name: what the desktop is told the surface is that takes the keyboard and the pointer.</param>
    /// <param name="libraryVariable">The environment variable that names Dear ImGui's library, for a layer that is run from where it was built and for tests.</param>
    /// <param name="installCommand">The command that puts the library beside the layer ("nvhdr install").</param>
    protected GameMenu(string name, string libraryVariable, string installCommand)
        : base(name, libraryVariable, installCommand) => _drawn = new Drawer(this);

    /// <summary>What the menu shows, once there is a menu.</summary>
    public TMenu? Model => Volatile.Read(ref _model);

    /// <summary>What draws the frame <see cref="Begin"/> made, into the submission of the frame it is shown in.</summary>
    public IFrameOverlay Overlay => _drawn;

    /// <summary>The settings of the game, for the menu's buttons and its hotkeys; null before there are any, and then nothing is drawn.</summary>
    protected abstract IMenuSettings? Settings { get; }

    /// <summary>
    /// A present while the menu is open: draws the menu's frame for one of its swapchains, and carries out what was
    /// changed in it, before the present reads the settings. When a swapchain is returned, the caller has
    /// <see cref="Overlay"/> record into that swapchain's frame and then calls <see cref="End"/>, whatever happens
    /// in between.
    /// </summary>
    /// <param name="present">What the layer knows the present by.</param>
    /// <param name="info">The game's present info.</param>
    /// <param name="nowNs">The time.</param>
    /// <param name="allocated">The bytes this allocated: none, unless something was changed in the menu.</param>
    /// <returns>The swapchain whose frame gets the menu, or null when none does this time.</returns>
    public THost? Begin(TPresent present, VkPresentInfoKHR* info, long nowNs, out long allocated)
    {
        allocated = 0;
        if (!_gate.TryEnter())
        {
            // Another thread is drawing it into its own present.
            return null;
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        THost? shown = null;
        try
        {
            shown = Frame(present, info, nowNs);
        }
#pragma warning disable CA1031 // A menu that cannot be drawn is a frame without it, and then a menu that is closed.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Fail($"its frame failed: {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated != 0)
            {
                CountAllocated(allocated);
            }

            if (shown is null)
            {
                _gate.Exit();
            }
        }

        return shown;
    }

    /// <summary>After <see cref="Begin"/> returned a swapchain and the menu's frame has been submitted, or has not.</summary>
    public void End()
    {
        _drawn.Clear();
        _gate.Exit();
    }

    /// <summary>
    /// The menu is not drawn on this swapchain, now or later: said once, in the log and to <c>status</c>, and the
    /// swapchain is passed over from then on. What drew it there, if anything did, is destroyed when the GPU has
    /// finished every frame it is in, and otherwise given up as it is. With the gate held: from the menu's own frame, or
    /// from the present between <see cref="Begin"/> and <see cref="End"/>.
    /// </summary>
    public void Refuse(TPresent present, THost swapchain, string why)
    {
        ArgumentNullException.ThrowIfNull(swapchain);
        try
        {
            if (swapchain.NoMenu is not null)
            {
                return;
            }

            var problem = $"it cannot be drawn on swapchain {NameOf(present, swapchain)}: {why}";
            swapchain.NoMenu = problem;
            CountFailure();
            DrawProblem = problem;
            Log($"menu: {problem}", warning: true);
            if (ReferenceEquals(_shownOn, swapchain))
            {
                _drawn.Clear();
                var renderer = _renderer;
                _renderer = null;
                Volatile.Write(ref _shownOn, null);
                if (swapchain.OverlaysFinished())
                {
                    // Nothing submitted names what it made; what was recorded and not submitted never will be.
                    renderer?.Dispose();
                }
                else
                {
                    renderer?.Abandon();
                }
            }
        }
#pragma warning disable CA1031 // Called from a present's clean-up: nothing may leave it.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    /// <summary>
    /// A swapchain's images are going: what draws the menu on them goes first. <paramref name="idle"/> says that
    /// the GPU has finished everything submitted for the swapchain; when it has not, what was made is left alone.
    /// </summary>
    public void OnSwapchainReleased(THost swapchain, bool idle)
    {
        ArgumentNullException.ThrowIfNull(swapchain);
        if (Volatile.Read(ref _shownOn) is null && Volatile.Read(ref _describes) is null && swapchain.NoMenu is null)
        {
            return;
        }

        try
        {
            lock (_gate)
            {
                if (ReferenceEquals(_describes, swapchain))
                {
                    _describes = null;
                }

                if (swapchain.NoMenu is { } reason && ReferenceEquals(DrawProblem, reason))
                {
                    // The swapchain it could not be drawn on is gone, and the reason with it.
                    DrawProblem = null;
                }

                if (!ReferenceEquals(_shownOn, swapchain))
                {
                    return;
                }

                var renderer = _renderer;
                _renderer = null;
                DrawProblem = null;
                Volatile.Write(ref _shownOn, null);
                if (idle)
                {
                    renderer?.Dispose();
                }
                else
                {
                    renderer?.Abandon();
                }
            }
        }
#pragma warning disable CA1031 // The swapchain is destroyed whether or not this could be.
        catch (Exception)
#pragma warning restore CA1031
        {
            CountFailure();
        }
    }

    /// <summary>Makes what the menu shows: once, when it is first opened.</summary>
    protected abstract TMenu CreateModel();

    /// <summary>The swapchain a present names, where the layer keeps it and this present may draw the menu on it. Must allocate nothing.</summary>
    protected abstract THost? Find(TPresent present, nint swapchain);

    /// <summary>What a swapchain is called in the log and in <c>status</c>.</summary>
    protected abstract string NameOf(TPresent present, THost swapchain);

    /// <summary>
    /// Makes what draws the menu on a swapchain, when it is first shown there: <see cref="MenuRenderer.Create"/> with the
    /// device and the swapchain's images, and whatever else drawing on it needs.
    /// </summary>
    /// <exception cref="InvalidOperationException">The menu cannot be drawn on it; the message says why.</exception>
    protected abstract MenuRenderer CreateRenderer(TPresent present, THost swapchain);

    /// <summary>
    /// Before a frame: puts the settings in force into <paramref name="menu"/>, the layer's own,
    /// <see cref="MenuModel.Overlay"/> and the hotkeys (<see cref="MenuModel.SetKey"/>), so that a change made any other
    /// way moves its controls. Must allocate nothing.
    /// </summary>
    protected abstract void Read(TMenu menu);

    /// <summary>
    /// After a frame: puts in force what the person changed in <paramref name="menu"/> since <see cref="Read"/>. The
    /// present the frame is for reads the settings after this.
    /// </summary>
    /// <returns>Null when nothing was changed; a refusal is shown in the menu.</returns>
    protected abstract ControlResult? Take(TMenu menu);

    /// <summary>
    /// Fills in what the menu says of the swapchain it is on: when it comes to it, and every <see cref="StatusIntervalNs"/>.
    /// </summary>
    /// <param name="present">What the layer knows the present by.</param>
    /// <param name="swapchain">The swapchain.</param>
    /// <param name="menu">What the menu shows.</param>
    /// <param name="anew">It is another swapchain than the last time: what is said of it once is to be said.</param>
    /// <param name="framesPerSecond">How many frames a second have had the menu since the last time, or null when that is not known.</param>
    protected abstract void Describe(TPresent present, THost swapchain, TMenu menu, bool anew, float? framesPerSecond);

    /// <summary>The menu is about to be shown on another swapchain, and has not been drawn there yet.</summary>
    protected virtual void OnMoved()
    {
    }

    /// <summary>A frame of the menu has been made, and what was changed in it has been taken. Must allocate nothing.</summary>
    protected virtual void OnFrame(TMenu menu)
    {
    }

    /// <summary>Counts or logs something the menu did to the settings, and returns <paramref name="result"/>.</summary>
    /// <param name="what">What it did, in a few words.</param>
    /// <param name="result">How that ended.</param>
    protected virtual ControlResult Note(string what, ControlResult result) => result;

    /// <summary>The swapchain is the one the menu is shown on.</summary>
    protected bool IsShownOn(THost swapchain) => ReferenceEquals(Volatile.Read(ref _shownOn), swapchain);

    private protected override void MakeModel() => Volatile.Write(ref _model, CreateModel());

    private THost? Frame(TPresent present, VkPresentInfoKHR* info, long nowNs)
    {
        var view = View;
        var model = _model;
        var settings = Settings;
        if (!IsOpen || view is null || model is null || settings is null || info->pSwapchains == null)
        {
            return null;
        }

        // The swapchain that has it keeps it; without one, the first swapchain of this present that may takes it.
        var shownOn = _shownOn;
        THost? chosen = null;
        THost? refused = null;
        for (var i = 0u; i < info->swapchainCount; i++)
        {
            var found = Find(present, (nint)info->pSwapchains[i].Handle);
            if (found is null)
            {
                continue;
            }

            if (found.NoMenu is not null)
            {
                // One it cannot be drawn on is passed over: another of the game's may have it.
                refused ??= found;
                continue;
            }

            if (ReferenceEquals(found, shownOn))
            {
                chosen = found;
                break;
            }

            chosen ??= found;
        }

        if (chosen is null)
        {
            if (refused is not null && shownOn is null)
            {
                // Open and nowhere to be seen: status says why, for as long as that is so.
                DrawProblem = refused.NoMenu;
            }

            return null;
        }

        if (!ReferenceEquals(chosen, shownOn))
        {
            if (shownOn is not null)
            {
                // It is another swapchain's. That one may be a window still being presented, which keeps the menu,
                // or one the game has replaced and not destroyed yet. What drew the menu there is destroyed only
                // when the GPU has finished the frames it is in; this thread does not wait for that.
                if (nowNs - _lastFrameNs < MoveAfterNs || (_renderer is not null && !shownOn.OverlaysFinished()))
                {
                    return null;
                }

                _renderer?.Dispose();
                _renderer = null;
            }

            OnMoved();
            Volatile.Write(ref _shownOn, chosen);
            _lastFrameNs = 0;
        }

        if (_renderer is null)
        {
            try
            {
                _renderer = CreateRenderer(present, chosen);
                DrawProblem = null;
            }
#pragma warning disable CA1031 // Said once for the swapchain; the game goes on without a menu on it.
            catch (Exception e)
#pragma warning restore CA1031
            {
                Refuse(present, chosen, e.Message);
                return null;
            }
        }

        if (TakeJustOpened())
        {
            view.Opened();
            model.Recording = null;
            _lastFrameNs = 0;
            _statusNs = 0;
        }

        // A key heard for the control that listens: made the hotkey before what is in force is read, so that this
        // frame shows it.
        if (TakeHeard(out var heard) && model.Recording is { } listening)
        {
            model.Recording = null;
            Record(listening, heard, model, settings, nowNs);
        }

        // What is in force is what the menu shows: a change made over the socket or with a hotkey moves its sliders.
        Read(model);
        model.Requests = MenuRequests.None;
        var anew = !ReferenceEquals(_describes, chosen);
        if (anew || _statusNs == 0 || nowNs - _statusNs >= StatusIntervalNs)
        {
            float? rate = anew || _statusNs == 0 || nowNs <= _statusNs ? null : _statusFrames * 1e9f / (nowNs - _statusNs);
            _describes = chosen;
            Describe(present, chosen, model, anew, rate);
            _statusNs = nowNs;
            _statusFrames = 0;
        }

        if (_messageUntilNs != 0 && nowNs >= _messageUntilNs)
        {
            model.Message.Clear();
            _messageUntilNs = 0;
        }

        if (_savedUntilNs != 0 && nowNs >= _savedUntilNs)
        {
            model.Saved = MenuRequests.None;
            _savedUntilNs = 0;
        }

        var input = TakeInput(chosen, model.Overlay.PointerScale, _lastFrameNs == 0 ? 1f / 60f : (nowNs - _lastFrameNs) / 1e9f);
        _lastFrameNs = nowNs;
        view.Frame(model, in input);
        CountFrame();
        _statusFrames++;

        // In the settings before this present reads them: the frame the menu is drawn into has them.
        if (Take(model) is { } changed)
        {
            CountChange();
            if (!changed.Succeeded)
            {
                Say(model, changed.Text, nowNs);
            }
        }

        var requests = model.Requests;
        if (requests != MenuRequests.None)
        {
            Act(requests, model, settings, nowNs);
        }

        Listen(model.Recording, nowNs);
        OnFrame(model);
        _drawn.Set(_renderer, view, model.WhiteNits);
        return chosen;
    }

    private void Act(MenuRequests requests, TMenu model, IMenuSettings settings, long nowNs)
    {
        if ((requests & MenuRequests.SaveForGame) != 0)
        {
            var changed = settings.HasChanges;
            Saved(model, MenuRequests.SaveForGame, changed, Note("menu save game", settings.Save(game: true)), nowNs);
        }

        if ((requests & MenuRequests.SaveForAll) != 0)
        {
            var changed = settings.HasChanges;
            Saved(model, MenuRequests.SaveForAll, changed, Note("menu save", settings.Save(game: false)), nowNs);
        }

        if ((requests & MenuRequests.Reset) != 0)
        {
            var reset = Note("menu reset", settings.Unset(null));
            Say(model, reset.Succeeded ? "every change made while the game runs has been taken back" : reset.Text, nowNs);
        }

        if ((requests & MenuRequests.DefaultKeys) != 0)
        {
            Say(model, Note("menu default keys", settings.DefaultHotkeys()).Text, nowNs);
        }

        if ((requests & MenuRequests.Close) != 0)
        {
            Close();
        }
    }

    /// <summary>
    /// The key heard for a key control, made the hotkey it is for, and kept: a key the menu is worked with is refused,
    /// as it would be two things at once, and Escape alone is no key at all.
    /// </summary>
    private void Record(Hotkey which, KeyChord chord, TMenu model, IMenuSettings settings, long nowNs)
    {
        if (IsEscape(chord))
        {
            return;
        }

        if (WorksTheMenu(chord))
        {
            Say(model, $"{new KeyChord(KeyModifiers.None, chord.KeyCode)} is one of the menu's keys: choose another", nowNs);
            return;
        }

        Say(model, Note(which == Hotkey.Menu ? "menu key" : "menu toggle key", settings.SetHotkey(which, chord)).Text, nowNs);
    }

    /// <summary>
    /// A save that wrote shows on its button for a moment, with nothing below. One that did not says why, and so does
    /// one with nothing to write (<paramref name="changed"/> false), which a "Saved" would make out wrote something.
    /// </summary>
    private void Saved(TMenu model, MenuRequests button, bool changed, ControlResult result, long nowNs)
    {
        if (!result.Succeeded || !changed)
        {
            model.Saved = MenuRequests.None;
            _savedUntilNs = 0;
            Say(model, result.Text, nowNs);
            return;
        }

        model.Saved = button;
        _savedUntilNs = nowNs + SavedNs;
        model.Message.Clear();
        _messageUntilNs = 0;
    }

    private void Say(TMenu model, string? text, long nowNs)
    {
        if (text is { Length: > 0 })
        {
            model.Message.Set(text);
            _messageUntilNs = nowNs + MessageNs;
        }
    }

    /// <summary>Records the frame <see cref="Frame"/> made. Told what to draw with while the gate is held, and nothing outside it.</summary>
    private sealed class Drawer(GameMenu<TMenu, THost, TPresent> menu) : IFrameOverlay
    {
        private MenuRenderer? _with;
        private ImGuiMenu? _what;
        private float _whiteNits;

        public void Set(MenuRenderer? renderer, ImGuiMenu view, float whiteNits)
        {
            _with = renderer;
            _what = view;
            _whiteNits = whiteNits;
        }

        public void Clear()
        {
            _with = null;
            _what = null;
        }

        public bool Record(VkCommandBuffer commands, int image)
        {
            if (_with is not { } renderer || _what is not { } view)
            {
                return false;
            }

            try
            {
                var recorded = renderer.Record(commands, image, view.DrawData, _whiteNits);
                if (recorded)
                {
                    menu.CountRecorded();
                }

                return recorded;
            }
#pragma warning disable CA1031 // The frame goes without the menu, and the menu is closed: what was half recorded is not submitted.
            catch (Exception e)
#pragma warning restore CA1031
            {
                menu.Fail($"it could not be recorded: {e.GetType().Name}: {e.Message}");
                return false;
            }
        }
    }
}
