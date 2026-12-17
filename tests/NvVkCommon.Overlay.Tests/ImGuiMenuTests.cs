using System.Numerics;
using NvVkCommon.Core.Settings;

namespace NvVkCommon.Overlay.Tests;

/// <summary>The view of a menu a layer has made of its own pages and controls: that they are drawn, and that the keys work them.</summary>
public sealed unsafe class ImGuiMenuTests
{
    private const int Width = 1920;
    private const int Height = 1080;

    private readonly SampleMenu _menu = new();

    [Fact]
    public void Every_page_is_drawn_inside_the_picture()
    {
        using var view = MenuSupport.NewMenu();
        _menu.Game.Set("Game.exe");
        _menu.Reason.Set("the reason is given here, in a sentence that is long enough to be wrapped to a second line of the page");
        view.Opened();
        Frames(view, 3);
        foreach (var page in _menu.Pages)
        {
            Assert.Same(page, _menu.Page);
            var data = view.DrawData;
            Assert.True(data->TotalVtxCount > 100, $"{page.Name}: {data->TotalVtxCount} vertices");
            for (var l = 0; l < data->CmdListsCount; l++)
            {
                var list = data->CmdLists.Data[l].Handle;
                for (var v = 0; v < list->VtxBuffer.Size; v++)
                {
                    var at = list->VtxBuffer.Data[v].Pos;
                    Assert.InRange(at.X, -1f, Width + 1);
                    Assert.InRange(at.Y, -1f, Height + 1);
                }
            }

            Tap(view, MenuKeys.Next);
        }
    }

    [Fact]
    public void The_keys_walk_a_layers_own_controls_and_turn_its_pages()
    {
        using var view = MenuSupport.NewMenu();
        view.Opened();
        Frames(view, 3);

        // The highlight starts on the first control.
        Tap(view, MenuKeys.Press);
        Assert.False(_menu.IsEnabled);
        Tap(view, MenuKeys.Down);
        Tap(view, MenuKeys.Right);
        Assert.Equal(55, _menu.StrengthPercent);
        Tap(view, MenuKeys.Left);
        Tap(view, MenuKeys.Left);
        Assert.Equal(45, _menu.StrengthPercent);

        Tap(view, MenuKeys.Next);
        Assert.Same(_menu.Words, _menu.Page);
        Tap(view, MenuKeys.Next);
        Assert.Same(_menu.MenuSettings, _menu.Page);
        Tap(view, MenuKeys.Next);
        Assert.Same(_menu.First, _menu.Page);
        Tap(view, MenuKeys.PageUp);
        Assert.Same(_menu.MenuSettings, _menu.Page);
    }

    [Fact]
    public void A_control_that_is_not_shown_takes_no_room()
    {
        using var view = MenuSupport.NewMenu();
        view.Opened();
        Frames(view, 3);
        var without = view.DrawData->TotalVtxCount;
        _menu.ModePlace = 1;
        Frames(view, 3);
        Assert.True(view.DrawData->TotalVtxCount > without);
    }

    [Fact]
    public void What_a_menu_draws_behind_itself_is_beside_it_and_as_bright_as_it_says()
    {
        using var view = MenuSupport.NewMenu();
        _menu.Patches = true;
        view.Opened();
        Frames(view, 3);

        // The menu is at the top left: the wider part is to its right, up to the edge.
        var (left, right) = _menu.Beside;
        Assert.InRange(left, 100f, Width / 2f);
        Assert.Equal(Width, right, 1f);
        Assert.Contains(1000f, Markers(view));
        Assert.Contains(400f, Markers(view));

        _menu.Patches = false;
        Frames(view, 2);
        Assert.Empty(Markers(view));

        _menu.Overlay = _menu.Overlay with { Position = OverlayPosition.TopRight };
        Frames(view, 3);
        Assert.Equal(0f, _menu.Beside.Left, 1f);
        Assert.InRange(_menu.Beside.Right, Width / 2f, Width - 100f);
    }

    [Fact]
    public void A_frame_allocates_nothing()
    {
        using var view = MenuSupport.NewMenu();
        _menu.Reason.Set("a reason");
        _menu.Patches = true;
        view.Opened();
        long Run()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
            {
                Tap(view, (i % 4) switch { 0 => MenuKeys.Down, 1 => MenuKeys.Right, 2 => MenuKeys.Press, _ => MenuKeys.Next });
                _menu.Requests = MenuRequests.None;
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Run();
        Assert.Equal(0, Run());
        Assert.Equal(0, ImGuiMenu.ToolkitErrors);
    }

    [Fact]
    public void Opening_and_closing_a_thousand_times_leaves_nothing_behind()
    {
        using var view = MenuSupport.NewMenu();
        void Cycles(int count)
        {
            for (var i = 0; i < count; i++)
            {
                view.Opened();
                Frames(view, 2);
                Tap(view, MenuKeys.Down);
                Tap(view, MenuKeys.Cancel);
                Assert.Equal(MenuRequests.Close, _menu.Requests);
                _menu.Requests = MenuRequests.None;
            }
        }

        // A few first, for what the toolkit makes once and keeps.
        Cycles(10);
        var vertices = view.DrawData->TotalVtxCount;
        var before = view.ToolkitAllocations;
        Cycles(1000);
        Assert.Equal(vertices, view.DrawData->TotalVtxCount);
        Assert.Equal(before, view.ToolkitAllocations);
    }

    /// <summary>The luminances the frame's draw commands set, but for going back to the menu's own.</summary>
    private static float[] Markers(ImGuiMenu view)
    {
        var markers = new List<float>();
        var data = view.DrawData;
        for (var l = 0; l < data->CmdListsCount; l++)
        {
            var list = data->CmdLists.Data[l].Handle;
            for (var c = 0; c < list->CmdBuffer.Size; c++)
            {
                ref var command = ref list->CmdBuffer.Data[c];
                if (command.UserCallback == MenuRenderer.LuminanceMarker)
                {
                    var nits = BitConverter.Int32BitsToSingle((int)(nint)command.UserCallbackData);
                    if (nits > 0f)
                    {
                        markers.Add(nits);
                    }
                }
            }
        }

        return [.. markers];
    }

    private void Frames(ImGuiMenu view, int count)
    {
        var input = new MenuInput { Width = Width, Height = Height, Seconds = 1f / 60 };
        for (var i = 0; i < count; i++)
        {
            view.Frame(_menu, in input);
        }
    }

    private void Tap(ImGuiMenu view, MenuKeys key)
    {
        var input = new MenuInput { Width = Width, Height = Height, Seconds = 1f / 60, Held = key, Pressed = key };
        view.Frame(_menu, in input);
        Frames(view, 2);
    }
}
