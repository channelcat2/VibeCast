---
title: Assistant
description: Say what you're in the mood for, and Claude, ChatGPT, Gemini or Grok helps you find it.
---

Hold the microphone button of your remote and say "give me a christmas vibe" or "something funny under two hours". The assistant answers on the screen, over whatever is on, with things you can start: films and series, videos such as a fireplace, music, and your games.

## Setting it up

1. Turn on [voice search](remotes.md#voice-search), or write to the assistant instead.
2. Add **Assistant** under **Settings > Plugins**, and open it on the home page.
3. Choose who answers. Each needs an account of your own there.

| Who | With a subscription | With a key |
| --- | --- | --- |
| ChatGPT | Yes. Choose **ChatGPT with your plan**, then **Continue with ChatGPT**. | Paid by use, from [platform.openai.com](https://platform.openai.com) |
| Claude | Not directly, because Anthropic doesn't let a plan sign in to other apps. Max, Ultra and Team include [monthly credit](https://platform.claude.com/docs/en/about-claude/api-credits-for-subscribers) for a key. | Paid by use, from [platform.claude.com](https://platform.claude.com) |
| Gemini | Not directly. AI Pro and Ultra include monthly credit for a paid key. | From [aistudio.google.com](https://aistudio.google.com). A free key has a small limit and can't search the internet, and Google uses what is sent with it to improve its products. |
| Grok | Not yet | Paid by use, from [console.x.ai](https://console.x.ai) |

To add a key, choose **Get a key**. The page of the service opens on the PC, where you make a key and copy it. VibeCast takes it by itself as soon as it is copied. A key you copied before goes in with **Paste the key**. It is encrypted for your Windows account.

## Asking

- The assistant hears everything you ask, also when it is only a title such as "Inception": its matches show right away, while the assistant answers. Commands such as "open Netflix" and "pause" work at once without it, and in a text box your words are typed.
- It looks first in the app that is open. In YouTube, "5.1 test" brings up videos, in Plex your library comes first, and in Retro games your games. A film from your library or an app you name still wins, such as "Inception" or "cats on YouTube", and on the home page it looks everywhere. For Twitch and Instagram it opens their own search.
- Keep talking. It knows what you asked before, so "something shorter" is enough. For three hours after you close it, it still does, and it knows which of its suggestions you opened. **Start over** begins a new conversation.
- OK opens the page of a film or series, and starts a video or game. Play starts it right away. Hold OK to see what else you can do.
- For YouTube, say what kind of video you want: "the newest review of that phone", "a long video about black holes", "something live from space", "the most watched one", "in 4K". It reads who made each video, how many watched it, how old it is and the beginning of its description, and picks from those.
- When only one thing fits, such as "play that film with the volleyball", it says what it is and starts it. Back stops that. If you only ask which film something is while another one plays, it shows the card instead.
- **Stop**, or Back, ends an answer at any time. A film that was paused to listen goes on.
- **Read answers aloud** uses a natural voice that is made on your PC. It needs one download of 350 MB, which starts by itself, and until then answers are only shown as text. Turn it off, or choose another voice, volume and speed, in its settings.

### About what you're watching

Ask while something plays: "who is that?", "what did they just say?", "what happened so far?" or "where do I know this actor from?". The film waits, and the answer appears below the picture. It tells nothing that comes later in the story, unless you ask for it.

- It needs **What's on the screen**. If that is off, the first question offers to turn it on.
- It gets words and never a picture, so "who is that?" is worked out from who speaks and who plays in it.
- What was said comes from the subtitles. In Plex it can read text subtitles of the film even while they are off, but not subtitles that are pictures, as on many discs. On YouTube it can read the subtitles of the video. In Crunchyroll it is all there while subtitles are on. Elsewhere it knows the lines that were on the screen while subtitles were on, so turn them on first.

### Scenes and quality

- **Skip to a scene:** "skip to the part where they find the boat", or "show me when he says that". The answer appears for a moment, and then it plays from there. "Take me back to where I was" returns.
- **Go to a part of something that isn't open yet:** "show me the part of that talk about Shakespeare". A film in your Plex starts right there. A web video stays hidden until it is at that part, except while an ad plays. For an episode in your Plex, you can name the season and number. A film on a streaming service opens its page first: choose the service, and once the film plays, it goes there, if VibeCast can read all of its subtitles or the time is known.
- **Check the quality:** "is this in 4K?" or "make it better quality". On YouTube and Twitch it can choose a higher quality for this video. A film from Plex always plays as the original file, and services such as Netflix choose by themselves, so there it tells you what you are getting and why.
- It can also change the subtitles, sound track and speed of what is on, where the player offers that.

It finds scenes by their subtitles and chapters. Without either it can only guess, and says so. In a party, only the host can skip, unless everybody may.

### Upgrades and downloads

With the [Reelhound plugin](https://github.com/channelcat2/VibeCast-plugin-reelhound) connected, ask for better copies of what is in your Plex, or for something new: "upgrade all the Clint Eastwood movies to 4K", "download the new Dune", "get the missing episodes".

- It looks up every film that fits and shows those that can be had, with the quality and size of the copy you have now.
- OK on a cover leaves it out. The button, or saying "yes", starts the rest. Nothing starts before that.
- For upgrades it says that each old copy is deleted once its new one is in place. Radarr does this for upgrades within one Radarr. If 4K has a Radarr of its own, that one needs a script that removes the film from the other, or both copies stay.
- The covers then show how far each download is. Ask "how are my downloads" to see them again later.
- How large the new copies are is only known once they are found. A film in 4K often takes 20 to 80 GB.

### Quicker answers

**Speed** in the assistant's settings has three steps. **Fast** answers soonest, **Smart** thinks longer and finds better things, and **Balanced** is in between. It picks the model and how long it thinks. Under **Model** you see which one that is, and can choose another one yourself.

With ChatGPT, **Fast mode** also gets answers sooner, for more of your plan or credit per question. It is off until you turn it on.

If it answers too often, set **When it answers** to **Wishes and questions**, which makes a title a plain search again, or to **When called by name**. Then it only listens to "Claude, ..." or "ask Gemini for ...".

## What is sent

Your words as text, the time, the name of the app that is open, and the titles that VibeCast finds for them, with their descriptions and whether they are in your library. They go only to the service you chose. The rest is up to you, for each profile:

- **What I watched and played** is off. When it is on, titles from your history go along when a question needs them: what you watched in Plex, Netflix, Crunchyroll and other apps, and the games you played, with when that was. Netflix and Crunchyroll tell VibeCast their history when you open them, and it is kept on your PC
- **What's on the screen** is off. When it is on and you ask about what is on, its title goes along, with its description, cast and what was said so far. After that, the title and how far you are go along with your next questions. When you ask for a scene or the quality, all of the subtitles, the chapters or the details of the player go along too. Never a picture or its sound.
- **Send my voice as a recording** is off. When it is on, the service hears what you said to the assistant instead of reading it, which helps with names and accents. Commands stay on your PC. Gemini takes recordings, and so does ChatGPT with a key and the model GPT-6.3 Astra. ChatGPT with your plan, Claude and Grok don't. With a free Gemini key, Google may use the recording to improve its products.
- **Search the internet** is on. The service then looks up what is new.

What was said earlier in the conversation, and which suggestions you opened, go along until you start over. Suggestions are sorted for your taste on your PC, without sending your history. The assistant can look things up, show them, open them and add them to the queue of a party, and use the player of what is on. It can get downloads ready, but only you can start them. When you ask about your library, the titles that fit go along with their quality and size. It can't buy or delete anything, change other settings or write to anybody.
