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
- `VIBECAST_DESKTOP=current` opens it on the desktop in use, only when the person asks to watch.
- A worktree made before this file existed needs `git fetch` and a rebase onto `origin/main` first.

```powershell
dotnet build src/VibeCast -c Debug
$env:VIBECAST_WINDOW = '1280x720'; $env:VIBECAST_DATA = "$scratch\data"; $env:VIBECAST_SCRIPT = 'wait:2500;shot:home.png;quit'
& .\src\VibeCast\bin\Debug\net10.0-windows10.0.19041.0\win-x64\VibeCast.exe | Out-Null   # The pipe makes PowerShell wait for it.
```

## The site and the README

- `README.md` stays short, with pictures. What people need to know goes into the pages in `docs`, which are https://channelcat2.github.io/VibeCast/. `docs/_data/nav.yml` is their menu. A push to `main` publishes them.
- When a feature changes, change its page in the same commit. Describe only what is released.
- Pictures come from `tools/site/shots.py`, with the invented films of `tools/site/films.json`. Never use a real library, account or poster. It says at its top how to run it.
