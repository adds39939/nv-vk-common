<p align="center">
  <img src="assets/icon.svg" alt="" width="128" height="128">
</p>

<h1 align="center">nv-vk-common</h1>

<p align="center">What nv-hdr-vk and nv-vfg-vk share</p>

nv-vk-common is the code that two Vulkan layers for Linux have in common:
[nv-hdr-vk](https://github.com/adds39939/nv-hdr-vk), RTX HDR, and
[nv-vfg-vk](https://github.com/adds39939/nv-vfg-vk), frame generation. It is a set of C# libraries with
nothing in it to install. To use either layer, get it from its own repository:

<p align="center">
  <a href="https://github.com/adds39939/nv-hdr-vk"><img src="assets/check-out-nv-hdr-vk.svg" alt="Check out nv-hdr-vk: RTX HDR for Linux" width="347" height="104"></a>
  <a href="https://github.com/adds39939/nv-vfg-vk"><img src="assets/check-out-nv-vfg-vk.svg" alt="Check out nv-vfg-vk: Frame generation for Linux" width="347" height="104"></a>
</p>

## What is in it

| Library | What it is for |
| --- | --- |
| `NvVkCommon.Overlay` | A layer's menu, drawn over the game with Dear ImGui: the pages and controls a layer makes its menu of, the page of the menu's own settings, what draws it into the game's frames, and what opens, closes and works it |
| `NvVkCommon.Vulkan` | What a layer calls Vulkan with: the loader's layer interface, dispatch tables filled from the next layer's `vkGetDeviceProcAddr`, and the command buffers that draw something over a frame before it is presented |
| `NvVkCommon.Input` | A game's keyboard and pointer, on Wayland and X11: heard for a layer's hotkeys without taking anything from the game, and on Wayland taken from it while the layer's menu is open |
| `NvVkCommon.Core` | What the others and the layers' settings both need: hotkeys as they are written (`Shift+F6`), the menu's settings, what a desktop says of a display's brightness, and the transfer functions of SDR and HDR10 |

All are `net11.0`, and trim- and NativeAOT-compatible. The packages they reference come with them, at the
versions in `Directory.Packages.props`: Vortice.Vulkan, and Hexa.NET.ImGui for the menu. A layer that
references these projects needs no version of either of its own.

## Using it

Each layer has this repository as a submodule:

```sh
git submodule add -b master https://github.com/adds39939/nv-vk-common.git external/nv-vk-common
```

and references its projects:

```xml
<ProjectReference Include="..\..\external\nv-vk-common\src\NvVkCommon.Overlay\NvVkCommon.Overlay.csproj" />
```

- The projects are built by this repository's `Directory.Build.props` and `Directory.Packages.props`, not by
  those of the repository they are in.
- A layer has its own copy compiled in. Both layers can be in one game with different versions of this code.
- GitHub's source archives leave submodules out. A package built from one needs this repository's archive as
  well, at the commit the submodule is at.

## A menu for a layer

What a menu shows is a `MenuModel`: the layer's settings, a control for each, and the pages they are on. A
page that is a list of controls needs no more than that. The page of the menu's own settings (its size, place
and hotkeys) is ready made.

```csharp
using NvVkCommon.Overlay;

public sealed class SharpenMenu : MenuModel
{
    public SharpenMenu() : base("my-layer", toggleKey: "Sharpening on/off key")
    {
        var enabled = MenuControl.Toggle("Enable", () => Enabled, on => Enabled = on);
        var strength = MenuControl.Slider("Strength", 0, 100, 5, () => Strength, value => Strength = value, unit: "%");
        Show(new SharpenPage(enabled, strength), MenuSettings);
    }

    public bool Enabled { get; set; } = true;

    public float Strength { get; set; } = 50;

    // A page that has more than controls on it draws itself.
    private sealed class SharpenPage(params MenuControl[] controls) : MenuPage("Picture", controls)
    {
        public override void Draw(MenuPen pen)
        {
            pen.Controls(Controls);
            pen.Separator();
            pen.SaveRow();
            pen.Message();
        }
    }
}
```

The layer then derives one class from `GameMenu<TMenu, THost, TPresent>` and keeps one object of it. It says
where the layer's swapchains and settings are:

| Member | What the layer says |
| --- | --- |
| `CreateModel`, `Read`, `Take` | What the menu shows, the settings in force before a frame of it, and what the person changed in the frame |
| `Settings` | How changes are saved and taken back, and hotkeys kept (`IMenuSettings`) |
| `Find`, `NameOf`, `CreateRenderer` | Its swapchains (each a `MenuHost`), and what draws on their images |
| `Describe` | What a page says of the game, twice a second |
| `DataDirectory`, `Log` | Where the layer is installed, and its log |

Its hooks call it:

```csharp
// vkQueuePresentKHR, before anything else.
var pressed = menu.Look(keyboards, menuKey, toggleKey, nowNs);
if ((pressed & HotkeyActions.Menu) != 0)
{
    menu.Set(null);       // open or close it
    menu.EndCapture();    // gives the game its keyboard and pointer back at once, if that closed it
}

// The frame: menu.Overlay records into it, in the layer's own submission or in an OverlayBinding's.
if (menu.IsOpen && menu.Begin(present, presentInfo, nowNs, out _) is { } swapchain)
{
    try { /* submit swapchain's frame with menu.Overlay */ }
    finally { menu.End(); }
}

// vkDestroySwapchainKHR, before the images go.
menu.OnSwapchainReleased(swapchain, idle);
```

`GameImages` has the images of a swapchain the layer itself draws nothing else on, with all that the menu
needs to be drawn there. Closed, the menu is one read of a field in a present. Open, a frame of it allocates
nothing, and the same is asked of a layer's pages.

Dear ImGui's library, `cimgui.so`, is loaded when the menu is first opened. A layer is installed with it
beside the layer's own library. Without it the menu stays closed and says why, and the layer works as before.

`tests/NvVkCommon.Overlay.Tests/Support.cs` has a whole menu of this kind. The layers' own are
`HdrMenu` and `LayerMenu` in nv-hdr-vk, and `VfgMenu` and `LayerMenu` in nv-vfg-vk.

## Changing it

Make the change here, with its tests, and then move each layer to it:

```sh
git submodule update --remote external/nv-vk-common
```

The layers' release notes are the subjects of their commits, so the commit that moves the submodule says what
changes for the layer's users.

What belongs here is code that both layers use as it is. What differs between them is given by the layer (its
name, the pages of its menu, whether a display's brightness is wanted), and what only one of them needs stays
in that one.

## Building

This needs the .NET 11 SDK.

```sh
dotnet build NvVkCommon.slnx
dotnet test NvVkCommon.slnx
```

The menu's shaders are in the source tree as SPIR-V, so a build needs no shader compiler.
`native/shaders/build.sh` makes them again after a change. How the menu looks on a device is tested by the
layers, with pictures to compare with.

The Wayland tests run against a stand-in compositor, which `tools/wayland-keys/build.sh` builds. It needs a C
compiler, pkg-config and Wayland's development files. The X11 tests need Xvfb, or Xwayland in a Wayland
session. Without them, those tests are skipped.

## Licence

GPL-3.0-or-later ([LICENSE](LICENSE)), with an exception that allows combining it with NVIDIA's SDK
and driver ([LICENSE-EXCEPTION](LICENSE-EXCEPTION)), as the layers have. Nothing of NVIDIA's is in this
repository. [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists the files that are other projects'.

nv-vk-common is not affiliated with or endorsed by NVIDIA. NVIDIA and RTX are trademarks of NVIDIA
Corporation.
