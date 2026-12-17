using NvVkCommon.Core.Control;
using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay;

/// <summary>
/// A layer's menu over the game it is in: what of it is the same whatever the menu shows. A layer derives from
/// <see cref="GameMenu{TMenu, THost, TPresent}"/>, which draws it; this is opening and closing it, the keys and the
/// pointer that work it, and taking those from the game while it is open.
/// <para>
/// Closed, it is one read of a field in a present, and nothing of it exists until it is first opened: Dear ImGui's
/// library is loaded then, and what draws it is made at the first frame that shows it. A game whose menu is never
/// opened has none of it. When the library is not there, or cannot be loaded, opening is refused with the reason and
/// everything else goes on as it did.
/// </para>
/// </summary>
public abstract partial class GameMenu
{
    /// <summary>How often the figures of the menu's status are worked out.</summary>
    public const long StatusIntervalNs = 500_000_000;

    /// <summary>The menu moves to another swapchain when the one it is on has not shown it for this long.</summary>
    public const long MoveAfterNs = 100_000_000;

    /// <summary>How long a sentence about a save or a refusal stays in the menu.</summary>
    public const long MessageNs = 6_000_000_000;

    /// <summary>How long a save button says "Saved" after it saved.</summary>
    public const long SavedNs = 2_000_000_000;

    private readonly string _name;
    private readonly string _libraryVariable;
    private readonly string _installCommand;

    /// <summary>Held while the menu is being opened or closed from outside a frame, and while its library is loaded.</summary>
    private readonly Lock _setup = new();

    private int _open;
    private int _justOpened;
    private bool _tried;
    private string? _problem;
    private string? _library;
    private ImGuiMenu? _view;
    private string? _closeReason;
    private int _closures;
    private long _frames;
    private long _recorded;
    private long _opens;
    private long _changes;
    private long _failures;
    private long _allocated;

    private protected GameMenu(string name, string libraryVariable, string installCommand)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(libraryVariable);
        ArgumentException.ThrowIfNullOrEmpty(installCommand);
        _name = name;
        _libraryVariable = libraryVariable;
        _installCommand = installCommand;
        CaptureFactory = StartCapture;
    }

    /// <summary>True while the menu is open. What a present reads when it is not.</summary>
    public bool IsOpen => Volatile.Read(ref _open) != 0;

    /// <summary>How many frames of the menu have been drawn.</summary>
    public long Frames => Interlocked.Read(ref _frames);

    /// <summary>How many of them were recorded into a submission of the game's frame.</summary>
    public long Recorded => Interlocked.Read(ref _recorded);

    /// <summary>What the menu's frames have allocated in all: nothing, but for the changes made in it.</summary>
    public long AllocatedBytes => Interlocked.Read(ref _allocated);

    /// <summary>Why there is no menu, when it was tried and there is none.</summary>
    public string? Problem => Volatile.Read(ref _problem);

    /// <summary>Why the menu, open, is not to be seen; null while it is, or is closed.</summary>
    private protected string? DrawProblem { get => Volatile.Read(ref field); set => Volatile.Write(ref field, value); }

    /// <summary>The menu's view, once there is a menu.</summary>
    private protected ImGuiMenu? View => Volatile.Read(ref _view);

    /// <summary>The directory the layer is installed to, where Dear ImGui's library is if it is not beside the layer; null when there is none.</summary>
    protected abstract string? DataDirectory { get; }

    /// <summary>
    /// Opens or closes the menu: <paramref name="open"/>, or whichever it is not. Opening it the first time loads
    /// Dear ImGui's library and makes the menu, a few milliseconds of the present that hears the key.
    /// </summary>
    /// <returns><c>open</c> or <c>closed</c>; or an error that says why there is no menu to open.</returns>
    public ControlResult Set(bool? open)
    {
        lock (_setup)
        {
            var isOpen = IsOpen;
            var wanted = open ?? !isOpen;
            if (wanted && !isOpen)
            {
                if (!Load())
                {
                    return ControlResult.Error(_problem ?? "there is no menu");
                }

                // The key that opened it is not a key pressed in it, and where the pointer was when it was last
                // open is not where it is.
                ForgetInput();
                Volatile.Write(ref _closeReason, null);
                Volatile.Write(ref _justOpened, 1);
                Interlocked.Increment(ref _opens);
            }

            Volatile.Write(ref _open, wanted ? 1 : 0);
            if (!wanted)
            {
                StopListening();
            }

            return ControlResult.Ok(wanted ? "open" : "closed");
        }
    }

    /// <summary>What a layer's <c>status</c> says of the menu: one <c>key=value</c> to a line.</summary>
    public void AddStatus(ICollection<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        lines.Add($"menu={(IsOpen ? "open" : Problem is not null ? "unavailable" : "closed")}");
        if ((Problem ?? Volatile.Read(ref _closeReason) ?? DrawProblem) is { } problem)
        {
            lines.Add($"menu_problem={problem}");
        }

        lines.Add($"menu_frames={Frames}");
    }

    /// <summary>The menu's figures, for the log when the last device goes. Null when it was never opened.</summary>
    public string? Summary() =>
        Interlocked.Read(ref _opens) == 0 && Problem is null
            ? null
            : $"menu: menu_opened={Interlocked.Read(ref _opens)} menu_frames={Frames} menu_recorded={Recorded} menu_pointed={Pointed} menu_changes={Interlocked.Read(ref _changes)} menu_allocated_bytes={AllocatedBytes} menu_failures={Interlocked.Read(ref _failures)}";

    /// <summary>Writes a line to the layer's log. From any thread; must not block or throw.</summary>
    protected abstract void Log(string line, bool warning);

    /// <summary>Makes what the menu shows, once the toolkit's library is there.</summary>
    private protected abstract void MakeModel();

    /// <summary>True in the first frame after the menu was opened.</summary>
    private protected bool TakeJustOpened() => Interlocked.Exchange(ref _justOpened, 0) != 0;

    private protected void Close() => Volatile.Write(ref _open, 0);

    private protected void CountFrame() => Interlocked.Increment(ref _frames);

    private protected void CountRecorded() => Interlocked.Increment(ref _recorded);

    private protected void CountChange() => Interlocked.Increment(ref _changes);

    private protected void CountFailure() => Interlocked.Increment(ref _failures);

    private protected void CountAllocated(long bytes) => Interlocked.Add(ref _allocated, bytes);

    /// <summary>Closes a menu that cannot be drawn, and says why: in the log the first few times, and to <c>status</c>.</summary>
    private protected void Fail(string what)
    {
        Close();
        StopListening();
        CountFailure();
        Volatile.Write(ref _closeReason, $"it was closed: {what}");
        if (Interlocked.Increment(ref _closures) <= 5)
        {
            Log($"menu: closed: {what}", warning: true);
        }
    }

    /// <summary>Under <see cref="_setup"/>: the library and the menu, made once; or why there is none, found out once.</summary>
    private bool Load()
    {
        if (_view is not null)
        {
            return true;
        }

        if (_tried)
        {
            return false;
        }

        _tried = true;
        string? problem = null;
        try
        {
            var path = ImGuiLibrary.Find(_libraryVariable, DataDirectory, out problem);
            if (path is null)
            {
                problem ??= $"Dear ImGui's library, {ImGuiLibrary.FileName}, is not beside the layer: '{_installCommand}' puts it there";
            }
            else if (!ImGuiLibrary.TryLoad(path, out var why))
            {
                problem = $"Dear ImGui's library could not be loaded from {path}: {why}";
            }
            else
            {
                _library = path;
                MakeModel();
                Volatile.Write(ref _view, ImGuiMenu.Create());
            }
        }
#pragma warning disable CA1031 // Whatever it is, there is no menu and the game goes on.
        catch (Exception e)
#pragma warning restore CA1031
        {
            problem = $"it could not be made: {e.GetType().Name}: {e.Message}";
        }

        if (problem is not null)
        {
            Volatile.Write(ref _problem, problem);
            Log($"menu: none: {problem}", warning: true);
            return false;
        }

        Log($"menu: Dear ImGui {ImGuiLibrary.Version} from {_library}", warning: false);
        return true;
    }
}
