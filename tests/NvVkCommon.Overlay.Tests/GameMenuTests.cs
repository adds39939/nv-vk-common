using System.Text;
using NvVkCommon.Core.Control;
using NvVkCommon.Core.Settings;
using NvVkCommon.Input;

namespace NvVkCommon.Overlay.Tests;

/// <summary>
/// The menu in a game's presents, as a layer has it when it has derived a class and said where its swapchains and its
/// settings are. What it draws on a device is tested by the layers, which have them.
/// </summary>
public sealed class GameMenuTests : IDisposable
{
    private const string Variable = "NV_VK_COMMON_TEST_IMGUI";
    private const int F6 = 64;
    private const int F7 = 65;
    private const int F8 = 66;
    private const int LeftShift = 42;
    private const int Escape = 1;
    private const int Tab = 15;
    private const int Space = 57;
    private const int Right = 106;
    private const int Down = 108;
    private const long FrameNs = 16_000_000;

    private static readonly KeyChord MenuKey = new(KeyModifiers.Shift, F6);
    private static readonly KeyChord ToggleKey = new(KeyModifiers.Shift, F7);

    private readonly PressedKeyboard _keyboard = new();
    private readonly SampleHost _menu = new(Variable) { Swapchains = { new SampleSwapchain(1), new SampleSwapchain(2) } };
    private readonly string? _before = Environment.GetEnvironmentVariable(Variable);
    private long _now = 1_000_000_000;

    public GameMenuTests() => Environment.SetEnvironmentVariable(Variable, MenuSupport.Library);

    public void Dispose()
    {
        _menu.Set(false);
        _menu.EndCapture();
        _keyboard.Dispose();
        Environment.SetEnvironmentVariable(Variable, _before);
    }

    [Fact]
    public void A_menu_whose_library_is_missing_says_so_and_stays_closed()
    {
        Environment.SetEnvironmentVariable(Variable, null);
        using var directory = new EmptyDirectory();
        _menu.Directory = directory.Path;
        Assert.Null(_menu.Summary());
        var refused = _menu.Set(true);
        Assert.False(refused.Succeeded);
        Assert.Contains("nvsample install", refused.Text, StringComparison.Ordinal);
        Assert.False(_menu.IsOpen);
        Assert.Null(_menu.Model);
        Assert.Contains("menu=unavailable", Status());

        // Found out once, and said once.
        _menu.Set(null);
        Assert.Single(_menu.Lines, line => line.StartsWith("warning: menu: none:", StringComparison.Ordinal));
        Assert.Null(_menu.Present(_now, 1));
    }

    [Fact]
    public void Nothing_exists_until_it_is_opened_and_then_it_is_in_one_swapchains_frames()
    {
        Assert.Null(_menu.Model);
        Assert.Null(_menu.Present(_now, 1, 2));
        Open();
        Assert.Same(_menu.Swapchains[0], _menu.Present(_now, 1, 2));
        Assert.Same(_menu.Swapchains[0], _menu.Present(_now += FrameNs, 2, 1));

        // Another swapchain while that one is still presented; one the layer does not have.
        Assert.Null(_menu.Present(_now += FrameNs, 2));
        Assert.Null(_menu.Present(_now += FrameNs, 7));
        Assert.Equal((2L, 1, 1), (_menu.Frames, _menu.Renderers, _menu.Described));
        Assert.Equal("closed", _menu.Set(null).Text);
        Assert.Null(_menu.Present(_now += FrameNs, 1));
        Assert.Contains("menu_frames=2", Status());
        Assert.Contains("menu_opened=1 menu_frames=2", _menu.Summary(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_swapchain_it_cannot_be_drawn_on_is_passed_over_and_status_says_why()
    {
        _menu.Refusal = "its pictures are of no known kind";
        Open();
        Assert.Null(_menu.Present(_now, 1));
        Assert.True(_menu.IsOpen);
        Assert.Contains("menu_problem=it cannot be drawn on swapchain d1-s1: its pictures are of no known kind", Status());

        // Tried once there. Another swapchain may have it.
        Assert.Null(_menu.Present(_now += FrameNs, 1));
        Assert.Equal(1, _menu.Renderers);
        _menu.Refusal = null;
        Assert.Same(_menu.Swapchains[1], _menu.Present(_now += FrameNs, 1, 2));
        Assert.DoesNotContain(Status(), line => line.StartsWith("menu_problem=", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_settings_there_is_no_frame()
    {
        _menu.HasSettings = false;
        Open();
        Assert.Null(_menu.Present(_now, 1));
        Assert.Equal(0, _menu.Frames);
    }

    [Fact]
    public void A_change_made_in_it_is_in_force_before_the_frame_and_one_made_elsewhere_moves_its_controls()
    {
        Open();
        Frames(3);
        Tap(Down);
        Tap(Right);
        Assert.Equal(55, _menu.InForce);
        Assert.Equal(["strength"], _menu.Asked);

        _menu.InForce = 80;
        Frames(1);
        Assert.Equal(80f, _menu.Model!.Strength.Value);
        Assert.Equal(["strength"], _menu.Asked);

        // Refused: the reason is in the menu, and the control goes back.
        _menu.Answer = ControlResult.Error("not today");
        Tap(Right);
        Assert.Equal(80, _menu.InForce);
        Assert.Equal("not today", Encoding.UTF8.GetString(_menu.Model.Message.Text));
        Assert.Equal(80f, _menu.Model.Strength.Value);
        _now += GameMenu.MessageNs;
        Frames(1);
        Assert.True(_menu.Model.Message.IsEmpty);
    }

    [Fact]
    public void The_hotkeys_are_told_to_the_layer_and_escape_closes_the_menu()
    {
        _keyboard.Key(LeftShift, true);
        _keyboard.Key(F6, true);
        Assert.Equal(HotkeyActions.Menu, Look());
        _keyboard.Key(F6, false);
        _keyboard.Key(F7, true);
        Assert.Equal(HotkeyActions.Toggle, Look());
        _keyboard.Key(F7, false);
        _keyboard.Key(LeftShift, false);
        Assert.Equal(HotkeyActions.None, Look());

        Open();
        Frames(2);
        Tap(Escape);
        Assert.False(_menu.IsOpen);
    }

    /// <summary>While a key control listens, the next key is for it alone: it is no hotkey, and works nothing in the menu.</summary>
    [Fact]
    public void A_key_control_hears_the_next_key_and_makes_it_the_hotkey()
    {
        Open();
        TurnToTheMenusPage();
        _menu.Model!.MenuSettings.MenuKey.Set(1);
        Frames(1);
        _keyboard.Key(F8, true);
        Assert.Equal(HotkeyActions.None, Look());
        _keyboard.Key(F8, false);
        Frames(1);
        Assert.Equal(["Menu=F8"], _menu.Asked);
        Assert.Null(_menu.Model.Recording);

        // A key the menu is worked with would be two things at once; and Escape alone stops the listening.
        _menu.Model.MenuSettings.ToggleKey.Set(1);
        Frames(1);
        Tap(Tab);
        Assert.Contains("is one of the menu's keys", Encoding.UTF8.GetString(_menu.Model.Message.Text), StringComparison.Ordinal);
        _menu.Model.MenuSettings.ToggleKey.Set(1);
        Frames(1);
        Tap(Escape);
        Assert.Null(_menu.Model.Recording);
        Assert.True(_menu.IsOpen);
        Assert.Equal(["Menu=F8"], _menu.Asked);
    }

    [Fact]
    public void A_listening_that_no_frame_renews_lapses()
    {
        Open();
        TurnToTheMenusPage();
        _menu.Model!.MenuSettings.MenuKey.Set(1);
        Frames(1);
        _now += GameMenu.ListenLapseNs;
        _keyboard.Key(LeftShift, true);
        _keyboard.Key(F6, true);
        Assert.Equal(HotkeyActions.Menu, Look());
    }

    [Fact]
    public void Open_it_has_the_keyboard_and_the_pointer_and_closed_the_game_has_them_back()
    {
        var made = new List<FakeCapture>();
        _menu.KeyboardTimeoutMs = int.MaxValue;
        _menu.CaptureFactory = (_, keyboard) =>
        {
            made.Add(new FakeCapture(keyboard));
            return made[^1];
        };
        Look();
        Assert.Empty(made);
        Open();
        Frames(2);
        Assert.True(Assert.Single(made).TakesKeyboard);
        Assert.Equal(1, _menu.Captures);
        _menu.Set(false);
        _menu.EndCapture();
        Assert.True(made[0].Disposed);

        // Asked for again at the next opening, but not by a layer that was told to leave them with the game.
        _menu.CaptureWanted = false;
        Open();
        Frames(1);
        Assert.Single(made);
        _menu.Set(false);
        Look();
        (_menu.CaptureWanted, _menu.KeyboardStaysWithGame) = (true, true);
        Open();
        Frames(1);
        Assert.False(made[1].TakesKeyboard);
    }

    [Fact]
    public void A_game_that_stops_when_it_loses_the_keyboard_gets_it_back_and_one_that_hangs_gets_everything_back()
    {
        var made = new List<FakeCapture>();
        _menu.KeyboardTimeoutMs = 50;
        _menu.CaptureFactory = (_, keyboard) =>
        {
            made.Add(new FakeCapture(keyboard));
            return made[^1];
        };
        Open();
        Look();
        Assert.True(SpinWait.SpinUntil(() => _menu.KeyboardStaysWithGame, 5000));
        Assert.True(SpinWait.SpinUntil(() => made[0].Disposed, 5000));

        // It presents again, and the menu, still open, takes the pointer alone; then it hangs.
        Look();
        Assert.Equal([true, false], made.Select(c => c.TakesKeyboard));
        Assert.True(SpinWait.SpinUntil(() => made[1].Disposed, 5000));
        Assert.Contains(_menu.Lines, line => line.Contains("the pointer is given back", StringComparison.Ordinal));
    }

    [Fact]
    public void A_frame_allocates_nothing()
    {
        Open();
        long Run()
        {
            var before = _menu.AllocatedBytes;
            for (var i = 0; i < 300; i++)
            {
                _now += FrameNs;
                _menu.Present(_now, 1, 2);
            }

            return _menu.AllocatedBytes - before;
        }

        Run();
        Assert.Equal(0, Run());
    }

    private void Open()
    {
        if (!ImGuiLibrary.TryLoad(MenuSupport.Library, out var problem))
        {
            Assert.Skip($"These tests need Dear ImGui's library: {problem}.");
        }

        Assert.Equal(ControlResult.Ok("open"), _menu.Set(true));
    }

    private HotkeyActions Look() => _menu.Look([_keyboard], MenuKey, ToggleKey, _now);

    private void Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _now += FrameNs;
            Look();
            _menu.Present(_now, 1);
        }
    }

    private void TurnToTheMenusPage()
    {
        Frames(2);
        Tap(Tab);
        Tap(Tab);
        Assert.Same(_menu.Model!.MenuSettings, _menu.Model.Page);
    }

    private void Tap(int code)
    {
        _keyboard.Key(code, true);
        Frames(1);
        _keyboard.Key(code, false);
        Frames(2);
    }

    private List<string> Status()
    {
        var lines = new List<string>();
        _menu.AddStatus(lines);
        return lines;
    }

    private sealed class EmptyDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("nv-vk-common-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
