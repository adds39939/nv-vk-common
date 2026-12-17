# Third-party notices

nv-vk-common is GPL-3.0-or-later with an additional permission (`LICENSE`, `LICENSE-EXCEPTION`). It has
nothing in it to install. A program built with it contains or is distributed with the following works of
others, under their own licences, and has to say so itself.

| Work | Where it is | Copyright | Licence |
| --- | --- | --- | --- |
| Vortice.Vulkan 3.3.0 | a package `NvVkCommon.Vulkan` references | © Amer Koleci and Contributors | MIT |
| Hexa.NET.ImGui 2.2.9 | a package `NvVkCommon.Overlay` references; its native library is `cimgui.so` | © 2023 Juna Meinhold | MIT |
| Dear ImGui | in `cimgui.so` | © 2014-2025 Omar Cornut | MIT |
| cimgui | in `cimgui.so` | © 2015 Stephan Dilly | MIT |
| DejaVu Sans (a subset, the menu's font) | `src/NvVkCommon.Overlay/Fonts`, compiled into `NvVkCommon.Overlay` | © 2003 Bitstream, Inc.; DejaVu changes are in the public domain | Bitstream Vera Fonts licence, `DejaVu-LICENSE.txt` beside it |

These files in the source tree are other projects' too. They describe Wayland protocols, and the tests'
stand-in compositor is built from them: they are in none of the libraries. Each file has its copyright holders
and licence at its head.

| File in `tools/wayland-keys/protocol` | From | Licence |
| --- | --- | --- |
| `color-management-v1.xml` | [wayland-protocols](https://gitlab.freedesktop.org/wayland/wayland-protocols) | MIT |
| `pointer-constraints-unstable-v1.xml` | wayland-protocols | MIT |
| `relative-pointer-unstable-v1.xml` | wayland-protocols | MIT |
| `viewporter.xml` | wayland-protocols | MIT |
| `xdg-shell.xml` | wayland-protocols | MIT |
| `wlr-layer-shell-unstable-v1.xml` | [wlr-protocols](https://gitlab.freedesktop.org/wlroots/wlr-protocols) | HPND, as its head states it |
