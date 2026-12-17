using System.Text.Json.Serialization;

namespace NvVkCommon.Core.Settings;

/// <summary>Where the menu sits on the picture.</summary>
[JsonConverter(typeof(EnumCamelNameConverter<OverlayPosition>))]
public enum OverlayPosition
{
    TopLeft = 0,
    TopRight = 1,
    BottomLeft = 2,
    BottomRight = 3,
    Center = 4,
}

/// <summary>How the menu is drawn. Null is the default.</summary>
public sealed class OverlaySettings
{
    public const float MinScale = 0.5f;
    public const float MaxScale = 3f;
    public const float MinBrightnessNits = 80f;
    public const float MaxBrightnessNits = 500f;
    public const float MinOpacity = 0.2f;
    public const float MaxOpacity = 1f;
    public const float DefaultScale = 1f;
    public const OverlayPosition DefaultPosition = OverlayPosition.TopLeft;
    public const float DefaultBrightnessNits = 0f;

    public const float DefaultOpacity = 0.9f;
    public const float MinPointerScale = 0.25f;
    public const float MaxPointerScale = 4f;
    public const float DefaultPointerScale = 1f;

    public float? Scale { get; set; }

    public OverlayPosition? Position { get; set; }

    /// <summary>The luminance of the menu's white on an HDR picture. 0 means the white the layer goes by.</summary>
    public float? BrightnessNits { get; set; }

    public float? Opacity { get; set; }

    /// <summary>
    /// How many pixels of a game's picture one unit of the desktop is, at most: the display's scale (1.5 where the
    /// desktop is at 150%). A Wayland pointer is reported in those units, and nothing tells the layer how large a
    /// game's window is in them; where the pointer has been tells it more (see the menu's pointer).
    /// </summary>
    public float? PointerScale { get; set; }
}

/// <summary>How the menu is drawn, resolved and clamped.</summary>
public readonly record struct OverlayOptions(float Scale, OverlayPosition Position, float BrightnessNits, float Opacity, float PointerScale = OverlaySettings.DefaultPointerScale)
{
    /// <summary>What applies where nothing is stated.</summary>
    public static OverlayOptions Default { get; } = new(OverlaySettings.DefaultScale, OverlaySettings.DefaultPosition, OverlaySettings.DefaultBrightnessNits, OverlaySettings.DefaultOpacity);
}
