using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay;

/// <summary>
/// One page of the menu, behind a tab. A page that is a list of controls is made with them and overrides nothing; one
/// that says something too overrides <see cref="Draw"/>.
/// </summary>
public class MenuPage
{
    private readonly byte[] _title;
    private readonly MenuControl[] _controls;

    /// <param name="title">What its tab says. Different from every other page's.</param>
    /// <param name="controls">Its controls, in the order they are shown. Two pages may have the same one.</param>
    public MenuPage(string title, params MenuControl[] controls)
    {
        ArgumentException.ThrowIfNullOrEmpty(title);
        ArgumentNullException.ThrowIfNull(controls);
        Name = title;
        _title = MenuText.Terminated(title);
        _controls = [.. controls];
    }

    /// <summary>What its tab says, as a string.</summary>
    public string Name { get; }

    /// <summary>What its tab says: UTF-8, followed in memory by a zero that the span does not count.</summary>
    public ReadOnlySpan<byte> Title => _title.AsSpan(0, _title.Length - 1);

    /// <summary>Its controls, in the order they are shown.</summary>
    public ReadOnlySpan<MenuControl> Controls => _controls;

    /// <summary>
    /// There is something on the page for the keys to go to: the highlight is sent to the first of it when the page is
    /// turned to, and to the page's tab otherwise.
    /// </summary>
    public virtual bool HasControls => _controls.Length != 0;

    /// <summary>
    /// Draws the page, every frame it is the one that is open: its controls, unless this is overridden. Must allocate
    /// nothing.
    /// </summary>
    public virtual void Draw(MenuPen pen) => pen.Controls(Controls);
}

/// <summary>
/// The menu's own page, which every menu has for nothing: how big it is, where it sits, how bright it is, the two
/// hotkeys, and a button for the default ones.
/// </summary>
public sealed class MenuSettingsPage : MenuPage
{
    internal MenuSettingsPage(MenuModel menu, string toggleKey, string standardWhite)
        : base(
            "Menu",
            MenuControl.Slider("Size", OverlaySettings.MinScale, OverlaySettings.MaxScale, 0.05f, () => menu.Overlay.Scale, scale => menu.Overlay = menu.Overlay with { Scale = scale }, decimals: 2),
            MenuControl.Choice("Position", ["Top left", "Top right", "Bottom left", "Bottom right", "Centre"], () => (int)menu.Overlay.Position, place => menu.Overlay = menu.Overlay with { Position = (OverlayPosition)place }),

            // Let go of the standard white at the brightness it had: the menu does not jump.
            MenuControl.Toggle(standardWhite, () => menu.Overlay.BrightnessNits == 0f, on => menu.Overlay = menu.Overlay with { BrightnessNits = on ? 0f : menu.OwnWhite() }),
            MenuControl.Slider("Brightness", OverlaySettings.MinBrightnessNits, OverlaySettings.MaxBrightnessNits, 1, () => menu.WhiteNits, nits => menu.Overlay = menu.Overlay with { BrightnessNits = nits }, unit: "nits", shown: () => menu.Overlay.BrightnessNits != 0f),
            MenuControl.Slider("Opacity", OverlaySettings.MinOpacity, OverlaySettings.MaxOpacity, 0.01f, () => menu.Overlay.Opacity, opacity => menu.Overlay = menu.Overlay with { Opacity = opacity }, decimals: 2),
            MenuControl.Slider("Display scale (pointer)", OverlaySettings.MinPointerScale, OverlaySettings.MaxPointerScale, 0.05f, () => menu.Overlay.PointerScale, scale => menu.Overlay = menu.Overlay with { PointerScale = scale }, decimals: 2),
            MenuControl.Key("Menu key", Hotkey.Menu, menu),
            MenuControl.Key(toggleKey, Hotkey.Toggle, menu))
    {
    }

    public MenuControl Scale => Controls[0];

    public MenuControl Position => Controls[1];

    /// <summary>On: the menu's white on an HDR picture is the layer's (<see cref="MenuModel.StandardWhiteNits"/>).</summary>
    public MenuControl StandardWhite => Controls[2];

    /// <summary>The menu's white on an HDR picture, shown while it is one of its own.</summary>
    public MenuControl Brightness => Controls[3];

    public MenuControl Opacity => Controls[4];

    public MenuControl PointerScale => Controls[5];

    public MenuControl MenuKey => Controls[6];

    public MenuControl ToggleKey => Controls[7];

    public override void Draw(MenuPen pen)
    {
        pen.Controls(Controls);
        pen.Separator();
        pen.Request("Default keys"u8, MenuRequests.DefaultKeys);
        pen.Message();
    }
}
