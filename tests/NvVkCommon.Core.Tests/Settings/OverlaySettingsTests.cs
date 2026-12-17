using System.Text.Json;
using NvVkCommon.Core.Settings;

namespace NvVkCommon.Core.Tests.Settings;

/// <summary>The menu's settings as every layer has them, and the enum names its settings file is written with.</summary>
public class OverlaySettingsTests
{
    [Fact]
    public void What_applies_where_nothing_is_stated_is_inside_the_limits()
    {
        var menu = OverlayOptions.Default;
        Assert.InRange(menu.Scale, OverlaySettings.MinScale, OverlaySettings.MaxScale);
        Assert.InRange(menu.Opacity, OverlaySettings.MinOpacity, OverlaySettings.MaxOpacity);
        Assert.InRange(menu.PointerScale, OverlaySettings.MinPointerScale, OverlaySettings.MaxPointerScale);
        Assert.Equal((OverlayPosition.TopLeft, 0f), (menu.Position, menu.BrightnessNits));
    }

    [Theory]
    [InlineData("topLeft", OverlayPosition.TopLeft)]
    [InlineData("BottomRight", OverlayPosition.BottomRight)]
    [InlineData("CENTER", OverlayPosition.Center)]
    public void Names_are_read_in_any_letter_case(string text, OverlayPosition expected)
    {
        Assert.True(EnumNames.TryParse<OverlayPosition>(text, out var value));
        Assert.Equal(expected, value);
        Assert.Equal(expected, JsonSerializer.Deserialize<OverlayPosition>($"\"{text}\""));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("-1")]
    [InlineData("topLeft,center")]
    [InlineData("middle")]
    [InlineData(" center")]
    public void Numbers_lists_and_unknown_names_are_refused(string? text) =>
        Assert.False(EnumNames.TryParse<OverlayPosition>(text, out _));

    [Fact]
    public void In_json_a_position_is_a_name_and_nothing_else()
    {
        Assert.Equal("\"bottomLeft\"", JsonSerializer.Serialize(OverlayPosition.BottomLeft));
        Assert.Equal("topLeft, topRight, bottomLeft, bottomRight, center", EnumNames.Choices<OverlayPosition>());
        Assert.Contains("topLeft", Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<OverlayPosition>("4")).Message, StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize((OverlayPosition)9));
    }
}
