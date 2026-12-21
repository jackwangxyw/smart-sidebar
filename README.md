<div align="center">

<img src=".github/assets/icon.png" width="84" alt="">

# Smart Sidebar

A sidebar for Windows that stays out of the way until you need it.

</div>

![The bar opens into a strip of icons, the mouse scrubs through a song, then the bar turns green when Claude finishes](.github/assets/banner.webp)

A thin black bar on the edge of the screen. Hover it and it opens into a strip
of icons, each with its own bubble: music, Claude and Codex usage, system load,
a file shelf and a timer. It's always on top and never takes focus from what
you're typing in.

**Status: 0.1.1, beta.**

[![Video, 42 seconds with sound](.github/assets/video.png)](.github/assets/smart-sidebar.mp4)

## Features

- **Music**: play, pause and skip in Apple Music. The mouse wheel scrubs
  through the song or changes the volume of Apple Music only. Click the cover to
  make it big
- **Claude**: 5-hour and weekly usage. The bar turns green when Claude Code
  finishes and amber when it wants permission. Open goes to the right window,
  even on another virtual desktop. Orange at 90% of the 5-hour limit, red when it's
  used up
- **Codex**: the same usage numbers
- **System**: CPU, RAM and GPU load
- **Shelf**: drag a file onto the bar to keep it at hand, drag it out into any
  app. Also shows recent downloads, screenshots and any folders you add. Files
  stay where they are, the shelf only remembers them
- **Timer**: drains inside the bar while it runs, then rings
- Click an icon to pin its bubble
- Left or right edge, any height, any monitor, adjustable size. Every item can be
  moved or turned off

## Install

Needs Windows 10 (version 2004) or later and the
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Run `smart-sidebar-0.1.1-setup.exe`. It installs for your user only and doesn't
ask for administrator rights. It isn't signed, so Windows may warn about it.

To see Claude usage and alerts, open the settings (the gear at the end of the
strip), then Items, the arrow on Claude usage, and turn on Connect to Claude Code.
This adds two hooks and a status line to Claude Code's `settings.json`. A status
line you already have keeps working, and turning it off puts everything back.

## Known limitations

- Music works with Apple Music only.
- Claude's usage numbers come from Claude Code, so they only update while you use
  it.
- When a window is maximized, the bar covers a few pixels of its scrollbar.

## Building

.NET 10 SDK. The installer also needs [NSIS](https://nsis.sourceforge.io).

```powershell
dotnet build src/SmartSidebar -c Release
dotnet test src/SmartSidebar.Tests
powershell -File setup/build.ps1
```

Build output goes to `%LOCALAPPDATA%\SmartSidebar\build`.

## License

GPL 3.0. The Inter typeface is under the SIL Open Font License.
