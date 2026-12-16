# Song Request

**What it is:** song requests let viewers pick the music. They paste a YouTube link in chat and it joins a queue. Most streamers get this from a chat bot's media request feature (StreamElements, Nightbot and similar), which only covers the platforms that bot supports, with the player on the bot's website.

**What this version adds:** it runs through Streamer.bot, so one queue takes requests from Twitch, YouTube and Kick at once, with channel points on Twitch and automatic refunds for refused requests. The player is your own page, and mods run it from chat.

Viewers request YouTube songs from chat or with channel points. Songs play one after another, a now-playing card shows the song and who asked for it, and mods control playback from chat.

**Platforms:** Twitch, YouTube and Kick. On Twitch, `!sr` is for subs, VIPs and mods; everyone else uses the channel points reward. On YouTube and Kick (no channel points), everyone can use `!sr`.

## How it fits together
- `SongRequest.cs` (Streamer.bot action) checks each request: a real YouTube link, not too long. It then sends the song to the player page.
- `songrequest.html` (player page) runs in a normal web browser, plays the audio and shows the card. It tells Streamer.bot what's queued, so `!queue` and `!remove` can answer.
- OBS captures the card (Window Capture) and the sound (Application Audio Capture) from that browser window.

The page does nothing if you load it as an OBS browser source. That's on purpose, so a song never plays twice. Running it in a real browser also means YouTube's player is more reliable and you can sign in to your YouTube account (see [Adverts](#adverts)).

## What you need
- Streamer.bot with your platforms connected and the WebSocket server on, port `8090` ([Before you start](../README.md#before-you-start)).
- A web browser: Chrome, Edge, Firefox or any other modern one.
- Recommended: YouTube Premium, so requested songs play without adverts ([Adverts](#adverts)).
- A free GitHub account, to host your own copy of the player page. YouTube won't play the page opened straight from a file on your PC (error 153), so it needs a web address.

## Install

### 1. Streamer.bot: the action
1. Add an action called exactly `Song Request` and paste in `SongRequest.cs` ([how](../README.md#add-a-c-action)). The player page sends queue updates to an action with this name.
2. Add the commands as **Command Triggered** triggers on this action ([how](../README.md#add-a-command)):

| Command(s) | Permitted | Notes |
| --- | --- | --- |
| `!sr` | Everyone | The script itself limits Twitch to subs, VIPs and mods |
| `!queue`, `!remove`, `!src` | Everyone | One command with three lines is fine |
| `!skip`, `!next`, `!previous`, `!restart`, `!pause`, `!resume`, `!clearsongs` | Moderators | The script double-checks they're a mod |

3. Twitch channel points (optional): create a reward called `Song Request` in Streamer.bot with **User Input Required** ticked, and add it as a **Reward Redemption** trigger ([how](../README.md#add-a-channel-point-reward-twitch)). Refused requests (bad link, too long) are refunded automatically.

### 2. Host your own player page
1. Sign in to GitHub and click **Fork** on this repo, to get your own copy.
2. In your fork: **Settings > Pages**. Under **Build and deployment**, set **Source** to **Deploy from a branch**, branch `main`, folder `/ (root)`, and **Save**.
3. After a minute or two your page is at `https://<your-github-name>.github.io/Stream-Tools/songrequest/songrequest.html`.

Any other web host works too; upload `songrequest.html` and use its address. To change colours, sizes or other settings, see [Make it your own](#make-it-your-own).

### 3. Open it in your browser
1. Open your page's address with `?bg=00ff00` on the end. Keep the tab open while you're live.
2. Let it play sound: browsers block sound until you allow it. In the site settings for your page (the icon left of the address), allow **autoplay** / **sound**.
3. Check the connection once by adding `&debug=1` to the address: it should say **Connected to Streamer.bot**. Remove it again before going live.

### 4. OBS: capture it
1. Add a **Window Capture** of the browser window for the card, and a **Chroma Key** filter (green) to remove the `?bg=00ff00` background.
2. Add an **Application Audio Capture** of the browser for the sound.

### 5. Test
Type `!sr https://www.youtube.com/watch?v=...` in chat. The song should start and the card should appear. `!queue` should list it.

## Adverts
Songs play through YouTube's own player, so YouTube can show adverts before or during a song, live on your stream.

**The recommended way to avoid them is YouTube Premium.** Sign in to your YouTube account in the browser you run the player in, and songs play without adverts.

Some people use ad-blocking browser extensions instead. Blocking adverts isn't illegal, but it goes against YouTube's Terms of Service and is frowned upon, since adverts are how creators and YouTube get paid. We don't recommend it: Premium is the fair way, and it pays the artists whose music you're playing.

## Commands

| Command | Who | What it does |
| --- | --- | --- |
| `!sr <YouTube link>` | See Platforms above | Requests a song (watch, youtu.be, shorts and music.youtube.com links all work) |
| `!queue` | Everyone | What's playing and up next |
| `!remove <number>` | Everyone | Removes your own request (number from `!queue`). Mods can remove any. |
| `!src` | Everyone | Explains how song requests work, worded for the platform it was asked on |
| `!skip` / `!next` | Mods | Next song |
| `!previous` | Mods | Plays the last song again |
| `!restart` | Mods | Current song from the start |
| `!pause` / `!resume` | Mods | Pause and carry on |
| `!clearsongs` | Mods | Empties the queue |

## Settings

**`SongRequest.cs`** (top of the file):

| Setting | Default | What it does |
| --- | --- | --- |
| `RestrictSrToModsVips` | `true` | Twitch `!sr` only for subs, VIPs and mods. `false` = everyone. |
| `OpenPlatforms` | `youtube`, `kick` | Platforms where everyone can use `!sr` |
| `RewardName` | `Song Request` | Reward name used in chat replies |
| `MaxDurationSec` | `300` | Longest song allowed, in seconds. 0 = no limit. |
| `BroadcasterBypassesLimit` | `true` | Your own requests skip the length limit |
| `QueueListMax`, `TitleMaxLength` | `4`, `28` | Keeps `!queue` replies under YouTube's 200 characters |
| Command names | `!sr`, `!skip`, ... | Rename any command here, and in the Commands tab to match |

Change these in Streamer.bot ([how to edit](../README.md#make-it-your-own)).

## Make it your own
The player page is yours to restyle: colours, sizes, position and font are all at the top of `songrequest.html`.

### How to edit it
1. In your fork on GitHub, open `songrequest/songrequest.html` and click the pencil (**Edit this file**).
2. Make your changes, then **Commit changes**.
3. GitHub Pages updates in a minute or two. Refresh the player tab in your browser to load the new version.

Test changes with `?video=1&debug=1` on the address before going live. If something breaks, the file's **History** on GitHub lets you go back to an earlier version.

### Colours
In the `:root` block at the top of the `<style>` section. Use any hex colour, e.g. your BRB or shoutout colours.

| Setting | Default | What it colours |
| --- | --- | --- |
| `--g1`, `--g2`, `--g3` | `#7B2FF7`, `#F107A3`, `#00D4FF` | The moving gradient: the card's border and the progress bar |
| `--panel` | `#15102B` | Inside of the card |
| `--text` | `#FFFFFF` | Song title |
| `--muted` | `#C9C1E8` | The line under the title (requested by, songs up next, paused) |
| `--track` | `#2C2450` | Empty part of the progress bar |

### Sizes and position
| Setting | Where | Default | What it does |
| --- | --- | --- | --- |
| `--border` | `:root` | `4px` | Gradient border thickness |
| `--radius` | `:root` | `14px` | How rounded the card's corners are |
| `width` | `#card` | `480px` | Card width. Long titles are cut off with … |
| `left`, `bottom` | `#card` | `24px`, `24px` | Where the card sits. Use `right` / `top` instead to move it to another corner. |
| `font-size` | `#title`, `#meta` | `22px`, `16px` | Title and "requested by" text size |
| `width`, `height` | `#thumb` | `96px`, `54px` | Song thumbnail size |
| `height` | `#bar` | `5px` | Progress bar thickness |
| `animation: flow 6s` | `#card`, `#fill` | `6s` | Gradient speed. Lower = faster. |

### Font
The card uses Rajdhani from Google Fonts. To change it, replace `Rajdhani` in the Google Fonts `<link>` near the top and in `font-family` on `html, body`.

### Behaviour
In `CONFIG`, at the start of the `<script>` section:

| Setting | Default | What it does |
| --- | --- | --- |
| `volume` | `40` | 0 to 100 |
| `maxDurationSec` | `600` | Backup length limit; the real limit is `MaxDurationSec` in `SongRequest.cs` |
| `wsUrl` | `ws://127.0.0.1:8090/` | Streamer.bot WebSocket server. Change it if you use another port. |
| `actionName` | `Song Request` | Must match your Streamer.bot action's name |
| `showVideo` | `false` | `true` shows the YouTube video instead of hiding it |

### Address options
No editing needed: add these to the page address, combined with `&`.

| Option | What it does |
| --- | --- |
| `?bg=00ff00` | Solid background colour for chroma key (hex, no `#`) |
| `?debug=1` | Shows connection and error messages. Leave off on stream. |
| `?video=1` | Shows the YouTube player, for testing |

## Troubleshooting
- **Nothing plays:** open the page with `?debug=1`. "Not connected" means the WebSocket server is off or on another port. Error 153 means the page was opened as a file; use your hosted address (step 2).
- **"Embedding blocked" (error 101/150):** the uploader doesn't allow the song to play outside YouTube. It's skipped automatically; try another upload.
- **`!queue` says empty while a song plays:** the action isn't called exactly `Song Request`, or the page isn't connected.
- **Refunds don't happen:** the reward was made on Twitch's site. Recreate it in Streamer.bot.
- **The queue survives a page refresh** (saved in the browser). Use `!clearsongs` to start fresh.

## Your responsibility
These tools are shared as they are, free, with no warranty. How you set up and run them is up to you, and so is following the rules that apply: YouTube's Terms of Service, the rules of the platforms you stream on, and music copyright (many songs can get a stream muted or a VOD taken down). We take no responsibility for how anyone chooses to deploy or use them.
