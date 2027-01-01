# VibeCast

## Trying the app on this PC

Somebody is usually using the PC, often to watch something in VibeCast itself. No test run and no test copy may ever show on their screen, take the keyboard or make Windows switch desktops.

- Use a **Debug** build and always set `VIBECAST_WINDOW` (such as `1280x720`) and `VIBECAST_DATA` (a scratch folder of its own). It then starts itself again on a Windows desktop that is never shown and waits for that, see `src/VibeCast/TestCopy.cs`. Stopping the one you started stops the copy too. `dev.txt` in the data folder starts with `desktop: its own, unseen`. If it says anything else, stop and find out why.
- Never start a Release build or the installed app to test something: those open full screen in front of the person. A Debug build without `VIBECAST_WINDOW` refuses to start.
- Drive it with `VIBECAST_SCRIPT` and look at it with `shot:`. Pages, films and web pages work there. WPF draws only some 5 pictures a second there, and `shot:` leaves out effects of the graphics card in WPF's own pages. The steps `focus`, `focus:away` and `hit` are safe there.
- `VIBECAST_DESKTOP=first` is only for what needs smooth movement or a true picture, such as `pace:`. It uses Desktop 1 of Windows' virtual desktops, and refuses when somebody is on it. Then try later, and do not use `current` instead.
- How evenly Airplanes and its home theme move: `tools/Smooth`. Its window runs at the full rate of the screen and Windows never shows it, so it works while somebody uses the PC. Keep runs short.
- `VIBECAST_DESKTOP=current` opens it on the desktop in use. Only when the person asks to watch.
- A program of your own that opens windows, such as a tool or a test, has to keep to the same: headless, unseen, or never shown.
- A worktree from before this rule still opens copies on Desktop 1, also when somebody is there. Rebase it onto `origin/main` before starting one, or start it with `tools/unseen.ps1`.
- Never switch the real screen to HDR or back for a test. A Debug build only pretends to, so nothing is needed for that. In a worktree from before this rule, set `VIBECAST_HDR=300,0`. `VIBECAST_HDR=real` uses the screen itself: only when the test cannot do without it, as shortly as possible, and check afterwards that HDR is as it was.
- A scripted run without `VIBECAST_SERVER` uses the real library. It then changes nothing on the server: no places, watched marks or tracks. Prefer the stand-in server (`tools/DemoServer`), and set `VIBECAST_WRITE=1` only when the person asked for it.
- Do not use computer use, `SetForegroundWindow` or real key presses on the window. The script steps `key` and `realmouse` skip themselves while it is on another desktop.

```powershell
dotnet build src/VibeCast -c Debug
$env:VIBECAST_WINDOW = '1280x720'; $env:VIBECAST_DATA = "$scratch\data"; $env:VIBECAST_SCRIPT = 'wait:2500;shot:home.png;quit'
& .\src\VibeCast\bin\Debug\net10.0-windows10.0.19041.0\win-x64\VibeCast.exe | Out-Null   # The pipe makes PowerShell wait for it.
```

## Themes of the home page

The programs of Airplanes, Holiday town and Paper valley take long to compile, so they come with the app, in `src/VibeCast/Themes/made`. After each change of `planes.hlsl`, `holidays.hlsl`, `valley.hlsl` or `themes.hlsli`, make them again (those that are still right stay): build `tools/ThemeShots` in Release and run it with `src/VibeCast/Themes/made made`. `PlaneTests` fails when they are old. After each change of `quest.hlsl` (Pixel quest), run ThemeShots with `<folder> touches`: it compares the drawn pixels over a long way and says when a gem or a blob goes untouched. ThemeShots also draws single pictures of a theme. Its first lines say how.

## The site and the README

- `README.md` stays short, with pictures. What people need to know goes into the pages in `docs`, which are https://channelcat2.github.io/VibeCast/. `docs/_data/nav.yml` is their menu. A push to `main` publishes them.
- When a feature changes, change its page in the same commit. Describe only what is released.
- Pictures come from `tools/site/shots.py`, with the invented films of `tools/site/films.json`. Never use a real library, account or poster. It says at its top how to run it.

## Testing and releasing without waste

- While working, run only the tests that belong to the change (`dotnet test ... --filter`). Run the full suite once at the end, always with `-c Release` as `release.ps1` does: a Debug build works several times slower, so tests fail for want of time and `SoundTests.It_is_quick` always does. For a plugin, run it with `tools/test.ps1 <folder>` on what is committed: `tools/plugin.ps1` then does not run it again.
- Several finished branches go out together with `tools/ship.ps1`. Do not merge main and rerun the full suite in each branch first: the merged result is what gets tested.
- `release.ps1`, `plugin.ps1` and `ship.ps1` wait for their turn by themselves. Do not poll GitHub for the release before. Start a plugin's release right away while one of VibeCast runs, also when it needs that VibeCast: it builds, packs and sends meanwhile, and goes public after it.
- `plugin.ps1` takes any worktree of a plugin. No fresh clone is needed: it would have to build everything anew.
- A test must never depend on how fast the PC is. Wait for the thing itself, with a limit so long that it only matters when it never comes.
- Tests run beside each other: classes in one process, and for a plugin with a `tests/parts.txt` several processes too. A class takes as long as all its tests together, and the longest class decides how long everything takes. So begin a new class when one needs more than some 10 seconds, and put a new emulator test into a part. Tests that only wait belong into one test that does them at once (`SamplePage.Each`).
- Releases build, pack and send while the tests run. What is sent is a draft that only the owner of the repository can see. It goes public when all tests and journeys have passed and what was fetched back from GitHub installs, starts and updates, and is deleted when not.
- 0.1.325 did not start on any PC: two libraries held only zeros, left by a build just before a blue screen. So `release.ps1` builds everything twice from nothing and compares, checks every packed file (`tools/intact.ps1`), and starts the released files themselves, new and as an update of the last good version (`tools/starts.ps1`, on a desktop that is never shown). `plugin.ps1` does the same with a plugin. Never add a switch that skips these. They start the last good version too: while that is 0.1.326 or older, no released VibeCast may be open on the PC, see below.
- A new version that does not open gives way to the one that worked last. The update screen (`VibeCast.Updating`, its own copy in the temp folder, without the app's .NET) watches the start: `Watcher.cs` decides, `LastGood.cs` keeps the old version in `<root>\last` until the new one has opened three times. `Watching.Begin` has to stay the very first thing in `Main`, and `Main` may use no type that could fail to load before it. `refused.txt` keeps the bad version from coming again. `release.ps1` follows every release with a broken one and wants it back (`Confirm-Back` in `tools/back.ps1`).
- The VibeCasts of one Windows user find each other by names such as `VibeCast.SingleInstance`. One with `VIBECAST_DATA` has names of its own (`Names.cs`), only ever touches programs of its own install folder, and leaves the remote helper alone, so a check can run beside the person's VibeCast. A new name that Windows knows, or a search for processes, has to go through `Names`. **Up to 0.1.326 that is not so**: while a check has such a version open, the person's own does not open, and one that is started beside theirs brings theirs to the front. `Test-OwnNames` tells them apart and `Confirm-Free` waits for those. Start a released VibeCast in a script only inside `Use-Released` (`tools/starts.ps1`), which takes turns, and with a `TEMP` of its own, as the update screen deletes older copies of itself there.
- `tools/GoingBack/cases.ps1` breaks a version in 27 ways and looks whether the one before comes back. Run it when something about updates, `Main` or `VibeCast.Updating` changes. The person's VibeCast can stay open. It starts nothing when the trial version has no names of its own.
- To withdraw a version, mark its release as a pre-release and the one before as the latest. The next version then comes without a small update.
- `release.ps1` remembers which files passed the tests and the journeys. When it failed later, run it again as it is: only what is missing is repeated. A test that failed is fixed in a commit, and then all run again.
- `tools/Journeys` starts the real app, unseen, against stand-ins for Plex and all websites, and goes through it: films, menus, every streaming app, the plugins installed on this PC, a controller, themes, filters, updates, the sound output, films without HDR on an HDR screen, parties of two copies with a server, Alt+F4. About a minute. `release.ps1` publishes nothing when one fails. Build with `dotnet build tools/build.proj` (the tests too, all at once), then run `Journeys.exe` with words of the names you need, such as `films`. A new app, page or way of control gets a journey in `Journey.cs`. Its steps wait with `expect:<step>~<regex>`, never with a time.
- Whether the sound of films stays with the picture: `tools/SoundSync`. Build it with its `build.ps1 <folder>`, then run `SoundSync.exe films\truehd.mkv 1 0 wait:5000` there. It plays TrueHD, DTS-HD and Dolby Digital Plus into a receiver that only keeps time, so nothing is heard. Do this after each change of `vlc/vibecast.c` or of the version of VLC.
- What freezes the page: `Journeys.exe profile films` shows the code behind every halt. Windows of WPF are drawn while everything waits when they are shown or change size, so keep the size.
- When 1 to 3 tests fail in `release.ps1`, they run once more, alone, after building and packing (`tools/again.ps1`). More failures, a second failure or a run that did not finish stop the release. It prints `PASSED ONLY ON THE SECOND TRY` with their names: make those steady next, they are not fine.
- A test must fail when what it waits for never comes. One that went on after its two minutes hid a real fault for days.
- When a publishing command is refused or needs the person's OK, stop and say so. Never try the same thing in another way.
