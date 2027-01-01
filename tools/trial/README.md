Scripts that tried the package of Retro games 1.98.3 on TinyPuter, kept as they were. Their paths are those of C:\VibeCast\retro-1.98.3 there.

- `stripes.py <file.dol>` writes a small GameCube program of our own, with moving stripes and a tone. It runs in retro_player.exe and needs nothing else.
- `run.ps1` installs a package from a registry.json in a hidden Debug copy with its own data, and plays it. The sound goes into a file. `go3`, `go4` and `after` call it.
- `damage.ps1` breaks a package in five ways, and each has to be refused. It starts a released VibeCast.
- `free.ps1` tries the waiting for an open VibeCast, with a stand-in. `drafts.ps1` lists drafts on GitHub.

Still to do: plugin.ps1 compares the small update with what GitHub holds, but never applies it. Install the last public version, apply the small update, compare every file with the whole package, then start it.
