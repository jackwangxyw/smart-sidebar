# Smart Sidebar plan

A slim black bar filleted into the screen edge. Hover it and it becomes an icon strip with bubbles that slide between items. Animation quality decides whether each step is finished.

Each step ends with something to try. The next one starts after Jack okays it.

## Step 0: UI mockup (done)

Open `mockup/index.html` in a browser. No install, no server.

- `shape.js`: outline and springs, no browser code. Gets ported to C#.
- `mockup.js`, `mockup.css`: layout, panels, fake data and the test bench.

Done when Jack is happy with the feel. "Copy values" on the test bench gives the numbers that become the app's defaults.

## Step 1: Window test (done, WPF passed)

One real risk to settle before building on it: can a transparent, always-on-top WPF window animate this shape smoothly at 2560x1440? WPF may copy transparent windows through the CPU every frame.

Build the bar, strip and one empty bubble in a real window, then measure.

Done when:
- Frame times keep up with the monitor's refresh rate while moving between items.
- CPU use is close to zero when idle.
- Clicks beside the bar reach the window underneath.
- Clicking the bar never takes focus from the app being typed in.
- The bar shows on every virtual desktop.
- From the bar, activating a window on another virtual desktop switches to that desktop and leaves the window where it is.

If WPF can't keep up, stop and compare a composition-based window (WinUI or DirectComposition) before going further.

## Step 2: Shell (done)

Everything in the mockup, in the real window, still with fake data.

- Shape and springs ported from `shape.js`
- Open and close delays, hover tracking, pinning
- Side, height and monitor, saved to a settings file
- Hides for fullscreen apps, stays on top, survives monitors being unplugged and display scaling
- Widened bar with the pill for alerts and the timer (if both are active the timer shows first, then the alert comes back), timer hop and chime, drop pocket, download gulp
- Bundle Inter as static font files (WPF doesn't handle the variable font the mockup uses)

Tests first for: outline, springs, layout, open/hover/pin logic, settings file (including missing and damaged).

## Step 3: Music (done)

- Title, artist, cover and position from Windows' media sessions, of whichever player is playing (at first only Apple Music, any player since 2026-12-21)
- Split album out of the artist field (Apple Music joins them with a long dash)
- Play, pause, skip, seek. First job: check all of them with Apple Music, above all seek. Without it, scrolling and clicking the progress bar can't work.
- Scroll scrubs the track, 5 s per notch, up is forward, or changes that player's own volume (a setting).
- Accent color taken from the cover
- Check the cover's corners frame by frame when it grows, shrinks, opens and closes. The mockup still flashes in Jack's browser.

Tests first for: artist/album splitting, accent color, position while playing and paused.

## Step 4: Claude and Codex (done)

- Claude: the sidebar's own program is Claude Code's status line. It saves the 5-hour and weekly numbers to a small file, which the sidebar watches, and runs the status line that was there before.
- First job: log one real status line input to confirm the numbers are there.
- Codex: read the newest session file in `~/.codex/sessions`
- Show each only while it's running. Claude counts as running in the terminal, VS Code, the desktop app or the browser.
- The bubble has room for one note next to the title. It shows time left in the 5-hour window, and switches to the number's age when it's stale. After a reset time passes, the old percentage is no longer shown as current.
- Alerts: a Stop and a Notification hook tell the sidebar, put in by Connect to Claude Code in the settings. Green when done, always moving, amber when Claude wants permission. "Open" goes to that window. If it's on another virtual desktop, switch to that desktop, never pull the window to the current one.
- Usage warnings: orange at 90% of the 5-hour limit, red when it's used up.
- Going to the Claude window clears all Claude alerts, and nothing fires if that window is already in front. First job: check that the foreground window can be matched to the session that raised the alert (terminal tab, VS Code window, desktop app, browser tab). Several VS Code or terminal windows is the hard case.

Limits: Claude numbers only refresh from Claude Code. Claude in a background browser tab may need a small browser extension; decide when we get here.

Tests first for: both file formats (including missing fields and half-written files), reset times, age text.

## Step 5: Shelf (done)

- Recent downloads and screenshots, with real thumbnails
- Ignores unfinished downloads
- Drag files in to keep them, drag them out to any app
- First job: check whether the bar can notice an Explorer drag before it touches the window (likely by accepting drops in a wider invisible zone while the mouse button is down). If not, the pocket opens on contact and the bulge goes.
- The shelf remembers where files are. It never moves, copies or deletes them.
- Folder list in settings

Tests first for: ordering, unfinished files, files that were moved or deleted.

## Step 6: System stats and timer (done)

- CPU, RAM and GPU load from Windows counters
- Timer: minus and plus buttons or scroll, a pill inside the widened bar drains while it runs, the bar hops and chimes when time's up. Ring time setting: 5 s, 15 s, 1 min, Hover.

Tests first for: timer across sleep and wake, counter parsing.

## Step 7: Finish (done)

- Item order, start with Windows, remaining settings
- Installer: NSIS like Isotone, but per user with no admin prompt. Start menu entry, start with Windows, uninstaller.
- Full day of normal use: memory, CPU, nothing stuck on screen
- `/simplify`, then `/code-review high`, then `/security-review`

## Step 8: Release (next)

Done: README, banner and video with the real album cover.

- LICENSE file (GPL 3.0). The README names it, the file isn't there yet.
- This plan leaves the repo.
- GitHub repo and a release with the installer, when Jack says so.
- The installer deletes files left from older versions.
- Update check from GitHub releases, needs the public repo.

## Scrollbar overlap (decided: accept it)

Maximized windows keep their scrollbar on the right edge, which is where the bar sits. The bar covers the outer 6 px of it along its length, 16 px while a timer or alert shows. "Maximized window" in the mockup shows this.

## Out

Audio switching, server status, drop actions, clipboard history, mic/camera light, next event, radio.

## Name

Smart Sidebar. If it's ever released, it becomes Fillet. Don't use Fillet before then.
