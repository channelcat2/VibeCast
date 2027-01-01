---
title: VibeCast server
description: Bring VibeCasts together, at home and in other houses, with a name and a character for everybody.
---

A VibeCast server is a small program that you run yourself, on a NAS, a PC or anything else that is always on. Everybody who connects to it has a name and a character there. VibeCast works without one, and with one it adds:

- **Parties**: [watch and play together](#watch-together) in several houses, with messages and emojis.
- **Games for everybody**: [one collection](#games-for-everybody) that every VibeCast plays from.
- **Saves everywhere**: [go on](#your-saves-and-shared-saves) on another VibeCast where you left a game.
- **Phones**: [take part](#take-part-with-a-phone) by scanning a code.
- **Friends**: [see who is watching what](#friends-and-privacy), as far as they share it, and recommend something to each other.

**[Set up a server](server-install.md)** in a few minutes, or [connect to one](#connect-to-a-server) that is there.

## Connect to a server

1. Open **Settings > VibeCast > Server** and choose **Connect to a server**. VibeCast looks for it on your home network by itself.
2. Enter the code. Somebody who is connected [makes it for you](#invite-people). A new server shows a [setup code](server-install.md#become-the-owner), and whoever enters that one owns the server.
3. Say who you are: choose yourself, or **New profile** with a name, a character and a colour. There are 24 characters, from a fox and an axolotl to a robot and a bucket of popcorn, and the large one shows how it waves, watches, plays and laughs. **Hats**, **Outfits** and **Face** beside **Character** [dress it up](#hats-and-outfits).

![Choosing one of the characters](pictures/characters.webp)

Your own character then stands for **Party** in the [quick menu](getting-started.md#the-quick-menu). Choose somebody there to invite them. **Profile** changes your name and character, or who you are.

With [profiles](profiles.md) in VibeCast, each one is a person of their own on the server, and is added there by itself.

If the server is in another house, somebody who is connected sends you an invitation. Choose **Enter invitation code** and type it, or paste it with Ctrl+V. It knows by itself where the server is, and you need no VPN.

If the owner [shares something](#sharing) with you, VibeCast asks once whether to connect it.

## Sharing

The owner of a server can share their Plex with the people on it, and what some plugins offer. Nobody has to be invited on Plex by hand. Everything is off until the owner turns it on.

**If you own the server**, open **Settings > VibeCast > Server > Sharing**:

- **Share Plex** uses the Plex server this VibeCast is connected to, which has to be yours. Choose the **Libraries** people see, and the groups under **Who can use Plex**. Admins always can, and they decide with you who is in a group.
- A plugin of yours that can be shared is listed below it, with its own switch and groups. Without one, there is only Plex.
- **People** shows who is connected. Press OK on somebody to remove their access, or to allow it again.

Your VibeCast gives and removes access, so it happens while it is open. Your Plex sign-in stays on your PC. Everybody gets their own access, and loses it when they leave the group or the server, or when you turn sharing off. Anybody you already shared with on Plex yourself keeps that, with the same libraries.

**If it's shared with you**, VibeCast asks once, after you connect to the server or later on the home page. Choose **Connect**. For Plex you sign in with your own account, a free one is enough, and the owner sees your Plex username. The rest happens by itself, as soon as the owner's VibeCast is open. If it needs a plugin from the server, VibeCast tells you before it installs one. If you have a Plex server of your own, it stays in use until you choose the other one. To connect later, change servers or disconnect, open **Settings > VibeCast > Server > Sharing**.

People who join a party from a phone without a profile get nothing of this.

## Invite people

**Settings > VibeCast > Server > Invite people** asks whom it is for, a new member, guest or admin, or another VibeCast of yours, and then shows six digits. On the other VibeCast they go in after **Connect to a server**. A code works once, for five minutes. **Your other device** connects with your name and your saves, so keep that code to yourself.

On a server that is [reached from anywhere](server-install.md#reach-it-from-other-houses), it shows an invitation of 15 letters and digits instead. Send it to whoever you invite. It works once, for a day.

The owner can take people off the server again: choose them in the same list.

## Friends and privacy

Choose somebody under **Settings > VibeCast > Server > People**, or under **Party > People** in the quick menu, and then **Add friend**. They get a request, and once they accept, you are friends.

**Friends and privacy** in the same settings, and under **Profile** in the quick menu, has what you decide about others:

| Setting | What it does | At first |
| --- | --- | --- |
| **Status** | **Do not disturb** keeps messages and invitations off the screen, and they wait in the menu. With **Appear offline** others don't see that you are there, except in a party with you | Online |
| **Share what you watch and play** | Shows it beside your name while it is on, for friends or everyone | No one |
| **Include titles** | Without it, others only see the app, such as "Watching Netflix" | On |
| **Who can invite you to parties** | Whoever can't doesn't see you among those to invite | Everyone |
| **Who can join your parties** | They come into a party that you host without an invitation. Friends who can't join by themselves can ask you | Only invited people |
| **Who can message you** | Also for recommendations. Messages in a party always work | Everyone |

What you watch and play is never shared unless you turn it on. The server passes it on while it is on, and keeps no history of it. Videos of your own that Plex doesn't know are shown without their names.

**Block** somebody and they can't write to you, invite you or join your parties, and always see you as offline. They aren't told. **Blocked people** in the same place has them all.

### Recommend something

The menu of a film, a series, an episode or a video has **Recommend**. Choose somebody, and they get a note that opens it. What waits for you is under **Recommended to you**, in the quick menu under **Party** and in the server's settings. For a film or a series from Plex, they need it in their own library too.

## Games for everybody

A server can hold the games for [Retro games](retro-games.md). They are then in the list of everybody who is connected, beside their own, with boxes and descriptions as usual.

- **Playing**: a game is fetched the first time you play it, and stays on your PC while there is room.
- **Ahead**: **Download** on the page of a game brings it now and keeps it. Then it can be played while the server is off.
- **Room**: **Settings > Plugins > Retro games > Games from the VibeCast server** says how much room they take on your PC, how much they may take, and removes them again. When it is full, those that were not played for the longest time go first.

### Add games

This and what follows needs version 1.22 or newer of the app Retro games.

**Settings > Plugins > Retro games > Games from the VibeCast server > Add games to the server** shows which of the games on your PC the server does not have. Copy everything at once, or choose first: Right on a console takes all of its games, and OK shows them one by one. The line **Copy what you chose** adds up their size and says about how long they will take. **Another folder or drive** takes them from elsewhere, such as a USB drive, and files and folders can be dropped on the page with the mouse.

- Games of several discs or tracks are copied whole. Yours stay where they are.
- A page shows how far it is, the game it is at, the speed and the time that is left, with **Pause** and **Stop**. You can leave it: copying goes on in the background. While a film, an app or a game is on, it slows down as soon as your connection is full, so that nothing stutters.
- **Copying games** in VibeCast's menu says how far it is, wherever you are. When all is done, or something went wrong, a small note says so, and the page lists what was left out and why.
- When the connection breaks or VibeCast is closed, it goes on by itself where it was.
- Members and admins can do this, unless an admin turned it off for members.

You can also put games into the folder `data/games` of the server yourself, for example over a network share of your NAS, which is the fastest way for very many. It looks there every minute, and what is new, changed or gone there is so for everybody.

### Boxes, labels and manuals

The server also keeps the boxes of its games with all their sides, the cartridge labels, the disc prints and the manuals. Each PC keeps what it has shown, asks the server for the rest, and goes to the internet only for what the server lacks. What it finds there is brought to the server for everybody else.

- Copying a game to the server sends its box and label along by itself, right after the game. Its manual follows a little later.
- Games that were there before get theirs bit by bit, while a PC that may add games is on and nothing plays. Manuals are large, so they come one at a time with pauses between them, and many games take some hours. **Boxes, labels and manuals on the server**, on the page **Games from the VibeCast server**, says how many are there.
- They lie in the folders `data/art` and `data/manuals`, take 40 GB each at most, and stop when the drive has only 10 GB left.
- Manuals and the sides of the boxes need version 0.1.120 of the server and version 1.44.0 of Retro games. With an older one, each PC gets them from the internet.

### Manage games

**Manage the games on the server**, on the same page, shows everything there by console, with its size and the room that is left, and finds games by name. Admins choose a game to:

- **Rename** its file. The title of a game that VibeCast knows stays the same.
- **Replace** it with another copy from their PC.
- **Remove** it, also many at once with **Choose several**. All saves stay, and for a week everything under **Removed** can be brought back.

### System files

Files that a console needs itself, such as the BIOS of a PlayStation 2, can be added in the same way. The server keeps them in `System files`, in a folder for each console with the name it has in the list of games, such as `System files/PlayStation 2`. A PC without them gets them from there when a game needs them. They don't come with VibeCast, so use the ones of your own console.

PlayStation 3, Xbox 360 and Wii U games that are folders, and downloaded Xbox 360 games, are not shared. They belong into the folder with games on each PC.

## Plugins for everybody on the server

The owner of a server can offer plugins that are only for the people on it. They are under **Settings > Plugins > Available plugins** with all others, and the text beside the list says which server they come from. Updates come from the server too, by themselves when automatic updates are on. After you leave the server, such a plugin stays as it is.

The owner can keep a plugin for some people only. It is then off for everybody until the owner turns it on for a group, under **Settings > VibeCast > Server > Groups and permissions**. Guests never get it.

When a plugin that you have leaves VibeCast's public list and your server offers a newer version of it, its page has a line that gets it from there. Its settings and saved files stay, and updates come from the server from then on.

A plugin is a program with full access to your PC, so only add one if you trust whoever runs the server. New ones can only be put there by somebody with access to the server's own files, not over the network. [How to offer one](make-a-plugin.md#only-for-the-people-on-your-server).

## Your saves and shared saves

Your own saves of retro games follow you to every VibeCast you use. Under **Saves**, on the page of a game or in its menu, you see them all with their pictures, and next to them the ones that people on the server share:

- **Share** puts a copy of one of your saves on the server, where you can give it a name. Your own save stays as it is. In a game, **Save and share** does both at once.
- **Play** goes on with a shared save. It is kept apart from your own saves, so nothing of yours is overwritten. When you leave the game, the shared save is updated for everyone. Each one shows who played it last and when, and who is playing it right now.
- **History** lists everyone who played it, when and for how long. You can restore or copy earlier versions, as long as the server still keeps them. It keeps at least the one before the current, and usually ten.
- **Copy to my saves** puts a copy in one of your empty slots.
- **Rename** is for every member. **Delete** is for whoever shared the save and for the owner of the server.

If two people play the same save at the same time, both are kept: the one who leaves last gets a separate save, with their name in it. Without the server you can go on with shared saves you have played before, and your progress is sent once it is back. If someone deletes a save that you are playing, you keep a copy in your own saves.

Only the save goes to the server, never the game. A game can have 50 shared saves. The Xbox 360, the PlayStation 3 and the Wii U are not part of this, and Macintosh saves can't be shared.

If you used **Everybody's** saves before, they are now shared saves too.

## Watch together

Open the [quick menu](getting-started.md#the-quick-menu) with **Menu** on a remote (Input on a Chromecast remote), Start on a controller, or by holding Esc on a keyboard, and go to **Party**. Without a party, it shows the people on your server: choose a face to invite them, and the party starts. Without a server, enter the invitation code of a friend there, or set up a server.

### Everyone has what they need

Choose **Start party** under **Party** in the quick menu. Pick who is coming, and under **What should everyone have?** the things you want to use together: your Plex server, Netflix, Crunchyroll, Disney+, Hulu, HBO Max, Prime Video, Apple TV or Retro games. It shows which of them you have yourself. VibeCast remembers your choice for the next party.

![Choosing who is coming and what everyone should have](pictures/party-start.webp)

Whoever joins and is missing something sees **Party setup**, with one button for each step: **Sign in**, **Accept invitation**, **Install** or **Turn on**. Everybody can do that later too, and can join with something missing. **Party setup** is on the page of the party, and under **Party > More**, also during a film.

![Party setup, with what each person has and a button to add someone to Plex](pictures/party-setup.webp)

Below the steps, everybody sees who has what. As the host, choose **Change what's needed** to ask for something else.

**Adding someone to Plex**: if your Plex server isn't shared with someone, **Add to Plex** is beside their name. If somebody can't open a film from your server, VibeCast offers this by itself, also when you hadn't chosen Plex for the party. Choose the libraries they may watch, then **Send invitation**. Nothing is shared before that, and libraries with personal videos are off until you turn them on. They accept with one press in Party setup, and what the party is watching opens for them. Only the owner of a Plex server can share it. They keep their access after the party; to remove it, open **Manage Library Access** at app.plex.tv.

- Everybody uses their own accounts. VibeCast only tells the party whether somebody is signed in, never with what. The one exception is the Plex username of somebody who needs access, which only the host sees.
- Someone with a Plex server of their own uses the host's during the party, and is back on their own afterwards.
- Disney+ and Apple TV don't always show whether you are signed in. Open them to check, then choose **I'm signed in**.
- For Retro games, everybody needs the plugin, and only the host needs the game.
- Whoever couldn't open what the party has on is brought back to it by themselves once they have installed the plugin, signed in or accepted the invitation, wherever they did that.
- YouTube, Twitch and Instagram aren't in the list, because videos opened from a party work without an account. Private reels and reels for adults still need one.

### The party in the quick menu

![The party in the quick menu, with the queue](pictures/party-panel.webp)

During a party, the quick menu opens at **Party**, over films, apps and games. In a game it opens at the game, and Party is one press to the left. It shows, from the top:

- **What makes sense right now**, such as **Return to party**, **Join game**, **Start queue** or **Add to queue**. If you are elsewhere, the way back to the party is chosen already, so Menu and OK bring you back.
- **Up next**, the whole queue with who added what. Choose something to play it now, move it or remove it, as far as the host lets you.
- **Emojis**: one press sends one. On a keyboard, 1 to 4 send them, and 5 shows all. Up from the round **Party** button leads to the one you sent last. **Aim and fire** is beside them.
- **People** shows how it goes for everybody: **Loading**, **Ready** while it is paused, **In sync**, how many seconds they are behind or ahead, **Browsing**, **Picture-in-picture**, or **Can't open it**. Choose somebody for more. **Invite** is first in it. While you are alone in the party, **Invite** takes the place of **People**.
- **Messages** and **Leave**.
- **More** has everything else: what you can do now, such as **Polls** and **Phones**, then **Host controls**, and then what is only about you: **Display and sounds** and your **Profile**.

When somebody is out of sync, **Sync all** is there for the host.

A bell on your character means that an invitation is waiting. Then the menu opens at it, and OK joins. When you move the mouse or press a button, the people of the party also show at the right edge for a moment, and a click on them opens the party.

When something else comes on, a card at the top says so to everybody, the host included, and shows for whom it still loads. The others see already while the host is opening it.

Notifications of the party can be used too. Click one, or open the quick menu while it is up, to do what it offers, such as **Join**, **Reply**, **Watch** or **Start game**. Until then, a notification takes nothing from what you are doing.

How it goes for others needs VibeCast 0.1.129 for everybody and on the server.

### Host and queue

- **The host** is whoever started the party, and wears the crown. What they choose opens for everybody at the same time, in any app, and stays at the same place. Of several quick choices, the last one counts. When they pause, move or skip, so do all. They sort the queue, and can take somebody out or make somebody else the host.
- **What the others may do** is up to the host, with three switches in **Party > More**, under **Host controls**. **Everyone can pause** includes resuming and skipping, and is off at first. **Everyone can add to queue** is on at first. **Everyone can switch videos** lets them play something else for all, and is off at first. Starting a game stays with the host. A change counts at once, in every app, and the others are told. The last two need version 0.1.164 of the server and of everybody's VibeCast.
- **Who paused**: a notification shows everybody who paused, resumed or skipped. While only the host may do that, the buttons of the others leave the video alone, and a note says why.
- **Starting one**: choose somebody under **Party** in the quick menu, also while you watch something. In Plex, a title also offers **Watch together** before it plays.
- **Play now or Add to queue**: choose something to play while you are in a party, and a small menu asks. For the host, **Play now** opens it for everybody. For the others, **Add to queue** comes first, and **Play only for me** leaves the party's film for something of their own. It asks in Plex, YouTube, Netflix, Crunchyroll, Twitch, Prime Video, Apple TV and Instagram, for videos on the home page and for retro games. In Disney+, Hulu and HBO Max it asks once the video has started, and pauses it meanwhile.
- **The queue**: everybody can add to it, unless the host turned that off. When something ends, the next one starts for all, also when that is a game of the host. When the next video is in the same app, the app stays open and goes straight to it. When it is in another app, the last picture melts into the artwork of the next one and then into the video, without the home page in between. After a game the host is asked first. The host changes the order with **Move up** and **Move down**: open Party and choose something in the queue. The notification when something was added leads there too.
- **Looking around**: go to the home page, another app or another video, and what the party watches shrinks into the corner without stopping and goes on there. It is silent while you play something yourself. Opening the app it runs in brings it back to the whole screen, and Back from there leads to the pages of that app.
- **Return to party**: hold Home on the remote, or press it on the home page. On a controller that is the button with the logo, and on a keyboard Ctrl+0. When nothing is on, the party opens in the quick menu. You can also click the small picture, press Back on the home page, or press Menu and then OK. **Picture-in-picture** under **Party > More** takes the picture away.
- **Follow host**: choose it under **Party > More** to see what the host selects while they browse, before anything plays. Retro games, from version 1.63, goes to the same game in your own list or game room, and for other apps you see the title and its picture. Press Back, or go anywhere yourself, to stop. It continues after a film or game ends.
- **Party mode**: a switch of the host under **Party > More**, for everybody. Everyone sees which mode is on.
  - **Separate**: everyone does what they want, and only the queue is shared. When the queue starts something, whoever watched the last title goes on to it, and the others get a note and can join with one press.
  - **Shared**, as every party starts: everyone is brought into the same apps, films and games as the host, and looks around in them on their own.
  - **Lock to host**: everyone stays with the host. What the host plays stays on the whole screen: Back doesn't leave it, and whoever was somewhere else is brought to it. While nothing plays, you see what the host selects: in Retro games and the video store your own room follows along, and for other apps you see the title and its picture. When the host picks up a box, turns it or opens the manual in Retro games, you see the same on your PC, in the theme of the host's game room. A manual that your PC can't get, such as a PDF the host added, is only announced. This needs version 1.85.0 of Retro games on both PCs. You can open your own menu, settings and party at any time and stay there as long as you like. When you close them, you are back with the host. Nobody is pulled out of a game of their own, and you can always leave the party. When somebody else becomes the host, the mode goes back to Shared.
- **Opening an app in a shared party**: when something plays or is in the queue, a menu asks first. **Open for everyone** ends what is on and clears the queue, **Add to queue** opens the app after everything else, and **Open only for me** leaves the others where they are. When nothing is on and the queue is empty, it opens for everybody right away.
- **Leaving**: **Leave party** is on its page and in the menu. The host can also choose **End for everyone**.

A button of a Bluetooth remote can lead to the party too: under **Settings > Devices > Remotes**, give it **The party**.

### Take part with a phone

Go to **Party** in the quick menu, then **More** and **Phones**, and scan the code with the camera of a phone. A page opens in its browser, and nothing has to be installed. It works on your Wi-Fi and with mobile data, as long as the phone can reach your server.

- **My phone** is for your own phone. It acts as you, with everything you may do in the party. That code works once, so nobody else can use it afterwards.
- **Guests** is for people without VibeCast. They choose a name and a character, and show up in the party like everybody else. They see the messages from after they joined. The code works until the party ends.

On the phone, you can send reactions and messages, search YouTube or paste a link to add a video, see what plays and what is next, give it a thumbs up or down, ask polls and vote in them, and remove what you added. Pausing, skipping, playing something now and adding follow the same three switches of the host as everybody else. The host's own phone also sorts the queue by dragging, and has the three switches.

A phone gets into that one party and to nothing else on the server. Everybody can disconnect their own phone under **Phones**. The host can also disconnect a guest there, or choose **Disconnect all and create a new code**. When the party ends, so does the connection of every phone.

The browser of the phone shows a security warning the first time, because the server has made its certificate itself. Choose to continue to the site. A [free web name](#a-web-name-for-phones) takes the warning away.

This needs version 0.1.168 of the server and of the VibeCast that shows the code. In an older VibeCast, a guest is shown as **Someone**.

### Vote on what comes next

Under everything in the queue are a thumbs up and a thumbs down, with how many people gave them and who. Go to **Party** in the quick menu, choose the title in the queue and then the thumb. Choose it again to take your vote back. They are also on the phone page.

What more people like moves up in the queue, and what fewer like moves down. What the host put somewhere with **Play next**, **Move up** or **Move down** stays there. Votes only change the order: nothing starts earlier because of them.

### Polls

Ask everybody something while you watch, such as who gets voted off the island. Choose **Party > More > Polls** in the quick menu and then one of these:

- **Write a poll**: type or say the question and its answers in one line, such as "Who gets voted off? Rob, Sandra, Parvati". Without answers they are Yes and No. A poll can have up to eight.
- **A ready question**, such as **Who wins?** Then write the answers, or choose the people in the party or answers you used before, such as the same contestants in the next episode.

The poll shows at the right of the picture for everybody, and the film goes on. To vote, open the emojis while it is there: hold **Menu** on the remote, or Start on a controller. With the mouse, click an answer. Later, choose **Vote** under **Party**. Everybody sees at once who voted for what, and you can change your vote until the poll ends.

When you know how it went, choose the poll under **Polls** and then **Mark the right answer**. Everybody sees who called it, and their characters celebrate. Whoever asked and the host can do that, end the poll or remove it. Each person can have one open poll at a time. Somebody whom the host muted can vote, but not ask.

Votes and polls need version 0.1.206 of the server and of everybody's VibeCast. They are gone when the party ends.

### Reactions

The characters of everybody in the party sit small in the lower left corner and watch the film with you, with popcorn. They are low enough for the black bar below a wide film, and beside its subtitles. Everyone's name is under their character, which **Name tags** under **Party > More > Display and sounds** turns off. On the home page they are there too and look at you, and the selected row stays clear of them. An emoji that somebody sends flies out of their character, who feels it too: it laughs, cries, claps or falls in love. Some emojis are acted out with the real thing: see [below](#emojis-with-props). What somebody writes to the party stands above them while they talk. They fidget while it loads for somebody, and go away while the buttons of the film are there, unless you use the mouse. Whoever joins jumps up and waves, and whoever leaves waves before they go. When somebody loses the connection for more than a few seconds, their character yawns and dozes off, and their place in the party is kept for two minutes. It wakes with a stretch and a wave when they are back. Films play as smoothly as without them. **Show people on screen**, in the same place, lets them come only when something happens, or turns them off for you.

![Four characters watch a film, and one of them laughs](pictures/party-film.webp)

To react, hold **Menu** on the remote (Input on a Chromecast remote) or Start on a controller. On a keyboard, hold Esc and press 1 to 4 for an emoji, 5 for all of them or 6 to aim and fire. In a game, a controller has them in the quick menu, under **Party**. With the mouse, click your own character or the emoji at the right edge. A menu opens at your own character, with the emoji you sent last already chosen, so pressing OK sends it again. The line at the top says what you're about to send. The player controls are hidden while it is open:

- **Who it's for**: the faces at the top. **Everyone** is chosen each time the menu opens. Choose a person instead, and what you send flies from your character to theirs, and theirs reacts. Everybody in the party sees it.
- **Recent**: the ones you used last, in a row of their own.
- **Emojis**: faces, reactions and [props](#emojis-with-props), always in the same place. Press Right past the last one for the next group, choose a group in the row below, or turn the mouse wheel. The menu stays for a moment, so you can send more. On a keyboard, 1 to 8 send the most common ones.
- **Actions**, the last group: slap or hug someone, throw something, and the toy guns and the laser pointer. If nobody is chosen yet, VibeCast asks who it's for.
- **Fire**: your character pulls out a toy gun and has no control of it at all. Each press fires one shot, and each time something else goes wrong: the kick throws it back, swings its arm about, tears the gun out of its hands, lifts it off its chair or spins the gun around. The shot flies off anywhere and bounces off the edges of the screen, and the characters beside it duck. On a keyboard, press 9.
- **Aim and fire**: the gun in a crosshair at the bottom of the menu, on every page of it. It is also among the emojis of the party in the quick menu. A crosshair appears over the film, app or game. Move it with the arrow buttons, the left stick or the mouse, and fire with OK, A, the right trigger or a click. Each shot makes a hole in the picture for a second, at the same place for everybody in the party. Your character stays on the screen meanwhile, and its arm and gun follow the crosshair, for you and for the others. Press Back to stop, or click the right mouse button. Going to the home page stops it too. The film goes on meanwhile, and Play/Pause and the volume work as always. On a keyboard, press 0. The shots and the sounds of the emojis with props can be turned off with **Party > More > Display and sounds > Reaction sounds**, only on your own device. They are also silent while a film sends Dolby or DTS to a receiver undecoded.
- **Laser pointer**: the same crosshair, but your character holds a laser pointer. Hold OK, A, the right trigger, Enter or the mouse button to shine, and move meanwhile. Everybody in the party sees the beam at the same place in the picture, on any screen shape. It goes out when you let go. With a remote that doesn't say how long a button is held, each press shines for a moment. Press Back to stop.
- **Party**, at the bottom: opens the party in the quick menu. The Menu button of a remote and of a controller do the same.
- **Send a message**, at the bottom: a ready message such as **Pause please** or **Be right back**, or one of your own.
- **A message of your own**: start typing on a keyboard, or choose the text box under **Send a message** for the keyboard on the screen. Or hold the microphone button of a remote and speak: with the menu open, the message is sent when you let go. In the larger message window you can read it first.

#### Emojis with props

Your character does these for real, with sounds, and some of it flies through the air beside it for a moment:

| Emoji | What happens |
| --- | --- |
| 🍺 Beer | Drinks a glass of beer until it is empty, and burps |
| 🥫 Can | Opens a can of beer, drinks it, crushes it and throws it away |
| 🫗 Pour one out | Pours out a bottle with a hand on the heart |
| 🍾 Champagne | Shakes the bottle until the cork flies |
| ☕ Coffee | Takes a sip and spits it out |
| 💸 Cash | Throws dollar bills off a stack |
| 🍅 Tomato | Throws a tomato at the screen |
| 🥧 Pie | Pushes a cream pie into its own face |
| 🌹 Rose | Throws roses |
| 🎤 Microphone | Drops the microphone |
| 🎺 Trumpet | Plays four sad notes |
| 🥁 Drum | Plays the drums after a bad joke |
| 📣 Megaphone | Shouts through a megaphone |
| 🎸 Guitar | Plays a solo |
| 🎉 Party popper | Fires confetti |
| 🍕 Pizza | Eats a slice in three bites |
| 👑 Crown | Gets a crown and waves to the people |
| 🧨 Firecracker | Holds it for too long |
| 🧯 Fire extinguisher | Sprays a cloud of foam |

The new ones among them need version 0.1.171 of the server and of VibeCast.

Messages of the last three minutes stand above the menu, three at most. Older ones are under **Party > Messages**. The menu closes with Back, and by itself when you don't use it. Nothing is paused by it, and a game doesn't get the buttons you press there. If something can't be sent, VibeCast says so. A remote that can't hold a button has the emojis under **Party** in the quick menu.

**Click a character** to see what you can do with that person, such as sending a message or making them the host. Your own character opens the reactions instead. That also works beside a shared game. While a film shows its buttons, the characters stay where they are, a little darker, with the buttons in front of them. A click on a button is for the button. In apps that only have their own website's buttons, the characters turn see-through meanwhile.

#### Interact with someone and mute them

Click someone's character, or choose them under **Party > People**, for what you can do with them:

- **React**: opens the emoji menu with that person already chosen. Send them any emoji, or slap them, bonk them with a toy hammer, tickle, high-five or hug them, or blow them a kiss. Your character goes over to theirs and does it, and theirs reacts.
- In the same menu are things to throw: popcorn, a tomato, a cream pie, a snowball, a water balloon, a pillow, a rubber duck or a rose. It flies from your character to theirs. The menu stays open, so press again to throw more.
- **Mute** hides that person's messages, reactions, shots and interactions, just for you. They aren't told. You can still interact with them.
- **Mute for everyone** is there for the host. That person can't react, interact, fire or send messages to the party until the host turns it off, and leaving and coming back doesn't change that. They and the others get a notification, and a sign is beside their name.

On a phone, tap someone's face at the top of the page, and what you tap next is only for them. Everyone in the party sees interactions, and phones show them too. Emojis for one person need version 0.1.214 of the server and of VibeCast. What you used last is among your recent emojis, with a small picture of the person: press it to do it again. If that person has left the party, VibeCast asks who it is for.

### Hats and outfits

![Eight characters in costumes](pictures/outfits.webp)

Every character can wear a hat, an outfit and something on its face: a wizard's robe and beard, a tuxedo, a hungry shark, a birthday cake, a hot dog, a cardboard robot, or just a barrel. Choose them in your profile, or in a party without leaving the film: open the emoji menu and choose **Hats and outfits** at the bottom, or choose **Party > More > Profile > Hats and outfits** in the quick menu. Each one you press is put on at once, and everybody in the party sees your character change in a cloud of flying clothes. **Surprise me** puts together something at random, and **Remove all** brings back the hoodie.

They are saved with your profile on the server. People with an older version of VibeCast see your character without them.

### What to know

Each VibeCast plays with its own sign-in, so everybody needs an account for the service, or the title in the Plex library that they use. Live streams open for everybody, but can't be kept in step. Some services let an account play in one place at a time only, so two people who share one can't watch together there. A game that somebody shares has no small picture.

**The party waits for whoever is slow.** When a film still loads for somebody, or the logo of the service is longer there, it stands still for everybody, a note says who the party waits for, and it goes on for all at the same moment. Nobody is waited for longer than 25 seconds at once: after that the others go on, and that person catches up. Press play to go on sooner, if you may pause for everyone. This needs the newest version for everybody and on the server.

**The host's film is never moved to catch up with the others.** Whoever is a few seconds off in an app plays slightly faster or slower until they are in step again. Only when it is more does their film jump once. In Plex a film doesn't change its speed, because Dolby and DTS go to the receiver as they are: it waits for the others or jumps instead.

**Ads that only one of you gets** are waited for in Netflix, Hulu, Prime Video and YouTube, for up to 2½ minutes. HBO Max, Disney+ and Apple TV don't tell VibeCast yet when an ad plays, so whoever saw one catches up after it.

Messages between two people are kept on the server. Those of a party are gone when it ends.

## Play together

As the host of a party, just start a retro game. Everybody in the party then sees and hears it at home and can play along, on any console. Without a party, invite somebody first, under **Party** in the quick menu, on the home page or during the game: once they join, the game is on for them too. They need the app Retro games, but not the game.

- **The host's games**: while you are in somebody's party, Retro games shows what the host has, in the list and in the game room. When they open a game, you see in your game room how it goes into its console, and how it comes out again when they are done. The list goes straight into the game. **Show your own games**, in the menu of a game, brings yours back, and so does leaving the party. It needs version 1.26 of Retro games for the host and for you, and a server from version 0.1.104.
- **Asking for a game**: choose one of the host's games, and it goes into the queue of the party. It starts on the host's PC when its turn comes, or when the host opens it.
- **The party during a game** is in the quick menu, beside the game: press the logo button of a controller, Menu on a remote or Esc on a keyboard. While you are the host, **Game** is there too, with the players and their controllers, and how the game gets to the others.
- **For you alone**: **Stop for everyone**, under **Party > More**, lets the others go while you play on. **Play for everyone**, under **Party**, shares the game again.
- **Who is which player**: the party has one order, which everybody sees: **P1**, **P2** and so on, before the names under **People**. It stays the same from game to game, after films, and when somebody else becomes the host. Whoever joins is last. Whoever leaves and comes back has their old place again when the next game begins. Under **Party > Game**, the host gives anybody another place, or lets them only watch. When a console has fewer controllers, the first in the order play and the rest watch. On a console for one, the host plays. A second controller at the same PC has a place of its own.
- **Who presses what**: everybody's character sits small in the lower corners, beside the picture where it leaves room, with the controller of the console in its hands. It presses what they press, and the buttons light up. Whoever only looks on is there too, with popcorn. The console stands beside whoever's PC runs the game, with its cable in their controller where it had one, and is thrown over when somebody takes over, from version 1.77 of the app Retro games on. **People beside the game**, in the menu, turns this off for your own screen. It needs version 1.58 of the app Retro games for the characters, also where the game runs, and that a game opens for everybody by itself needs 1.24 there.
- **Leaving**: **Leave** is under **Party** in the quick menu. The one who runs the game can also choose **End for everyone** there.
- **Pausing**: opening the menu pauses the game for everybody. Those who joined can open theirs without stopping it.
- **Streamed or netplay**: the host chooses how a game gets to the others, under **Party > Game** while a game runs, or under **Party > More** at any other time. **Streamed** is how it starts: the picture and the sound come from the host's PC, and the others need nothing. With **Netplay** everybody's PC runs the game and only the buttons are sent. The picture is as sharp as at home, and your own buttons work at once, or nearly so when the way is long. Change it whenever you like, also in the middle of a game. It needs version 1.28 of the app Retro games.
- **What netplay needs**: the same version of Retro games on every PC. Whoever doesn't have the game gets the game itself, without doing anything: from the server if it is there, and otherwise from the host. They watch the stream until it has arrived, and then their PC takes over by itself. Their menu says how far it is. A cartridge is there soon, a disc of the PlayStation can take many minutes, above all from the host, whose upload is often slow. A copy from the host goes only to people in the party and is removed when the game or the party ends. If the server can't deliver a game, it comes from the host too. Whoever has a PC that is too slow gets the game streamed as before, and the menu says why. The later consoles, from the PlayStation 2 and the GameCube on, are always streamed. On the Genesis, the Nintendo 64 and the PlayStation your buttons take as long as the way to the host and back.
- **Take over**: in a streamed game, choose **Take over** in the menu when it is your turn. The game moves to your PC, so your buttons work without the delay of the connection, and the others get the picture and the sound from you. **Give back** returns it to the host, who can also take it back at any time, or turn off **Let players take over** under **Party > Game**. The game goes on while your PC gets ready. If you don't have it, a temporary copy comes first, and you see how long that takes. The copy is removed when the game or the party ends. Saves stay with the host. It works for the same consoles as netplay, and needs version 1.71 of the app Retro games on both PCs.
- **On the same network**: when two players are in the same house and the server is somewhere else, the game goes from one PC to the other directly, encrypted, as soon as that is faster. This needs no settings, and it goes over the server again by itself if the connection breaks off. **direct** beside a player's name under **Game** in the party's popup shows it. Both need version 1.64 of the app Retro games.
- **Saves with netplay**: everybody plays on with the host's game and saves. Your own saves of that game are left alone.
- **Buttons over the internet** take a moment longer than at home. The menu shows how long. A cable helps more than Wi-Fi, and so does a fast upload where the game runs.

## Run a server

[Set up a server](server-install.md) says how to put one on a Windows PC, a NAS or Linux. It updates itself to each new version of VibeCast while no party is on.

### Who may do what

Everybody has a role:

| Role | What they do |
| --- | --- |
| **Guest** | What the group **Guests** allows. At first: play the server's games with saves of their own, write messages, have friends, and join parties when invited |
| **Member** | What the group **Members** allows. At first also: start parties, bring guests to them, use shared saves and add games |
| **Admin** | Everything, and they manage members and guests and change the server's settings |
| **Owner** | Does everything, and is the only one who can make somebody an admin. Nothing can lock the owner out |

Whoever enters the setup code is the owner. Everybody who was on a server from before there were roles is a member.

### Groups and permissions

**Groups and permissions** in the server's settings has what guests and members can do, such as invite people, start parties, bring guests or share what they watch. With **Use this server** off, a group keeps its profiles and can do nothing else there.

**New group** makes one of your own, such as Family. Choose what it allows, and put people in it under **People**, or when you invite them. It adds to what their role allows and takes nothing away. Plugins can add permissions too, such as who can use the retro library.

### Manage the server

Admins find all of it under **Settings > VibeCast > Server**:

- **People**: choose somebody to change what they may do, to disconnect a VibeCast of theirs that is lost, or to remove them. It counts at once.
- **Pending invitations**: every code that nobody has used yet, to read it again or to take it back.
- **Server settings**: its name, [groups and permissions](#groups-and-permissions), and whether parties can have guests at all. The owner turns [remote access](server-install.md#reach-it-from-other-houses) on and off there.


### Invite from the server itself

Whoever runs the server can make an invitation there, without a VibeCast:

- Docker: `docker compose exec vibecast-server dotnet /server/app/VibeCast.Server.dll invite`
- Linux: `sudo vibecast-server invite`
- Windows, in a terminal opened as administrator: `& "C:\Program Files\VibeCast Server\VibeCast.Server.exe" invite`

It is for a new member. Put `guest` or `admin` behind it for another level, or `owner` to connect another VibeCast of the owner, such as when theirs is lost. On a server without an owner it shows the setup code.

## Is it safe?

Nobody gets in without a code, not even the first VibeCast on a new server. Unless you turn on remote access, the server only answers your home network and private networks such as Tailscale. With remote access, an invitation is too long to be guessed, and whoever tries wrong ones is turned away. The connection is encrypted, and each VibeCast remembers the certificate of its server, so it talks to no other. Codes are never sent over the network.
