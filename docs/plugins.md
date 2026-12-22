# Plugins

A plugin adds an app, video filters, a way to download titles or settings to VibeCast. Each one has its own repository. `plugins/registry.json` here lists them, and only what is listed there can be added under **Settings > Plugins**.

**A plugin is a program.** It runs inside VibeCast, with the same rights, and nothing holds it back. So the list names one exact file for each version, by its SHA-256 and size, and VibeCast adds nothing else. Read the code of a plugin before you put it in the list.

| Plugin | What it does | Needs |
| --- | --- | --- |
| [Reelhound](https://github.com/channelcat2/VibeCast-plugin-reelhound) | Downloads films and series through the Discord bot for Overseerr | |
| [Video filters](https://github.com/channelcat2/VibeCast-plugin-filters) | A picture tube, video tape, film grain and more, for films and games | |
| [Retro games](https://github.com/channelcat2/VibeCast-plugin-retro) | Super Nintendo games | Video filters |

## How one is made

A class library for `net10.0-windows` with one public class that is an `IPlugin`. It is built against `VibeCast.Sdk.dll` and `VibeCast.Core.dll`, which are in its `lib` folder and which it does not bring along. `tools/sdk.ps1` puts the current ones there. The project needs `<EnableDynamicLoading>true</EnableDynamicLoading>`, and `<Private>false</Private>` on both.

```csharp
public sealed class MyPlugin : IPlugin
{
    public void Start(IPluginHost host) => host.AddApp(new PluginApp("mine", look, () => new MyScreen(host)));
    public void Stop() { }
}
```

- `Start` runs on the interface thread, and the home page waits for it. It only says what there is.
- `Stop` ends threads, timers and devices. What was added through the host goes by itself.
- A page is a `Screen`. It gets the buttons of remotes, keyboards and controllers as `Nav`, and everything has to work with those alone.
- It is laid out for a height of 1080, and enlarged from there.
- `host.Data` is for what it saves. `host.Folder` is replaced with every update.

Beside the code lies `plugin.json`:

```json
{
  "id": "retro",
  "name": "Retro games",
  "description": "One or two sentences for the settings.",
  "version": "1.0.0",
  "api": 2,
  "assembly": "VibeCast.Retro.dll",
  "requires": { "filters": "1.0.0" },
  "icon": "M4 5H20V16H4Z"
}
```

- `api` is `PluginApi.Version` of the library it was built against.
- `requires` names other plugins and the lowest version that will do. A higher first number does not do, because it stands for changes that break others. They are added along with it, start before it, and turning one off turns off what needs it.
- `icon` is a line drawing on a 24 by 24 square.

## Filters

A `VideoFilter` says what it is called and what can be turned. `Create` makes the part that draws, on the Direct3D 11 device of a film or a game. `FilterFrame` has the picture, the target, the colours of both, and for a game how many lines and columns it was made with. A plugin that shows moving pictures finds all of them in `host.Filters`, and `FilterMenu.Build` makes the menu for them. `host.TryFilters` goes through them while the picture keeps moving, with Up and Down for the filter and Left and Right for its preset.

Films from Plex and games can be filtered. The streaming services can't: their players draw the picture themselves, and most of them protect it.

## Sound modes

`SoundWork` in `VibeCast.Core` spreads sound over the speakers of a room: `new SoundWork(rate, from, to, choice, quick: true)`, and `Work` for each piece of sound. `SoundMenu.Build` makes the menu for a `SoundChoice`. Both are there since version 3. For films, `src/VibeCast/vlc` has the small part that hands VLC's sound over to it.

## Trying one

`VIBECAST_PLUGIN_DEV` names folders with built plugins, with `;` between them. They run instead of the ones that were added. `VIBECAST_PLUGINS` names another list, an address or a file. What goes wrong is in `plugins.log`, in VibeCast's data folder. When VibeCast stops while a plugin starts, that plugin is off the next time.

## Publishing one

1. Give it a higher `version` in `plugin.json`, and commit.
2. Run `tools/plugin.ps1 <its folder> "What is new"`. It tests, builds, makes the release in the plugin's repository, downloads it again to compare, and puts it in `plugins/registry.json`.
3. Commit `plugins/registry.json` and push it to `main`. VibeCast reads the list from there, so no new version of VibeCast is needed.
