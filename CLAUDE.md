# VibeCast

## Trying the app on this PC

Somebody is usually using the PC. A test run must never show on the desktop in use, take the keyboard or make Windows switch desktops.

- Use a **Debug** build and always set `VIBECAST_WINDOW` (such as `1280x720`) and `VIBECAST_DATA` (a scratch folder of its own). That alone puts every window of the run on Desktop 1 of Windows' virtual desktops, and keeps it from coming to the front. Nothing else is needed. See `src/VibeCast/FirstDesktop.cs`.
- Never start a Release build, the installed app, or a Debug build without `VIBECAST_WINDOW` to test something: those open full screen in front of the person.
- Drive it with `VIBECAST_SCRIPT` and look at it with `shot:`. Pictures, films, web pages and frame rates work on a desktop that is not in use. `dev.txt` in the data folder starts with `desktop: 1`. If it says `NOT MOVED`, stop and find out why.
- Never switch the real screen to HDR or back for a test. A Debug build only pretends to, so nothing is needed for that. In a worktree from before this rule, set `VIBECAST_HDR=300,0`. `VIBECAST_HDR=real` uses the screen itself: only when the test cannot do without it, as shortly as possible, and check afterwards that HDR is as it was.
- A scripted run without `VIBECAST_SERVER` uses the real library. It then changes nothing on the server: no places, watched marks or tracks. Prefer the stand-in server (`tools/DemoServer`), and set `VIBECAST_WRITE=1` only when the person asked for it.
- Do not use computer use, `SetForegroundWindow` or real key presses on the window. The script steps `key` and `realmouse` skip themselves while it is on another desktop.
- To see where key presses go, start the run with `tools/unseen.ps1`. It uses a Windows desktop that is never shown and has a keyboard focus of its own, so the steps `focus`, `focus:away` and `hit` are safe there. `dev.txt` then starts with `desktop: its own, unseen`.
- Nothing that is only tried may listen on the network, or Windows asks the person about the firewall, once for each new folder. Listen on `127.0.0.1`, never on `IPAddress.Any`. A Debug build of the server does so by itself (`VIBECAST_SERVER_LOCAL`). Start a Release build or an older version of it with `VIBECAST_SERVER_LOCAL=1` and as `dotnet VibeCast.Server.dll`, never as `VibeCast.Server.exe`.
- `VIBECAST_DESKTOP=cloaked` never shows the window at all, although it draws at full speed and `shot:` and `film:` work. Use it to measure or film anything while the person uses the PC. On the desktop of `tools/unseen.ps1` only some 8 pictures a second are drawn.
- `VIBECAST_DESKTOP=current` opens it on the desktop in use, only when the person asks to watch.
- A worktree made before this file existed needs `git fetch` and a rebase onto `origin/main` first.

```powershell
dotnet build src/VibeCast -c Debug
$env:VIBECAST_WINDOW = '1280x720'; $env:VIBECAST_DATA = "$scratch\data"; $env:VIBECAST_SCRIPT = 'wait:2500;shot:home.png;quit'
& .\src\VibeCast\bin\Debug\net10.0-windows10.0.19041.0\win-x64\VibeCast.exe | Out-Null   # The pipe makes PowerShell wait for it.
```

## Themes of the home page

The programs of Airplanes take long to compile, so they come with the app, in `src/VibeCast/Themes/made`. After each change of `planes.hlsl` or `themes.hlsli`, delete the files there and make them again: build `tools/ThemeShots` in Release and run it with `src/VibeCast/Themes/made made`. `PlaneTests` fails when they are old. ThemeShots also draws single pictures of a theme. Its first lines say how.

## The site and the README

- `README.md` stays short, with pictures. What people need to know goes into the pages in `docs`, which are https://channelcat2.github.io/VibeCast/. `docs/_data/nav.yml` is their menu. A push to `main` publishes them.
- When a feature changes, change its page in the same commit. Describe only what is released.
- Pictures come from `tools/site/shots.py`, with the invented films of `tools/site/films.json`. Never use a real library, account or poster. It says at its top how to run it.

## Testing and releasing without waste

- While working, run only the tests that belong to the change (`dotnet test ... --filter`). Run the full suite once at the end, and for a plugin with `tools/test.ps1 <folder>` on what is committed: `tools/plugin.ps1` then does not run it again.
- Several finished branches go out together with `tools/ship.ps1`. Do not merge main and rerun the full suite in each branch first: the merged result is what gets tested.
- `release.ps1`, `plugin.ps1` and `ship.ps1` wait for their turn by themselves. Do not poll GitHub for the release before.
- `plugin.ps1` takes any worktree of a plugin. No fresh clone is needed: it would have to build everything anew.
- A test must never depend on how fast the PC is. Wait for the thing itself, with a limit so long that it only matters when it never comes.
- Tests run beside each other: classes in one process, and for a plugin with a `tests/parts.txt` several processes too. A class takes as long as all its tests together, so begin a new class when one needs more than some 10 seconds, and put a new emulator test into a part. Tests that only wait belong into one test that does them at once (`SamplePage.Each`).
- Releases build and pack while the tests run. Nothing leaves the PC before they have passed.
- A test must fail when what it waits for never comes. One that went on after its two minutes hid a real fault for days.
- When a publishing command is refused or needs the person's OK, stop and say so. Never try the same thing in another way.
