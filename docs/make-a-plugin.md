---
title: Make a plugin
description: Add an app, a video filter, a source of downloads or a page of settings to VibeCast.
---

Each plugin has its own repository. The list of them is `plugins/registry.json` in VibeCast's repository, and only what is listed there can be added under **Settings > Plugins**.

> A plugin is a program. It runs inside VibeCast with the same rights, and nothing holds it back. The list names one exact file for each version, by its SHA-256 and size. Read the code of a plugin before you put it in the list.

The quickest start is to read a finished one: [Video filters](https://github.com/channelcat2/VibeCast-plugin-filters) is small, and [Retro games](https://github.com/channelcat2/VibeCast-plugin-retro) has pages, settings and an app of its own.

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
- A plugin that reads controllers itself calls `host.Press` for what they press. On its own pages it then has them to itself, and on all others VibeCast reads them. SDL3-CS comes from VibeCast, so that there is one SDL in the program. `PadGlyph` draws the buttons of a controller, `PadPicture` draws all of it, and `PadLooks.Of` says which one it is behind an adapter.
- A hint names the button of what is used now, never of one device. `InHand.Say("Press OK to add it.")` turns a sentence for a remote into one for the keyboard, controller, remote or mouse, `InHand.Name(Nav.Menu)` is the name of one button, and `InHand.While` runs something again when another one is taken up.
- `host.Server` is the [VibeCast server](server.md) this VibeCast is connected to, with who is on it. It is always there, and `Joined` and `Online` say whether there is one behind it.
- It is laid out for a height of 1080, and enlarged from there.
- `host.ProfileData` is for what belongs to whoever uses VibeCast, such as their settings. For the first [profile](profiles.md) it is `host.Data` itself. `host.ProfileChanged` tells when somebody else is there, and no page of the plugin is open then. This needs `api` 21.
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

## The picture of its tile

An app has a tile on the home page. Its `Look` gives the name, the colours and the mark. The picture behind them is two files beside the plugin's library, named after the `id` of the `PluginApp`:

- `mine-back.jpg` is what is far away, and fills the tile.
- `mine-front.png` is what stands in front of it, on a transparent ground. It moves a little more when the tile gets the focus. It can be left out.

Both are 800 by 530. About 14 of 360 parts at each side are only seen while the picture moves. The mark and the name lie over the left half, on the `Deep` colour of the `Look`, so what matters belongs at the right. Draw something of your own, in the colours of the `Look`.

VibeCast's own are drawn by `tools/tiles/tiles.py` from `tools/tiles/scenes.js`. Write a scene like those, and `tiles.py my-scene.js <folder>` makes the two files, in the same style. Copy them along with the library:

```xml
<Content Include="tile\*" Link="%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
```

An app without a picture gets rings and light in its colours, with its mark. Older versions of VibeCast ignore the files, so `api` stays as it is.

## Filters

A `VideoFilter` says what it is called and what can be turned. `Create` makes the part that draws, on the Direct3D 11 device of a film or a game. `FilterFrame` has the picture, the target, the colours of both, and for a game how many lines and columns it was made with. A plugin that shows moving pictures finds all of them in `host.Filters`, and `FilterMenu.Build` makes the menu for them, with the presets people save. Keep the whole `FilterChoice` and use `VideoFilter.Values`, which knows those too. `host.TryFilters` goes through them while the picture keeps moving, with Up and Down for the filter and Left and Right for its preset.

Films from Plex and games are filtered with `Create`. Videos of YouTube, Twitch and Instagram are drawn by the browser, so they need `ForWeb` (since version 38): it gives the same steps as WebGL 2 shaders (GLSL ES 3.00) with their constants, and the page carries them out. Without it, the filter is for films and games only. With `VideosOnly` (since version 40) it is the other way round: plugins with games don't get to see it. A film from VLC is already as large as the screen, so a filter that works on its own pixels finds their number in `MadeWidth` and `MadeHeight`. The other streaming services protect their videos, so nothing can be drawn on those.

## Sound modes

`SoundWork` in `VibeCast.Core` spreads sound over the speakers of a room: `new SoundWork(rate, from, to, choice, quick: true)`, and `Work` for each piece of sound. `SoundMenu.Build` makes the menu for a `SoundChoice`. Both are there since version 3. For films, `src/VibeCast/vlc` has the small part that hands VLC's sound over to it.

Most TVs and receivers get stereo from Windows. Since `api` 22, wait for `host.UseSurround(choice.Surround)` before the sound starts, and call `host.UseSurround(false)` when it is over. Windows is then set to 7.1 or 5.1 in between, where that is possible.

## Music in the background

Since `api` 51, `host.AddMusic(music)` tells VibeCast about music that continues behind its pages. An `IMusic` says whether it is `Playing`, gets the media buttons with `Press` where nothing else uses them, and has to be silent once `Rest` is over: VibeCast waits for that before a film, a streaming app, a game or another plugin's app. `host.UseMusicFormat(true)` before the music starts sets Windows to 24-bit, 44.1 kHz where the output supports it. VibeCast puts the usual format back.

## A page that follows how long a button is held

A remote's buttons come to a page as `OnNav`, again and again while a direction is held. A game with a pointer needs more: since `api` 26, `host.HoldRemote((button, down) => ...)` tells it when each button goes down and when it is let go. Return true for the ones the page takes. Home, Menu and the volume stay with VibeCast, and remotes that only tell of presses go on with `OnNav`. Call it with null when the page closes.

## Work in the background

For something that takes long, such as a copy: `host.AddMenu` puts lines near the top of VibeCast's menu, over films and apps too, `host.Tell` says for a moment that it is over, and `host.Playing` tells when to go slowly. They are there since version 9. For something large that nobody waits for, `host.Quiet` says that nothing runs which it could disturb, and `host.Idle` how long nobody has pressed anything. They are there since version 28.

A page that shows the people of a [party](server.md#watch-together) itself says where with `host.PlacePeople`: the middle of each face on a page of 1920 by 1080, by the id of the person. Emojis and messages then come out of those faces, and VibeCast shows none of its own. Null when the page no longer shows them. It is there since `api` 11.

Since `api` 16 such a page can show the characters people chose. `AvatarView` is one on a page, and `Faces.Of` a small round one. With a Direct3D 11 device of your own, `AvatarPainter` draws many into one picture. An `Avatar` is told what it does: `Act`, `Feel` an emoji, `Talk`, and `Press` the buttons of the `AvatarPad` in its hands. After `StandFor` it feels by itself what its person sends to the party. Since `api` 23 it can also `Shoot` its toy gun, and `Point` it at something. Since `api` 25 it can `Wear` hats and outfits, which come with the avatar of its person: give the whole text, such as `fox:wizard.robe`, and it changes by itself after `StandFor`. Since `api` 19, `host.OpenPerson` with the id of a person opens the party panel with the menu of that person, for a click on a character.

An app with a `Join` shows what somebody else in the party runs. With `Takes`, since `api` 12, its page that is open already goes on to that itself, and with `With` it says whether that is on now. Items of the queue that belong to the app come to both as well, when the host chose to open them. `Party`, since `api` 13, gives lines for the menu **More** on the page of the party, which only its host sees.

Since `api` 17, others can follow what the host of the party selects. Call `host.Server.Browses(new Browsing("my-app") { Item = ..., Title = ..., Picture = ... })` whenever something else is in focus, and `Browses(null)` when nothing is. That alone shows its title and picture to those who follow. With `Follow` on the app, its own page goes to that item instead: it gets the page and what is in focus there, and returns whether it shows that.

Since `api` 18 a page with a 3D room of its own can have the characters walk around in that. `AvatarFigure` gives the shapes of a character and how its bones stand at a moment, to be drawn with the page's own light. An `Avatar` stands with `Standing`, takes steps with `Walk`, and looks at a shelf with `AvatarAct.Browse`.

Since `api` 20 the party knows who is which player. `host.Server.Party.PlayerOf(person.Id)` gives the number from 0, below 0 for somebody who only watches, and null with an older server. Use it in a game for several, so that everybody stays the same player from one app to the next.

## Finding titles, and an assistant

Since `api` 29, `host.Guide` finds what there is to watch and play, wherever it is. `Find` looks for words in the library, the streaming services, YouTube and the games of other plugins. `Suggest` finds films and series for a mood. `Seen`, `Started` and `Now` tell what was watched, what can be continued and what is on the screen. Each gives a `Pick` with a title and a picture, and `Open`, `Play` and `Queue` do something with it. They return what is wrong, in words for the screen, or null.

Since `api` 30, `Story` tells more about what is on: the episode, the cast, and what was said until now, as far as subtitles tell. It never tells what comes later. An assistant that sets `Listens` and `Hear` gets the recording of a voice instead of only the words. Ask the person first, because it leaves their PC with you.

Since `api` 31, `Player` tells what can be chosen about what is on, such as its quality and subtitles, and `Choose` chooses it. `Script` gives all that is said in it, also what comes later, where the subtitles can be read, and `Seek` goes to a place. In a party, only those who may use the player can. Each of them says what is wrong, or null.

Since `api` 32, `Owned` lists the films or series of the person's own library, by who plays in them, genre, years and quality. With a plugin that downloads, `Downloader` is its name, `Offers` tells what it can do for a title, such as "Upgrade to 4K", `Download` does that, and `Downloading` tells how far everything is. Show the person exactly what will start, and call `Download` only after they said yes.

Since `api` 33, `Episode` finds one episode of a series in the library by its season and number.

What somebody watched is private. Don't send it, or what is on the screen, to a service before the person has turned that on in your settings.

- `host.AddAssistant` hears what is said to the microphone button before it becomes a search. `Takes` says at once whether the words are for you, and `Ask` gets them. Titles and commands such as "pause" should stay with VibeCast.
- `host.ShowOver` shows a page over whatever is on: VibeCast's own pages, a film, a website or a game. Back closes it.
- An app with games gives them to the guide with `Games` of its `PluginApp`.

## Who can use it on a server

Since `api` 52, a plugin can add permissions to the [groups](server.md#groups-and-permissions) of a VibeCast server:

```csharp
host.AddPermissions(new("My games", [new("library", "Use the library", "Browse and play the games on the server.") { Covers = ["games"] }]));
```

An admin who has the plugin brings them to the server, and then chooses which groups have them. `Guests` and `Members` say how it is until then. Ask with `host.Server.Can("my-games.library")`, and look again when `host.Server.Changed` comes. It is true without a server and on an older one. With `Covers` the server itself refuses that part of what it offers, out of `games`, `art`, `saves` and `shared-saves`, so nobody gets around it.

## Sharing something with the people on a server

If your plugin connects to something of its user's, such as a recorder at home, the owner of a server can share that with the people on it. Implement `IServerAccess` and add it with `host.AddAccess(...)`. Since version 53.

- `Offer` has the words people see. The owner turns it on and chooses the groups under **Settings > VibeCast > Server > Sharing**.
- On the owner's VibeCast, `LetAsync` makes a credential for one device of one person, which works once and for a few minutes. `TakeBackAsync` ends what it gave. Both can be called again for the same device.
- On the other VibeCast, `UseAsync` gets that credential and connects with it. Only that device can read it, the server can't. Keep what comes out of it in `ProfileData`, protected with `host.Protect`. `Drop` forgets it.

Somebody's own connection always stays in use beside one from a server, so say with `Own` and `From` which there is.

## Trying one

`VIBECAST_PLUGIN_DEV` names folders with built plugins, with `;` between them. They run instead of the ones that were added. `VIBECAST_PLUGINS` names another list, an address or a file. What goes wrong is in `plugins.log`, in VibeCast's data folder. When VibeCast stops while a plugin starts, that plugin is off the next time.

## Only for the people on your server

A plugin does not have to be in the public list. A [VibeCast server](server.md#plugins-for-everybody-on-the-server) can offer it to its own people, and nobody else hears of it.

- Put its zip, with the files at its top, into `data/plugins/<id>` of the server, and list it in `data/plugins/registry.json`. That file looks like the public one. `url` is the path below `data/plugins`, such as `my-games/my-games-1.0.0.zip`, and `repo` and `small` are not needed.
- Since `api` 48, the plugin can keep more files in the same folder, such as games, and read them with `host.Server.Read(ServerFiles.File("my-games/some/file"))`, in parts too. Paths are plain names of letters, digits and ` ._-+()`, and none begins with a dot.
- Write the files first and the list last, and never change a file that is listed: the list names its SHA-256.
- With `"restricted": true` beside its `id`, nobody but admins has it until the owner turns on **Use <its name>** for a group. Guests never get it. A server from before this existed offers it to everybody, so update the server first.
- What is in the folder but not in the list is given to nobody.
- An `id` that is in the public list is ignored. A plugin only gets updates from where it was added from.

## Publishing one

1. Give it a higher `version` in `plugin.json`, and commit.
2. Run `tools/plugin.ps1 <its folder> "What is new"`. It tests, builds, makes the release in the plugin's repository, compares its checksums, puts it in `plugins/registry.json` and pushes that to `main`. VibeCast reads the list from there, so no new version of VibeCast is needed. Run it from a checkout of VibeCast that is on the newest `main`. Large files, such as emulators, also go on GitHub one by one. An update then fetches only the ones that changed, and the rest comes from the version that is installed. Updates are out first, and the whole package follows a minute later.
