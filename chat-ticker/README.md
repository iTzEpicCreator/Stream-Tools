# Chat Ticker

**What it is:** most streamers show chat on screen with a chat box overlay, a column of messages in a corner. On a vertical stream (TikTok, YouTube Shorts) that box covers a big part of a narrow screen.

**What this version adds:** chat becomes one line that scrolls across like a news ticker, with every platform you stream to mixed in, TikTok included.

A single line of chat that scrolls across the screen, with messages from Twitch, YouTube, Kick and TikTok mixed together. Each message gets a small platform tag. Made for vertical streams, where a full chat box takes up too much room. It works as an OBS browser source or in TikTok LIVE Studio.

**Platforms:** Twitch, YouTube and Kick come through Streamer.bot. TikTok comes from the TikFinity desktop app (optional).

## What you need
- Streamer.bot with your platforms connected and the WebSocket server on, port `8090` ([Before you start](../README.md#before-you-start)).
- For TikTok chat: [TikFinity](https://tikfinity.zerody.one/) desktop app, open and connected to your TikTok LIVE.
- For TikTok LIVE Studio only: Python ([python.org](https://www.python.org/downloads/), tick **Add python.exe to PATH**).

## Install

### OBS
1. Add a **Browser** source, tick **Local file**, and browse to `chat-ticker.html`.
2. Set the width to your canvas width (e.g. 1080 on a vertical canvas) and the height to about 80.
3. To change settings without editing the file, untick **Local file** and use a URL instead: `file:///C:/path/to/chat-ticker.html?speed=160&size=36`.

### TikTok LIVE Studio
TikTok LIVE Studio only accepts web links, not files, so `chat-ticker.bat` serves the page on your PC.
1. Keep `chat-ticker.bat` in the same folder as `chat-ticker.html` and double-click it. Leave the window open while you're live.
2. In TikTok LIVE Studio: **Add source > Link**, paste `http://127.0.0.1:8787/chat-ticker.html` (add settings on the end, e.g. `?size=40`).
3. Close the window when you're done.

### Test
Add `?test=1` to the address to see sample messages scroll without live chat. For the first 20 seconds the page also shows a status box if it can't reach Streamer.bot or TikFinity.

## Make it your own
Colours, size, speed and filters are in the `SETTINGS` block at the top of the `<script>` section ([how to edit](../README.md#make-it-your-own)). Most can also go in the address instead (`?speed=160&size=36`), with no editing.

| Setting | Address option | Default | What it does |
| --- | --- | --- | --- |
| `host`, `port` | `?host=`, `?port=` | `127.0.0.1`, `8090` | Streamer.bot WebSocket server |
| `platforms` | `?platforms=Twitch,Kick` | Twitch, YouTube, Kick | Which Streamer.bot platforms to show |
| `tiktok` | `?tiktok=0` | on | TikTok chat through TikFinity (port `21213`) |
| `speed` | `?speed=` | `140` | Pixels per second. It speeds up a little when messages are waiting. |
| `gap` | `?gap=` | `90` | Space between messages, px |
| `fontSize` | `?size=` | `34` | Text size, px |
| `textColour`, `accentColour` | | white, purple | Message text and the diamond before each message |
| `showPlatformTag` | `?tags=0` | on | The Twitch / YouTube / Kick / TikTok pill |
| `background` | `?bg=0B0B0FCC` | transparent | Background strip colour (hex, no `#`) |
| `maxLength` | `?max=` | `300` | Long messages are cut off with … |
| `hideCommands` | `?commands=1` | hidden | Messages starting with `!` |
| `ignoreUsers` | `?ignore=name1,name2` | common bots | Names to hide. Add your own bots to the list in the file; the address option replaces the whole list. |
| `hideNamesEndingInBot` | `?botnames=0` | off | Also hide any name ending in "bot" |
| `idleText`, `idleAfter` | `?idle=`, `?idleafter=` | none, `60` | A message to scroll after this many seconds of quiet |
| `testMode` | `?test=1` | off | Sample messages |

**Branding:** the `ignoreUsers` list includes iTzTerryEpic's own bot accounts (`ITZTE_BOT`, `iTzTerryEpicVods`); swap them for yours. The sample messages in test mode also use iTzTerryEpic's name. They only show with `?test=1`, so leave them or reword them.

## Troubleshooting
- **Nothing scrolls:** add `?test=1`. If samples scroll, the page works and the problem is the connection. Check the Streamer.bot WebSocket server is running on port 8090.
- **No TikTok messages:** TikFinity must be open and connected to your live.
- **The .bat says Python wasn't found:** install Python with **Add python.exe to PATH** ticked, then run it again.
- **Bot messages showing:** add the bot's name to `ignoreUsers`.
