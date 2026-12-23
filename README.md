<div align="center">

<img src=".github/assets/icon.png" width="84" alt="">

# Smart Sidebar

A sidebar for Windows that stays out of the way until you need it.

</div>

![The bar opens into a strip of icons, the mouse scrubs through a song, then the bar turns green when Claude finishes](.github/assets/banner.avif)


## Features

- **Music**: play, pause and skip in Spotify, Apple Music, a browser or any other
  player that uses Windows' media controls. The mouse wheel scrubs through the
  song or changes the volume of that player only.
- **Claude**: 5-hour and weekly usage. The bar turns green when Claude Code
  finishes and amber when it wants permission. Orange at 90% of the 5-hour limit, red when it's
  used up
- **Codex**: the same usage numbers
- **System**: CPU, RAM and GPU load
- **Shelf**: drag a file onto the bar to keep it at hand, drag it out into any
  app. Also shows recent downloads, screenshots and any folders you add. 
- **Timer**: drains inside the bar while it runs, then rings
- Click an icon to pin its bubble
- Can be docked on the left or right edge, at any height, on any monitor, and is adjustable in size. Every item can be
  moved or turned off
- Only uses about 35 MB of RAM, and no CPU usage when idle

## Install

Needs Windows 10 (version 2004) or later and the
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Run `smart-sidebar-0.1.3-setup.exe` from the [releases](../../releases). It installs for your user only and doesn't
ask for administrator rights. It isn't signed, so Windows may warn about it.

To see Claude usage and alerts, open the settings (the gear at the end of the
strip), then Items, the arrow on Claude usage, and turn on Connect to Claude Code.
This adds two hooks and a status line to Claude Code's `settings.json`. Turning it off puts everything back.

## Known limitations
- Currently Windows only, if there's enough demand I'll make a Linux version.
- Music needs a player that uses Windows' media controls. VLC 3 doesn't.
- Claude's usage numbers come from Claude Code, so it has to be installed and signed
  in. They include the desktop app and claude.ai, and update every 5 minutes while
  Claude is open, more often close to the 5-hour limit.
- When a window is maximized, the bar covers a few pixels of its scrollbar.
- Please report any bugs/feature requests in GitHub issues.

## Building

.NET 10 SDK. The installer also needs [NSIS](https://nsis.sourceforge.io).

```powershell
dotnet build src/SmartSidebar -c Release
dotnet test src/SmartSidebar.Tests
powershell -File setup/build.ps1
```

Build output goes to `%LOCALAPPDATA%\SmartSidebar\build`.

## License

[GPL 3.0](LICENSE). The Inter typeface is under the SIL Open Font License.
