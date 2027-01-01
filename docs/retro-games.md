---
title: Retro games
description: Play the console, arcade, DOS and Macintosh games you own from the couch, with any controller.
---

![The list of games](pictures/games.webp)

1. Add **Retro games** under **Settings > Plugins**. It uses the [video filters](filters.md), which are included in VibeCast.
2. Open it on the home page and choose the folder with your games.

It looks in the folders inside it as well, and knows the console by the file. No games come with it.

On a [VibeCast server](server.md#games-for-everybody), the games can be there for everybody instead. They are fetched when you play them, and their boxes, labels and manuals come from there too.

## Consoles

<!-- When a version adds a console, add its line here. The full list is in the plugin's README. -->

| Console | Files, also inside `.zip` |
| --- | --- |
| NES | `.nes` `.unf` `.unif` |
| Super Nintendo | `.sfc` `.smc` |
| Game Boy, Color, Advance | `.gb` `.gbc` `.gba` |
| Nintendo 64 | `.z64` `.n64` `.v64` |
| Genesis (Mega Drive) | `.md` `.gen` `.smd` `.bin` |
| Master System, Game Gear | `.sms` `.gg` |
| PlayStation | `.cue` with its `.bin`, `.chd`, `.pbp`, `.m3u`, also inside `.zip` and `.7z` |
| PlayStation 2 | `.iso` `.chd` `.cso` `.zso`, not inside `.zip` |
| Dreamcast | `.chd` `.cdi`, `.gdi` or `.cue` with its tracks, not inside `.zip` |
| GameCube | `.iso` `.gcm` `.rvz` `.gcz` `.ciso`, not inside `.zip` |
| Wii | `.wbfs` `.rvz` `.iso` `.wia` `.ciso` `.gcz` `.wad` `.dol` `.m3u`, not inside `.zip` |
| Xbox | `.iso` `.xiso`, not inside `.zip` |
| Xbox 360 | `.iso` `.zar`, a folder with `default.xex` in it, or a downloaded game as the console keeps it, not inside `.zip` |
| PlayStation 3 | `.iso`, or a folder with `PS3_DISC.SFB` or `PARAM.SFO` in it, not inside `.zip` |
| Wii U | `.wua` `.wux` `.wud` `.rpx` `.wuhb`, or a folder with `title.tmd` or `code`, `content` and `meta` in it, not inside `.zip` |
| Arcade | A `.zip` for each game, as MAME names them, such as `pacman.zip` |
| DOS PC | A folder for each game, or a `.zip` or `.dosz` for each. Copies of CDs, as `.iso` or `.cue`. [Myst](#myst) for Windows is here too |
| Macintosh | Disk images, such as `.dsk` `.img` `.image` `.hfv` |

Games of the PlayStation can stay in their `.zip` and `.7z` files. The first start of a game unpacks it, with a screen that says how far it is, and from then on it starts at once. What is unpacked may take 20 GB, which you can change under **Settings > Plugins > Retro games > Storage for unpacked discs**. When that is full, games you have not played for the longest time make room. Your archives and saves stay.

The PlayStation 2 needs a file from the console itself: the program it starts with, often called its BIOS, 4 MB large. It belongs to Sony, so it does not come with VibeCast. Put the one from your console into the folder with the games, under any name.

The PlayStation works without a file, but with its own it starts the way it did back then, with Sony's logo and sound. This file is 512 KB large, mostly called `scph1001.bin` or similar, and goes into the folder with the games too, not inside a .zip file. When you continue from a save, the intro is left out. The settings of Retro games turn it off for all games, and the settings of a game for that one. An American or European file is best, since a Japanese one only takes Japanese games.

The Xbox needs two, which belong to Microsoft. One is the starting program in its chip, 512 bytes large, mostly called `mcpx_1.0.bin`. The other is its BIOS, 256 KB or 1 MB large, in the changed version that emulators need, mostly called `Complex_4627.bin`. Put both into the folder with the games. The first is known by what is in it. The second is found by its name, which has to have “Complex”, “4627” or “Xbox” in it and end with `.bin`.

The Xbox 360 needs no file of its own, but a graphics card that knows Direct3D 12 and a fast processor. Not every game runs well yet.

The PlayStation 3 needs its system software, a file called `PS3UPDAT.PUP`, which Sony gives away. The first time you start one of its games, choose **Download from Sony**, and VibeCast fetches it, about 200 MB. You can also put the file into the folder with the games yourself. The first start of the console unpacks it, and the first start of each game makes all of it ready for your computer, which can take many minutes. A copy of a disc that is still locked needs its key beside it, with the same name and ending with `.dkey`.

The Wii U needs no file from the console, but a copy of a whole disc (`.wud` or `.wux`) is locked with a key of its own. Put that key beside the game, with the same name and ending with `.key`, or into a file called `keys.txt` in the folder with the games. A `.wua` file and a folder with `code`, `content` and `meta` need none. While a game is new, it can stutter for a moment when something is seen for the first time.

A game on several discs is one game in the list, when its files are named “… (Disc 1)” and “… (Disc 2)”. **Change disc** is in the menu while you play.

## Arcade games

Arcade games are known by the names of their files, so keep names like `mslug.zip` as they are. The files go by the list of MAME, version 0.289. A set from another version mostly works, and a game says so when files are missing in it.

- **Coins**: Select (Back, View or Create) puts one in, then Start begins. It costs nothing.
- **Buttons**: 1, 2, 3 and 4 are the lower, right, left and upper button, 5 and 6 the shoulders. The triggers are gas and brake. Trackballs, wheels and guns are moved with the left stick.
- **Boards**: many games need the files of the board they ran on, such as `neogeo.zip` for Metal Slug. Put them beside the games. They don't show up as games, and a game says which one it lacks.
- **Disks**: a few games, such as Killer Instinct, had a hard disk or a CD inside. That is a `.chd` file, in a folder with the name of the game: `kinst.zip` beside `kinst/kinst.chd`.
- Some games check their settings at the very first start and ask for a button.

## Games for DOS

Each game is a folder with all its files, or a `.zip` file of that folder, in the folder with your games. The name of the folder is the name in the list, such as `Doom (1993)`: the year chooses how fast the PC is. Nothing else is needed. VibeCast finds the program that starts the game. If it takes the wrong one, choose another under **Startup program** in the settings of the game. A game on CD works when its discs lie in the folder as `.cue`, `.iso` or `.chd` files: the first one is put in, and **Change disc** in the menu of the game puts in another. When a game asks for the sound card or the version before it starts, as in many collections, VibeCast answers with a Sound Blaster and the version on CD, or with the sound card you chose. What a game writes, such as its own saves, is kept apart, so your files stay as they are. A game that has to be installed from floppy disks or a CD first is best installed on another PC or in DOSBox, and its folder copied.

A game on CDs can also be the copies of its discs, as `.iso` or `.cue` files. All discs of a game lie in one folder and are one game in the list. VibeCast copies the game's folder from the first disc to drive C the first time, as its installer would have done, and puts every disc in a drive of its own, so you don't change discs. This works when a disc holds a game that can run, such as Red Alert. One that is still packed in its installer isn't listed.

- **Keyboard and mouse** go to the game, as on a PC. Because games use Esc themselves, hold Esc for the menu of VibeCast.
- **Controller**: for many known games the emulator chooses fitting keys itself. In others the cross is the arrow keys, Start is Enter, Back is Esc, and the four buttons are Ctrl, Alt, Shift and Space. **Controller**, in the settings of a game, makes the left stick the mouse instead, or a gamepad or joystick of that time.
- **Mouse with a controller**: the right stick moves the mouse, slowly with a small push. The right trigger clicks, and the left trigger right-clicks. If a known game uses the triggers for something else, the shoulder buttons click instead, and if it uses the right stick, that stays as it is. **Right stick**, in the settings of a game, always makes it the mouse, or gives it back to the keyboard.
- **Remote**: in games with a mouse, such as King's Quest V, the arrows move the pointer: a tap for a small step, held it gets faster. OK clicks, Back right-clicks, and Input opens the menu, as do three quick presses of Back. Home leaves the game. Hold OK for a moment to drag, and press it again to drop. In other games the arrows and OK are the arrow keys and Enter, Play/Pause is Space, Page up is Esc and Page down is Ctrl. **Remote arrows**, in the settings of a game, changes which it is.
- **Sound card**, in the menu of a game, on its page and under **Game settings** while you play, puts another one into its PC: Sound Blaster 16 or Pro, Sound Canvas, Roland MT-32, Gravis Ultrasound, AdLib, Game Blaster, Tandy or only the PC speaker. Those that the game offers when it starts are marked. Cards that a game is known to fail with are left out. It counts when the game begins, and **Restart game to apply** does that at once. **Open sound setup** starts the program that came with a game for that. The Sound Canvas plays the instruments that Windows has. The MT-32 needs two files of the real one, `MT32_CONTROL.ROM` and `MT32_PCM.ROM`, in the folder with your games. When a game brings them along, VibeCast finds them there.
- **On-screen keyboard**, in the menu, types with a controller, a remote or the mouse. The left stick pressed in brings it too. **Start other program**, also there, shows all programs of the game, such as its SETUP.
- Quit the game in the game itself, and you are back in VibeCast. Leave it by the menu, and you continue from the same moment next time.

### Myst

Myst was made for Windows, but you need no old Windows for it. ScummVM plays it from the files of the game. Copy the folder of the installed game, or everything on its CD, into a folder of its own in the folder with your games, or put a `.zip` of it there. It is listed with your DOS games.

These editions work: the first one for Windows, Myst: Masterpiece Edition, and the 25th anniversary edition. realMyst and the new Myst from 2020 are different games and do not. When files are missing, the game says which.

- **Controller**: the left stick or the cross moves the pointer, more slowly while you hold the left shoulder button. The bottom button clicks, the right one skips a video, the left one drops a page, the top one shows the map of the Masterpiece Edition, and Start opens the options of the game.
- **Remote**: the arrows move the pointer and OK clicks. Hold OK for a moment, or press Play/Pause, to drag levers and wheels, and press OK to let go. Page up skips a video and Page down opens the options.
- **Mouse**: works as on a PC.
- When you leave the game, your progress is kept. Next time you begin at the linking book of the age you were in, as Myst always did. **Controls**, in the menu, lists all buttons. **Pointer speed** is under **Game settings**.

## Games for the Macintosh

Each game is an image of its disk: `.dsk`, `.img`, `.image`, `.dc42`, `.hfv`, `.hda`, `.toast`, `.cdr` or `.iso`, on its own or in a `.zip` file. What is in it tells that it is for a Macintosh, not its name. Several disks of a game are one game in the list, when their files are named “… Disk 1” and “… Disk 2”. Files packed for the Mac work as they are too: StuffIt archives (`.sit`), also inside `.bin` or `.hqx`, and compressed disk images. They are unpacked the first time.

A game that comes only as an installer is installed by itself the first time, in a Mac you don't see. A few games ask for the name and the serial number from their box when they first start. Type them with a keyboard. They are kept with your saves of the game. When a game brings a newer Sound Manager than the startup disk has, it goes onto a copy of that disk. Before System 7.1 it also needs QuickTime, which is taken from any other Mac disk in your games folder.

Two things belong to Apple, so they do not come with VibeCast. Put both into the folder with the games, under any name:

- **The ROM of a Mac.** The one of a Macintosh Plus, 128 KB large, plays the games in black and white. The one of a Macintosh II, 256 KB large, plays those in colour. With both, each game gets the one that fits its year, and **Mac model**, in the settings of a game, chooses the other.
- **An image of a startup disk**, such as System 6 or System 7. It goes into the Mac before every game that has no system on its own disk. One on the VibeCast server serves every PC: it is downloaded with the first game that needs it. The system must already be installed on the disk, so its installer disks will not do. With several, **Startup disk** chooses one for a game.

When one of them is missing, the game says so. Otherwise the game opens by itself, without the startup of the Mac and its desktop, and when you quit the game you are back in VibeCast. **Startup program**, in the settings of a game, chooses another program on its disks, or **Mac desktop**, where you open the disk and then the game yourself, as it was back then. A disk with many programs shows the desktop by itself. Save with **Save** in the menu, and next time you continue from that moment. An update of the emulated Mac makes a new start of such saved places, so save in the game too where it can. What is written on a disk is kept apart, so your files stay as they are.

- **Keyboard and mouse** go to the Mac. Alt is its Option key. Hold Esc for the menu of VibeCast.
- **Controller**: the sticks move the mouse, the left one quickly and the right one slowly, and B, the lower button, or the right trigger clicks. Y holds the mouse button until you press it again, for the menus of the Mac. A is the space bar, X is Tab, Start is Return, Back is Esc, and the cross is the arrow keys.
- **Remote**: the arrows move the mouse, a small step with a tap and faster the longer you hold them. OK clicks. Hold OK for a moment, or press Play/Pause, to drag or to open a Mac menu, and press OK to let go. **Remote arrows**, in the settings of a game, makes them the arrow keys instead. **Pointer speed** makes it slower or faster.
- **Type text**, in the menu, sends words to the Mac without a keyboard. When you leave a game, VibeCast quits it on the Mac too, so that it can write down what you reached.
- **CPU speed**, in the settings of a game, makes it faster than it was.

Most early games for the Mac were shareware and never came in a box. The best known of them have a cover that was made for VibeCast from the game's own screens, and says so at the bottom. To use another one, put a picture with the same name beside the game.

## Choose a game

Each game shows its box, a description, the year, the maker and how many can play. The boxes come from [libretro-thumbnails](https://github.com/libretro-thumbnails), which can be turned off. A picture beside a game, with the same name, comes first. A cartridge game is recognized by its contents, and when those are in no list, by the name of its file. The labels of the cartridges and the prints of the discs in the game room come from the [LaunchBox Games Database](https://gamesdb.launchbox-app.com), under the same setting.

While something takes a moment, such as reading a large folder for the first time, fetching a game from a server or starting a later console, a moving picture says what is being done and how far it is.

### Boxes, manuals and cartridges

The page of each game has its **Box**, its **Manual**, and its **Cartridge**, which is called **Disc**, **Disk** or **Game board** where a game comes on one of those. In the game room, **View box** is at the bottom right, beside **Play** and **More**: press X or Square on a controller, Play/Pause on a remote or F4 on a keyboard, or click it. The box comes off the shelf into your hand, and the booklet and the cartridge or disc come out of the box. While you play, **Manual & guide** in the menu has the manual, the box and a [game guide](#game-guides). They come up over the paused game just as they look in the game room: you can turn the box, open it, take things out of it and leaf through the manual, with the game darkened behind them. A manual opens at the page you last read, for each game and each profile.

- Left and Right turn the box, the cartridge or the disc around, or turn a page. Up and Down tip them. Up twice shows the contacts of a cartridge.
- In the game room and over a game, the box opens for its manual. While it is loading, it looks out of the box, and then it comes out into your hands.
- In the game room and over a game, the right trigger, fast forward on a remote, Tab or a click with the middle mouse button opens the box, and closes it again. The manual and the cartridge or disc can be taken out of the open box.
- OK zooms in, and out again. From near by, the arrows look around on a box. In a manual, Down alone reads it from the first page to the last.
- Play/Pause (X or Square on a controller, F4 on a keyboard) takes the cartridge or disc out of the box, and Menu the manual. Back puts them back in, and then the box on its shelf.
- Cartridges look like the real ones from all sides, with their screws, ribs, molded words and gold contacts. Games that came in a special one have it: the yellow Donkey Kong 64, the gold Zelda games on the NES, clear Game Boy Color cartridges, and the tall ones of Electronic Arts on the Genesis. European Super Nintendo games have the rounder European cartridge.
- With a mouse, turning the wheel down over the box takes out the cartridge or disc, and up the manual.
- With a mouse, click at the sides to turn, in the middle to zoom in, and right-click to go back.

Not every game has a scan of its manual or of all sides of its box. A missing side is made from what is known about the game, and a missing manual is said. To add one of your own, put it beside the game as a PDF file with the same name.

In the game room the boxes are built like the real ones. A Genesis game comes in a black plastic case that opens like a book, with the paper a little inside its edge and under clear film. A Super Nintendo game comes in cardboard that opens at the end, and a PlayStation disc in a jewel case with a clear lid. The light runs over them as you turn them.

When you start a game, its box lies down beside the console and opens, and the game comes out of it. The box stays there, open, until the game goes back into it.

Cardboard boxes have their real tops, bottoms and narrow sides where somebody scanned them. That is nearly every American Super Nintendo game, and a few games for the NES, the Nintendo 64 and the Game Boys. For many others one narrow side is real, and the rest is painted to match. For PC games the tops and bottoms are always painted.

### Game guides

**Game guide**, under **Manual & guide** in the menu while you play and in the options of a game, opens the guide on [StrategyWiki](https://strategywiki.org), a free wiki with walkthroughs written by its readers. VibeCast shows the website itself and copies nothing from it, so it needs the internet. It looks for the name of the game, and shows the search when there is no page with exactly that name.

- Up and Down scroll, Page up and Page down scroll further. Left and Right choose a link, and OK opens it.
- Back returns to the previous page, and then to the game. Next time, the guide opens where you stopped reading, for each game and each profile.
- Menu has the table of contents, a search and the text size.
- **A guide of your own** opens in its place: put it beside the game as a PDF, text or HTML file with the name of the game and the word guide, such as `Metroid (USA) guide.txt`. For a game with a folder of its own, `guide.txt` in that folder will do. StrategyWiki is then in the menu of the guide.
- The website may check your browser first. That usually takes a few seconds and goes by itself. If it asks for a click, use a mouse.

### Where boxes and manuals come from

The sides of the boxes come from the [LaunchBox Games Database](https://gamesdb.launchbox-app.com) and the [Internet Archive](https://archive.org), and the manuals from the Internet Archive. A manual is fetched when you open it, so the first look takes some seconds, for the large PlayStation 2 manuals up to about 20, and is then kept. As soon as a manual is open, all its pages load ahead. A [VibeCast server](server.md#boxes-labels-and-manuals) keeps the manuals and boxes of its games for every PC. The setting for boxes and pictures turns this off too.

### The game room

![A cartridge on its way into the console](pictures/room.webp)

Your games are in a 3D room at first, and **Theme**, at the top of the list, brings you back to it from there. A bookcase shows the box of every game, with a scan of the real front and the real spine where there is one, and the game you are at floats out to you with its cartridge beside it. The cartridge wears its real label, and a disc its real print. They are fetched ahead of time, those near you first and the rest slowly in the background, and kept on the disk, about 400 KB for each game with its box. A game without a scan gets a label made from its box, and so does every game until its real one is there. The room is furnished for the years of the console: a den of the 80s, a bedroom of the early 90s, a late evening in the 90s, or the first years of the 2000s. What you played lately and your favourites have their own shelves next to the television. The consoles and their controllers have the shapes of the real ones, down to the buttons, the sockets and the vents. An arcade game is played on a cabinet, with the sign of the game lit above it and a coin that goes in first, a DOS game on a PC with its monitor, and a Macintosh game on the Mac itself. Choose a game, and the cartridge comes out of its box, goes into its console, and the television warms up. OK makes it go faster. While a game is still coming from a VibeCast server, or takes long to start, the television shows its box coming together, with how much of it is here, and goes over to the console when that has a picture. A cartridge that was not played for a month gets blown on first. A PlayStation and a GameCube open their lids for the disc, which begins to turn while the lid comes down, a PlayStation 2, an Xbox and an Xbox 360 bring out their trays, and a PlayStation 3 pulls it into its slot. **Reset** in the menu of a game takes you to its console, with the reset button about to be pressed. OK presses it, and Back leaves it alone. A handheld is turned off and on instead.

To go to another console from anywhere on the shelf:

- **Controller**: LT (L2) opens a bar with all your consoles. Left and Right choose one, and so does pressing LT again. Or push the right stick left or right to go to the previous or next console at once.
- **Remote**: Rewind opens the bar, and the skip buttons go to the previous or next console. On a remote without them, hold Up.
- **Keyboard**: F5 opens the bar, and Ctrl+Left and Ctrl+Right go to the previous or next console.
- **Mouse**: click **Jump to** at the top, then a console. A second click selects it.

The bar also has what you played lately and your favourites, and the shelf goes along with you. OK selects, and Back returns to the game you came from. Below the consoles are the letters of the one you chose: press Down to get to them, and Down again for the shelf. Each console opens at the game you were last at there. The first time, it opens at its middle letter, such as M, so that A and Z are equally near.

The room has ten themes. At first it is **Through the years**, a room from the time of each console. The others are places of their own, each with its own desk, television, seat and way of showing your games. The shelves stand still while you go along them, or turn on their place while everything around them stays where it is.

Press the right trigger (R2) on a controller, Fast forward on a remote or Tab on a keyboard, or click **Theme**, to see pictures of all themes at once. Left and Right move through them, and the room changes behind the pictures as you go. OK selects a theme, and Back cancels. **List view** comes first, before the rooms, and shows your games as covers in rows. While it is selected, the list is already seen behind the pictures. The same button works in the list. A remote without that button finds **Theme** in the menu of a game.

![Choosing a theme for the game room](pictures/room-themes.webp)

- **Sunset drive**: a deck above a neon road, under a sun that never goes down. The television sits on the back of a car, and each game is on a neon sign beside the road.
- **Midnight arcade**: rows of cabinets that play their own games, below a mirror ball. The games are in a claw machine, and its claw follows you.
- **Orbit**: a space station with a ringed planet outside. Each game is in a lit pod in the hull of a round tower, which turns on its place to the one you want.
- **Under the sea**: a sunken temple with jellyfish and shoals of fish. The television is a diving helmet, and each game stands in a lit porthole of a ship.
- **Neon rain**: a room high above a city on a rainy night. The games are in a row of vending machines with light behind them.
- **Inside the machine**: on a circuit board, between chips and turning fans. Chips hold each game in a frame of light.
- **Dragon's keep**: a castle hall by torchlight, and something large flies outside. You sit on a throne, and the games are in the niches of a treasury, between candles, coins and jewels.
- **Pixel land**: a sunny land of blocks, coins and small creatures. The games stand on golden star blocks, along steps of bricks.
- **Haunted night**: a graveyard in the fog, with ghosts and an old house. The television is a gravestone, and each game leans on a gravestone, on a hill of old walls with candles and pumpkins.

![Nine themes of the game room](pictures/room-looks.webp)

**Settings > Plugins > Retro games > Theme** has them too.

In a party with others, everyone's characters are in the room, yours too. Yours walks along the shelf with you and looks at the game you are at, and the others are each at the shelf where their person is browsing. Click one with the mouse to open the party with what there is to do with that person. When you start a game, they sit down in front of the television, the computer or the arcade cabinet. **More > Characters** turns them off.

![A character looking at a shelf in the game room](pictures/room-characters.webp)

Walking along the shelves plays a tune, very quietly: each step is its next note. Every console has tunes from its own games, such as the melody of Tetris on the Game Boy or the Moonlight Sonata of Resident Evil on the PlayStation, and each visit begins another one. All of them are old songs and classical music, for newer game music can't be included.

Everything in the room can be heard: boxes on their shelf, a cartridge taking hold of its contacts, the lid or the tray of a console, a disc that turns, the television. In the background there is, very quietly, what one hears through the window. **Settings > Plugins > Retro games > Game room sounds** turns off the background, or all of it.

On headphones, each sound comes from in front of you, follows what makes it, and sounds like the place your theme shows: a soft den, a stone castle, an open meadow, or under water. This turns on by itself when Windows says that headphones are connected. Windows reports a DAC as speakers, so for headphones on one, choose **On** under **Settings > Plugins > Retro games > Spatial audio for headphones**. Nothing changes for speakers and receivers.

## Play

![A game on the picture tube](pictures/game.webp)

| | Controller | Keyboard |
| --- | --- | --- |
| Cross | Cross or left stick | Arrows |
| B, A, Y, X | The button in the same place | Z, X, A, S |
| L, R | Shoulders | Q, W |
| Start, Select | Start, Back | Enter, Space |
| Nintendo 64 | Left stick is the stick, right stick the four C buttons. A is the lower button, B the left one, left trigger is Z, right shoulder and right trigger are both R | Arrows are the stick |
| Dreamcast | Each button in its place, L and R are the triggers, and how far you press them counts | |
| Arcade | Select is a coin. See [Arcade games](#arcade-games) | |
| GameCube | A is the lower button, B the left one, X the right one, Y the upper one. Right shoulder is Z, right stick the C stick. L and R are the triggers, and how far you press them counts: in Super Mario Sunshine, a light press on R sprays while you walk, and pressing it all the way makes Mario stand still and aim | |
| Wii | With a Nunchuk: A is the lower button, B the right trigger, Z and C the left trigger and the left shoulder, 2 the right button, 1 the left stick pressed in, Home the right stick pressed in, + and − are Start and Back. The left button shakes the Wii Remote, the upper one the Nunchuk. Held sideways: 2 is the lower button, 1 the left one, A the right one, B the upper one, and a shoulder or trigger shakes it | The mouse is the pointer |
| Xbox | Each button in its place, and how far you press the triggers counts. White is the left shoulder, Black the right one | |
| Xbox 360, PlayStation 3 | Each button in its place | |
| Wii U | Each button in its place. The first controller is the GamePad, the others are Pro Controllers | |
| [Quick menu](getting-started.md#the-quick-menu) | The logo button (Xbox, PS or Home), hold Back, or Start and Select together | Esc |
| Fast forward | Hold the right stick in, or the right trigger. On PlayStation, Xbox and DOS the games have those buttons themselves, and on Nintendo 64, GameCube, Wii and Macintosh the trigger | |

A Wii Remote is played with an ordinary controller. Each game gets the one that suits it best by itself: the Wii Remote with a Nunchuk, alone, or held sideways, the Classic Controller, or the GameCube controller. **Controller**, under Game settings in the menu, changes that while you play. The right stick moves the pointer, and the mouse does too. For games that are played by swinging or tilting, **Right stick** in the same menu makes it swing or tilt the Wii Remote, and holding the right shoulder changes to the other use for a moment.

The first game you play after opening VibeCast says for a moment how the menu opens. **Settings > Plugins > Retro games > Show menu button hint** turns that off.

The menu in a game has everything else:

- **Save and Load** keep up to 20 moments, each with a picture that has the filter of the game. It also saves by itself, so a game goes on where you left it. The Xbox 360, the PlayStation 3 and the Wii U can't keep moments, so there only the saves of the games themselves count. With a [VibeCast server](server.md), saves can follow you to another room, or be [shared with everyone](server.md#your-saves-and-shared-saves).
- **Controllers**: up to five. **Assign buttons**, in the menu of a game under **Players**, shows the real controller of each console, and its buttons light up as you press yours. Press OK on a button in the list, and then the one you want on your controller. It goes for all consoles or for one. **Fast forward** is in the list too, also for a console that starts without it. The same page chooses who is which player. In a party where everybody runs the game themselves, nobody can fast forward.
- **Menu while you play**: **Resume**, **Exit game**, **Save, load, reset**, **Filters** for picture and sound, **Players** for controllers and the party, **Manual & guide** and **Game settings**. Exiting keeps your place, so you can continue next time. The PlayStation 3, Xbox 360 and Wii U have no save states: there it asks first. Reset asks before it starts the game over. Games with more to offer, such as another disc or an on-screen keyboard, show that too.
- **Picture filter**: games for the TV start on a picture tube, with the preset **Vivid television**, those for a handheld on its small screen. What you choose in a game is for that game. **Applies to** says which games use the filter, and OK lets you give it to all games of the console, or to all consoles with the same kind of screen: picture tubes, handhelds or computers. **Reset filter** goes back to the filter of the console. Games and consoles with a filter of their own keep it, until you let them follow under **Custom filters**.
- **Screen layout**: the Wii U has a second screen, in its GamePad. The settings of a game show the TV, the GamePad, or both. While you play, Back (View, Create or −) and the right stick pressed in together switch to the GamePad and back. When the GamePad is seen, press the right stick in to touch its screen: the stick moves a pointer and A touches. Press it again to give the stick back to the game. A mouse touches too.
- **Black borders**: the Nintendo 64 leaves a few lines black around its picture, which a TV hid. VibeCast finds and hides them. **Game settings** can show them.
- **Sound**: the filter and the mode, in the menu of a game under **Filters**. Left and Right change them, and OK shows the full list. By default a game plays its original sound. The **Sound filter** is a television, an arcade cabinet, a tape and more. The **Sound mode**, such as Game, Cinema or Hall, fills your surround speakers with the stereo or mono sound of a game. VibeCast sets Windows to 7.1 or 5.1 meanwhile, if your TV or receiver supports it. See [picture and sound](picture-and-sound.md#sound-modes). **Applies to** uses both for this game or for all games.
- **Game surround**, in the same place, plays the surround sound that a game has itself. It is on **Automatic** at first:
  - Xbox, Xbox 360, PlayStation 3 and Wii U games play in 5.1 if Windows is set to 5.1 or 7.1 when the game starts, which VibeCast does by itself if your TV or receiver supports it.
  - On the Super Nintendo, Genesis, Nintendo 64, PlayStation, PlayStation 2, Dreamcast, GameCube, Wii, arcade and DOS, some games hide surround in stereo, as Dolby Surround or Pro Logic II. VibeCast recognizes it after a few such sounds, plays it on all speakers and remembers the game.
  - Many of these games start in stereo. Choose **Surround** in the game’s own sound options once. In Super Mario Sunshine it is under **Options > Sound**.
  - **On** always decodes surround, also from plain stereo. **Off** plays the game in stereo.

The source, and the emulators it uses, are in [VibeCast-plugin-retro](https://github.com/channelcat2/VibeCast-plugin-retro).
