using System.Runtime.CompilerServices;
using NvVkCommon.Core.Control;
using NvVkCommon.Core.Settings;
using NvVkCommon.Input;
using Vortice.Vulkan;

// Dear ImGui has one context at a time for the process, and the allocation counters are exact only with nothing beside them.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace NvVkCommon.Overlay.Tests;

/// <summary>A layer's menu such as one would write: a page of settings that can be saved, one that only says something, and the ready-made one.</summary>
internal sealed class SampleMenu : MenuModel
{
    public SampleMenu()
        : base("nv-sample-vk", "Sample on/off key")
    {
        Enabled = MenuControl.Toggle("Enable", () => IsEnabled, on => IsEnabled = on);
        Strength = MenuControl.Slider("Strength", 0, 100, 5, () => StrengthPercent, value => StrengthPercent = (int)value, unit: "%");
        Mode = MenuControl.Choice("Mode", ["Plain", "Fancy", "Fanciest"], () => ModePlace, place => ModePlace = place);
        Fine = MenuControl.Slider("Fine", -1, 1, 0.25f, () => FineValue, value => FineValue = value, decimals: 2, shown: () => ModePlace != 0);
        First = new SettingsPage(this);
        Words = new WordsPage(this);
        Show(First, Words, MenuSettings);
    }

    public bool IsEnabled { get; set; } = true;

    public int StrengthPercent { get; set; } = 50;

    public int ModePlace { get; set; }

    public float FineValue { get; set; }

    public MenuControl Enabled { get; }

    public MenuControl Strength { get; }

    public MenuControl Mode { get; }

    public MenuControl Fine { get; }

    public MenuPage First { get; }

    public MenuPage Words { get; }

    public MenuLine Reason { get; } = new();

    /// <summary>What <see cref="DrawBehind"/> was given: where the wider part of the picture beside the menu is.</summary>
    public (float Left, float Right) Beside { get; private set; }

    public bool Patches { get; set; }

    public MenuControl[] AllControls => [.. Pages.ToArray().SelectMany(p => p.Controls.ToArray()).Distinct()];

    public override void DrawBehind(MenuBackdrop behind)
    {
        Beside = (behind.Left, behind.Right);
        if (Patches)
        {
            behind.Black();
            behind.Patch(new(behind.Left, 0), new(behind.Right, 10), 1000f);
            behind.Patch(new(behind.Left, 20), new(behind.Right, 30), 400f);
        }
    }

    private sealed class SettingsPage(SampleMenu menu) : MenuPage("Sample", menu.Enabled, menu.Strength, menu.Mode, menu.Fine)
    {
        public override void Draw(MenuPen pen)
        {
            pen.Controls(Controls);
            pen.Separator();
            pen.SaveRow();
            pen.Message();
        }
    }

    private sealed class WordsPage(SampleMenu menu) : MenuPage("Words")
    {
        public override void Draw(MenuPen pen)
        {
            Span<byte> buffer = stackalloc byte[64];
            var column = pen.Column("Strength"u8);
            pen.Line("Game"u8, menu.Game.Text, column);
            var line = new LineWriter(buffer);
            line.Add(menu.StrengthPercent);
            line.Add("%"u8);
            pen.Line("Strength"u8, line, column);
            if (!menu.Reason.IsEmpty)
            {
                pen.Warning("Careful"u8);
                pen.WarningSentence(menu.Reason.Text);
                pen.Sentence(menu.Reason.Text);
            }
        }
    }
}

internal static class MenuSupport
{
    /// <summary>Dear ImGui's library as the package ships it, where the build put it.</summary>
    public static string Library { get; } = Path.Combine(AppContext.BaseDirectory, "runtimes", "linux-x64", "native", ImGuiLibrary.FileName);

    /// <summary>A view of a menu. Skips the calling test where the toolkit's library cannot be loaded, saying why.</summary>
    public static ImGuiMenu NewMenu()
    {
        if (!ImGuiLibrary.TryLoad(Library, out var problem))
        {
            Assert.Skip($"These tests need Dear ImGui's library: {problem}.");
        }

        return ImGuiMenu.Create();
    }
}

/// <summary>A keyboard whose keys the test presses.</summary>
internal sealed class PressedKeyboard : GameKeyboard
{
    private readonly Queue<(int Code, bool Down)> _events = new();

    public override bool IsAlive => true;

    public void Key(int code, bool down) => _events.Enqueue((code, down));

    public override void Poll(long nowNs)
    {
        Keys.BeginPoll();
        Keys.GainFocus();
        while (_events.TryDequeue(out var key))
        {
            if (key.Down)
            {
                Keys.Press(key.Code);
            }
            else
            {
                Keys.Release(key.Code);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
    }
}

/// <summary>A capture the desktop gives at once.</summary>
internal sealed class FakeCapture : MenuCapture
{
    public FakeCapture(bool keyboard) => TakesKeyboard = keyboard;

    public override CaptureState State => Disposed ? CaptureState.Lost : CaptureState.Captured;

    public bool Disposed { get; private set; }

    public override void Poll()
    {
        KeysNow.BeginPoll();
        if (TakesKeyboard)
        {
            KeysNow.GainFocus();
        }
    }

    protected override void Dispose(bool disposing) => Disposed = true;
}

/// <summary>A swapchain of the sample's, on a device nobody has.</summary>
internal sealed class SampleSwapchain(nint handle) : MenuHost
{
    public nint Handle { get; } = handle;

    public override int Width => 1280;

    public override int Height => 720;

    public override bool OverlaysFinished() => true;
}

/// <summary>A layer's menu such as one would write, told everything by the test. It has no device:
/// a swapchain is refused the menu, or is given a renderer that nothing may record with.</summary>
internal sealed class SampleHost(string variable) : GameMenu<SampleMenu, SampleSwapchain, int>("nv-sample-vk", variable, "nvsample install"), IMenuSettings
{
    public List<string> Lines { get; } = [];

    public List<SampleSwapchain> Swapchains { get; } = [];

    public string? Directory { get; set; }

    public string? Refusal { get; set; }

    public bool HasSettings { get; set; } = true;

    public bool HasChanges { get; set; } = true;

    public ControlResult Answer { get; set; } = ControlResult.Ok();

    /// <summary>What was asked of the settings, in order.</summary>
    public List<string> Asked { get; } = [];

    /// <summary>The settings in force, which the menu changes.</summary>
    public int InForce { get; set; } = 50;

    public int Renderers { get; private set; }

    public int Described { get; private set; }

    protected override string? DataDirectory => Directory;

    protected override IMenuSettings? Settings => HasSettings ? this : null;

    public ControlResult Save(bool game) => Ask(game ? "save game" : "save");

    public ControlResult Unset(string? key) => Ask($"unset {key ?? "everything"}");

    public ControlResult SetHotkey(Hotkey which, KeyChord chord) => Ask($"{which}={chord}");

    public ControlResult DefaultHotkeys() => Ask("default keys");

    protected override void Log(string line, bool warning) => Lines.Add($"{(warning ? "warning" : "info")}: {line}");

    protected override SampleMenu CreateModel() => new();

    protected override SampleSwapchain? Find(int present, nint swapchain)
    {
        foreach (var kept in Swapchains)
        {
            if (kept.Handle == swapchain)
            {
                return kept;
            }
        }

        return null;
    }

    protected override string NameOf(int present, SampleSwapchain swapchain) => $"d{present}-s{swapchain.Handle}";

    protected override MenuRenderer CreateRenderer(int present, SampleSwapchain swapchain)
    {
        Renderers++;
        return Refusal is { } why
            ? throw new InvalidOperationException(why)
            : (MenuRenderer)RuntimeHelpers.GetUninitializedObject(typeof(MenuRenderer));
    }

    protected override void Read(SampleMenu menu) => menu.StrengthPercent = InForce;

    protected override ControlResult? Take(SampleMenu menu)
    {
        if (menu.StrengthPercent == InForce)
        {
            return null;
        }

        if (Answer.Succeeded)
        {
            InForce = menu.StrengthPercent;
        }

        return Ask("strength");
    }

    protected override void Describe(int present, SampleSwapchain swapchain, SampleMenu menu, bool anew, float? framesPerSecond) => Described++;

    private ControlResult Ask(string what)
    {
        Asked.Add(what);
        return Answer;
    }

    /// <summary>A present of these swapchains while the menu is open.</summary>
    public unsafe SampleSwapchain? Present(long nowNs, params nint[] swapchains)
    {
        fixed (nint* handles = swapchains)
        {
            var info = new VkPresentInfoKHR { swapchainCount = (uint)swapchains.Length, pSwapchains = (VkSwapchainKHR*)handles };
            var shown = Begin(1, &info, nowNs, out _);
            if (shown is not null)
            {
                End();
            }

            return shown;
        }
    }
}
