using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay;

/// <summary>What a person asked of the menu in a frame, other than a value.</summary>
[Flags]
public enum MenuRequests
{
    None = 0,

    /// <summary>Write the changes into this game's profile.</summary>
    SaveForGame = 1,

    /// <summary>Write the changes into the settings of every game.</summary>
    SaveForAll = 2,

    /// <summary>Take back every change made while the game runs.</summary>
    Reset = 4,

    /// <summary>Close the menu.</summary>
    Close = 8,

    /// <summary>Bring back the default hotkeys.</summary>
    DefaultKeys = 16,
}

/// <summary>
/// What a menu shows, and what a person has asked of it. A layer's menu is a class of its own that derives from this: it
/// holds the layer's settings, makes the controls that change them, and gives its pages to <see cref="Show"/>, among them
/// <see cref="MenuSettings"/>, which is ready made. It names no toolkit, no window system and no Vulkan.
/// <para>
/// The host (<see cref="GameMenu{TMenu, THost, TPresent}"/>, or another program) puts the settings in force into the
/// model before a frame of the menu, and afterwards takes what the frame changed, and <see cref="Requests"/>. Values are
/// changed through <see cref="MenuControl.Set"/>, which holds every control to its limits and steps whatever the view does.
/// </para>
/// <para>Nothing here allocates once the model is made.</para>
/// </summary>
public abstract class MenuModel
{
    /// <summary>BT.2408's reference white: where an HDR game puts the white of its own interface.</summary>
    public const float ReferenceWhiteNits = 203f;

    private readonly byte[] _title;
    private MenuPage[] _pages;
    private MenuPage _page;
    private KeyChord _menuKey;
    private KeyChord _toggleKey;

    /// <param name="title">What the menu's window is called: the layer's name.</param>
    /// <param name="toggleKey">The label of the key that switches what the layer does on and off ("Conversion on/off key").</param>
    /// <param name="standardWhite">
    /// The label of the tick box that has the menu as bright as <see cref="StandardWhiteNits"/> ("Standard HDR brightness").
    /// </param>
    protected MenuModel(string title, string toggleKey, string standardWhite = "Standard HDR brightness")
    {
        ArgumentException.ThrowIfNullOrEmpty(title);
        _title = MenuText.Terminated(title);
        MenuSettings = new MenuSettingsPage(this, toggleKey, standardWhite);
        _pages = [MenuSettings];
        _page = MenuSettings;
    }

    /// <summary>What the menu's window is called: UTF-8, followed in memory by a zero that the span does not count.</summary>
    public ReadOnlySpan<byte> Title => _title.AsSpan(0, _title.Length - 1);

    /// <summary>The pages, in the order of their tabs.</summary>
    public ReadOnlySpan<MenuPage> Pages => _pages;

    /// <summary>The page of the menu's own settings. <see cref="Show"/> puts it where the layer wants it.</summary>
    public MenuSettingsPage MenuSettings { get; }

    /// <summary>How the menu itself is drawn. A change by the person is written here.</summary>
    public OverlayOptions Overlay { get; set; } = OverlayOptions.Default;

    /// <summary>The page that is open: the first, until another is turned to. The view writes it; it does not follow it.</summary>
    public MenuPage Page
    {
        get => _page;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _page = value;
        }
    }

    /// <summary>
    /// The hotkey whose control listens for a key, or null when none does: one at a time. The host hears the next key
    /// pressed, makes it that hotkey, and puts this back to null; leaving the page stops it too.
    /// </summary>
    public Hotkey? Recording { get; set; }

    /// <summary>What the person asked for since the host last cleared it.</summary>
    public MenuRequests Requests { get; set; }

    /// <summary>
    /// The save button that saved a moment ago (<see cref="MenuRequests.SaveForGame"/> or
    /// <see cref="MenuRequests.SaveForAll"/>), which says "Saved" until the host clears it; none otherwise. A save that
    /// fails says why in <see cref="Message"/> instead.
    /// </summary>
    public MenuRequests Saved { get; set; }

    /// <summary>The game, as the settings know it.</summary>
    public MenuLine Game { get; } = new();

    /// <summary>What the last thing asked for did, or why it could not be done: a save that worked shows on its button.</summary>
    public MenuLine Message { get; } = new();

    /// <summary>
    /// The luminance of the menu's white on an HDR picture where its settings give it none of its own (their brightness
    /// is 0): <see cref="ReferenceWhiteNits"/>, unless the layer has a better one.
    /// </summary>
    public virtual float StandardWhiteNits => ReferenceWhiteNits;

    /// <summary>The luminance of the menu's white on an HDR picture: what was set, or <see cref="StandardWhiteNits"/>.</summary>
    public float WhiteNits => Overlay.BrightnessNits == 0f ? StandardWhiteNits : Overlay.BrightnessNits;

    private MenuLine MenuKeyName { get; } = new();

    private MenuLine ToggleKeyName { get; } = new();

    /// <summary>The name of a hotkey, as its control shows it ("Shift+F6"). Empty for one that is bound to no key.</summary>
    public MenuLine KeyName(Hotkey which) => which == Hotkey.Toggle ? ToggleKeyName : MenuKeyName;

    /// <summary>Has a hotkey's control show <paramref name="chord"/>. Makes a string only when that is another key than before.</summary>
    public void SetKey(Hotkey which, KeyChord chord)
    {
        ref var shown = ref which == Hotkey.Toggle ? ref _toggleKey : ref _menuKey;
        var name = KeyName(which);
        if (chord != shown || (chord.IsBound && name.IsEmpty))
        {
            shown = chord;
            name.Set(chord.ToString());
        }
    }

    /// <summary>
    /// Draws over the game's picture and behind the menu, every frame the menu is open: nothing, unless this is
    /// overridden. Called after the pages, so that <see cref="Page"/> is the one that is open. Must allocate nothing.
    /// </summary>
    public virtual void DrawBehind(MenuBackdrop behind)
    {
    }

    /// <summary>Sets the pages, in the order of their tabs, and opens the first: called by the deriving class when it has made them.</summary>
    protected void Show(params MenuPage[] pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentOutOfRangeException.ThrowIfZero(pages.Length);
        _pages = [.. pages];
        _page = _pages[0];
    }

    /// <summary>The standard white as a brightness of the menu's own: inside the limits of one.</summary>
    internal float OwnWhite() => Math.Clamp(MathF.Round(StandardWhiteNits), OverlaySettings.MinBrightnessNits, OverlaySettings.MaxBrightnessNits);
}
