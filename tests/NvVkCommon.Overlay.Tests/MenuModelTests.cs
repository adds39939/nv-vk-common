using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay.Tests;

/// <summary>Controls, pages and the model, with no toolkit: what a layer's menu is made of.</summary>
public sealed class MenuModelTests
{
    private readonly SampleMenu _menu = new();

    [Fact]
    public void A_menu_opens_on_the_first_of_the_pages_it_was_given()
    {
        Assert.Equal([_menu.First, _menu.Words, _menu.MenuSettings], _menu.Pages.ToArray());
        Assert.Same(_menu.First, _menu.Page);
        Assert.Equal([true, false, true], _menu.Pages.ToArray().Select(p => p.HasControls));
        Assert.True("nv-sample-vk"u8.SequenceEqual(_menu.Title));
        Assert.Throws<ArgumentNullException>(() => _menu.Page = null!);
    }

    [Fact]
    public void The_menus_own_page_has_the_limits_of_the_overlays_settings()
    {
        var own = _menu.MenuSettings;
        Assert.Equal((OverlaySettings.MinScale, OverlaySettings.MaxScale), Limits(own.Scale));
        Assert.Equal((OverlaySettings.MinBrightnessNits, OverlaySettings.MaxBrightnessNits), Limits(own.Brightness));
        Assert.Equal((OverlaySettings.MinOpacity, OverlaySettings.MaxOpacity), Limits(own.Opacity));
        Assert.Equal((OverlaySettings.MinPointerScale, OverlaySettings.MaxPointerScale), Limits(own.PointerScale));
        Assert.Equal(Enum.GetValues<OverlayPosition>().Length, own.Position.ChoiceCount);
        Assert.Equal((Hotkey.Menu, Hotkey.Toggle), (own.MenuKey.Hotkey, own.ToggleKey.Hotkey));
        Assert.Equal("Sample on/off key", own.ToggleKey.Name);

        static (float, float) Limits(MenuControl control) => (control.Minimum, control.Maximum);
    }

    [Fact]
    public void Every_text_is_utf8_with_a_zero_after_it()
    {
        foreach (var control in _menu.AllControls)
        {
            Assert.Equal(control.Name, Encoding.UTF8.GetString(control.Label));
            AssertTerminated(control.Label);
            AssertTerminated(control.Unit);
            Assert.Equal(control.Kind == MenuControlKind.Choice, control.ChoiceCount > 0);
            for (var i = 0; i < control.ChoiceCount; i++)
            {
                Assert.False(control.Choice(i).IsEmpty);
                AssertTerminated(control.Choice(i));
            }
        }

        foreach (var page in _menu.Pages)
        {
            Assert.Equal(page.Name, Encoding.UTF8.GetString(page.Title));
            AssertTerminated(page.Title);
        }

        static void AssertTerminated(ReadOnlySpan<byte> text)
        {
            // Not "fixed": that gives no address at all for a span of no bytes, and a unit may be just that.
            Assert.Equal(0, Unsafe.Add(ref MemoryMarshal.GetReference(text), text.Length));
            Assert.Equal(-1, text.IndexOf((byte)0));
        }
    }

    /// <summary>A percent sign is a unit like any other: the toolkit takes a slider's text for a format.</summary>
    [Fact]
    public void A_sliders_format_shows_its_unit_and_its_digits()
    {
        Assert.Equal("%.0f%%\0", Encoding.UTF8.GetString(_menu.Strength.Format).Replace(" ", "", StringComparison.Ordinal));
        Assert.Equal("%.2f\0", Encoding.UTF8.GetString(_menu.Fine.Format));
        Assert.Equal("%.0f nits\0", Encoding.UTF8.GetString(_menu.MenuSettings.Brightness.Format));
    }

    [Theory]
    [InlineData(52f, 50f)]
    [InlineData(53f, 55f)]
    [InlineData(-9f, 0f)]
    [InlineData(900f, 100f)]
    public void A_value_is_held_to_its_controls_limits_and_steps(float asked, float expected)
    {
        _menu.Strength.Set(asked);
        Assert.Equal(expected, _menu.Strength.Value);
        Assert.Equal(expected, _menu.StrengthPercent);
    }

    [Fact]
    public void Setting_says_whether_anything_changed_and_what_is_no_number_changes_nothing()
    {
        Assert.True(_menu.Strength.Set(60));
        Assert.False(_menu.Strength.Set(60));
        Assert.True(_menu.Enabled.Set(0));
        Assert.False(_menu.Enabled.Set(0.2f));
        Assert.True(_menu.Mode.Set(9));
        Assert.Equal(2, _menu.ModePlace);
        var overlay = _menu.Overlay;
        foreach (var control in _menu.AllControls)
        {
            Assert.False(control.Set(float.NaN));
            Assert.False(control.Set(float.PositiveInfinity));
        }

        Assert.Equal((false, 60, 2, overlay), (_menu.IsEnabled, _menu.StrengthPercent, _menu.ModePlace, _menu.Overlay));
    }

    [Fact]
    public void A_control_is_shown_when_its_layer_says_so()
    {
        Assert.False(_menu.Fine.IsShown);
        _menu.ModePlace = 1;
        Assert.True(_menu.Fine.IsShown);
        Assert.True(_menu.Enabled.IsShown);
    }

    /// <summary>
    /// A key control is pressed to listen for a key and pressed again to stop: one key is listened for at a time, and
    /// listening changes no setting. What is heard is the host's to take and keep.
    /// </summary>
    [Fact]
    public void A_key_control_listens_for_a_key_and_only_one_listens_at_a_time()
    {
        var (menuKey, toggleKey) = (_menu.MenuSettings.MenuKey, _menu.MenuSettings.ToggleKey);
        Assert.Null(_menu.Recording);
        Assert.True(menuKey.Set(1));
        Assert.Equal(Hotkey.Menu, _menu.Recording);
        Assert.Equal((1f, 0f), (menuKey.Value, toggleKey.Value));
        Assert.False(menuKey.Set(1));

        // The other key's control takes over, and stopping the one that is not listening changes nothing.
        Assert.True(toggleKey.Set(1));
        Assert.Equal(Hotkey.Toggle, _menu.Recording);
        Assert.False(menuKey.Set(0));
        Assert.True(toggleKey.Set(0));
        Assert.Null(_menu.Recording);
        Assert.Equal(OverlayOptions.Default, _menu.Overlay);
    }

    [Fact]
    public void A_hotkeys_name_is_the_key_it_is_bound_to()
    {
        Assert.True(KeyChord.TryParse("Shift+F8", out var chord));
        _menu.SetKey(Hotkey.Menu, chord);
        _menu.SetKey(Hotkey.Toggle, chord);
        _menu.SetKey(Hotkey.Toggle, KeyChord.Unbound);
        Assert.Equal("Shift+F8", Encoding.UTF8.GetString(_menu.KeyName(Hotkey.Menu).Text));
        Assert.Equal(KeyChord.Unbound.ToString(), Encoding.UTF8.GetString(_menu.KeyName(Hotkey.Toggle).Text));
    }

    [Fact]
    public void The_menus_brightness_is_the_standard_one_until_it_is_given_one_of_its_own()
    {
        var own = _menu.MenuSettings;
        Assert.Equal((0f, 1f, 203f), (_menu.Overlay.BrightnessNits, own.StandardWhite.Value, _menu.WhiteNits));
        Assert.False(own.Brightness.IsShown);

        // Let go of it: the menu stays as bright as it was, and has a slider.
        Assert.True(own.StandardWhite.Set(0));
        Assert.Equal((203f, 0f, 203f), (_menu.Overlay.BrightnessNits, own.StandardWhite.Value, _menu.WhiteNits));
        Assert.True(own.Brightness.IsShown);
        own.Brightness.Set(400);
        Assert.Equal(400f, _menu.WhiteNits);
        Assert.True(own.StandardWhite.Set(1));
        Assert.Equal((0f, 203f), (_menu.Overlay.BrightnessNits, _menu.WhiteNits));
    }

    [Fact]
    public void A_line_holds_what_fits_of_its_text_and_never_half_a_character()
    {
        var line = new MenuLine();
        Assert.True(line.IsEmpty);
        line.Set("Saved for Game.exe");
        Assert.Equal("Saved for Game.exe", Encoding.UTF8.GetString(line.Text));

        // Two bytes a letter: 255 bytes hold 127 of them.
        line.Set(new string('é', 200));
        Assert.Equal(254, line.Text.Length);
        Assert.Equal(new string('é', 127), Encoding.UTF8.GetString(line.Text));

        line.Clear();
        Assert.True(line.IsEmpty);
    }

    [Fact]
    public void Changing_values_and_lines_allocates_nothing()
    {
        var controls = _menu.AllControls;
        Assert.True(KeyChord.TryParse("Shift+F8", out var chord));
        long Run()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                foreach (var control in controls)
                {
                    control.Set(control.Minimum + (i % 7 * control.Step));
                    _ = control.Value;
                    _ = control.IsShown;
                }

                _menu.Game.Set("Game.exe");
                _menu.SetKey(Hotkey.Menu, chord);
                _menu.Requests |= MenuRequests.Reset;
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Run();
        Assert.Equal(0, Run());
    }
}
