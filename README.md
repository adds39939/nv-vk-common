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
  <a href="https://github.com/adds39939/nv-hdr-vk"><img src="assets/check-out-nv-hdr-vk.svg" alt="Check out nv-hdr-vk: RTX HDR for Linux" width="311" height="104"></a>
  <a href="https://github.com/adds39939/nv-vfg-vk"><img src="assets/check-out-nv-vfg-vk.svg" alt="Check out nv-vfg-vk: Frame generation for Linux" width="347" height="104"></a>
</p>

## What is in it

| Library | What it is for |
| --- | --- |
| `NvVkCommon.Input` | A game's keyboard and pointer, on Wayland and X11: heard for a layer's hotkeys without taking anything from the game, and on Wayland taken from it while the layer's menu is open |
| `NvVkCommon.Core` | What `Input` and the layers' settings both need: hotkeys as they are written (`Shift+F6`), and what a desktop says of a display's brightness |

Both are `net11.0`, trim- and NativeAOT-compatible, and reference no packages.

## Using it

Each layer has this repository as a submodule:

```sh
git submodule add -b master https://github.com/adds39939/nv-vk-common.git external/nv-vk-common
```

and references its projects:

```xml
<ProjectReference Include="..\..\external\nv-vk-common\src\NvVkCommon.Input\NvVkCommon.Input.csproj" />
```

- The projects are built by this repository's `Directory.Build.props` and `Directory.Packages.props`, not by
  those of the repository they are in.
- A layer has its own copy compiled in. Both layers can be in one game with different versions of this code.
- GitHub's source archives leave submodules out. A package built from one needs this repository's archive as
  well, at the commit the submodule is at.

## Changing it

Make the change here, with its tests, and then move each layer to it:

```sh
git submodule update --remote external/nv-vk-common
```

The layers' release notes are the subjects of their commits, so the commit that moves the submodule says what
changes for the layer's users.

What belongs here is code that both layers use as it is. What differs between them is given by the layer (its
name, whether a display's brightness is wanted), and what only one of them needs stays in that one.

## Building

This needs the .NET 11 SDK.

```sh
dotnet build NvVkCommon.slnx
dotnet test NvVkCommon.slnx
```

The Wayland tests run against a stand-in compositor, which `tools/wayland-keys/build.sh` builds. It needs a C
compiler, pkg-config and Wayland's development files. The X11 tests need Xvfb, or Xwayland in a Wayland
session. Without them, those tests are skipped.

## Licence

GPL-3.0-or-later ([LICENSE](LICENSE)), with an exception that allows combining it with NVIDIA's SDK
and driver ([LICENSE-EXCEPTION](LICENSE-EXCEPTION)), as the layers have. Nothing of NVIDIA's is in this
repository. [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists the files that are other projects'.

nv-vk-common is not affiliated with or endorsed by NVIDIA. NVIDIA and RTX are trademarks of NVIDIA
Corporation.
