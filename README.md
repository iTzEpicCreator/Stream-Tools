# Stream-Tools

Streamer.bot actions and OBS / TikTok LIVE Studio overlays used on stream. Each folder has its own setup guide. See [CHANGELOG.md](CHANGELOG.md) for what's changed.

| Tool | What it does | Platforms | Guide |
| --- | --- | --- | --- |
| **Epic Aura** ([ViewerPointSystemWithGames](ViewerPointSystemWithGames)) | A loyalty points currency viewers earn by watching, shared across Twitch, YouTube and Kick (a platform's built-in points only work on that platform). Spend it on giveaways, predictions, community goals and chat games. The viewer and mod pages are in the [epic-aura](https://github.com/iTzEpicCreator/epic-aura) repo. | Twitch, YouTube, Kick | [Setup](ViewerPointSystemWithGames/README.md) |
| **Song Request** ([songrequest](songrequest)) | Viewers request YouTube songs by command or channel points, from all three platforms into one queue, instead of a chat bot's media request. Your own player page, a now-playing card and mod controls. | Twitch, YouTube, Kick | [Setup](songrequest/README.md) |
| **Clip Shoutout** ([Shoutout](Shoutout)) | `!so` and raid shoutouts that go beyond a chat message: Twitch's native shoutout, plus a random clip of their channel playing in OBS with a name card. | Twitch clips, message on all three | [Setup](Shoutout/README.md) |
| **BRB Clip Reel** ([BRB](BRB)) | Your Be Right Back scene plays your own Twitch clips, shuffled, instead of a still image or loop. | Twitch | [Setup](BRB/README.md) |
| **Chat Ticker** ([chat-ticker](chat-ticker)) | Chat from every platform as one scrolling line instead of a chat box, made for vertical streams. Works in OBS or TikTok LIVE Studio. | Twitch, YouTube, Kick, TikTok | [Setup](chat-ticker/README.md) |
| **Chat Dock** ([Chat](Chat)) | Read chat in a dock inside OBS instead of pop-out browser windows. Works with any chat widget. | Any | [Setup](Chat/README.md) |
| **Lights** ([Lights](Lights)) | Light redeems for Govee lights: viewers change the colour, start Rave Time, or make the lights pulse with your voice. Talks to the lights directly and puts them back afterwards. | Twitch | [Setup](Lights/README.md) |
| **Epic Badge** ([EpicBadge](EpicBadge)) | A check-in redeem that keeps count: each viewer's total and the channel's, celebrated in chat, plus a Prestige Badge only one viewer can hold at a time. | Twitch | [Setup](EpicBadge/README.md) |
| **Live Announcement** ([LiveAnnouncement](LiveAnnouncement)) | A "now live" message with your title and game in each platform's chat, from one action, with no repeat if your stream reconnects. | Twitch, YouTube, Kick | [Setup](LiveAnnouncement/README.md) |

## Before you start

The guides assume Streamer.bot 1.0.x and OBS 28 or newer. Do these once; every guide links back here.

### Connect your accounts
In Streamer.bot, open **Platforms** and connect each platform you stream to (Twitch, YouTube, Kick). On Twitch, connect your broadcaster account. A bot account is optional; scripts that can post as the bot fall back to the broadcaster.

### Turn on the WebSocket server
Needed by Song Request, Chat Ticker and anything with a browser page.
1. **Servers/Clients** tab, **WebSocket Server**.
2. Address `127.0.0.1`, port `8090`, tick **Auto Start**, click **Start Server**.

### Connect OBS
Needed by Clip Shoutout, the Streamer.bot BRB player and the optional Rave Time effect.
1. In OBS: **Tools > WebSocket Server Settings**, tick **Enable WebSocket server**, note the port and password.
2. In Streamer.bot: **Stream Apps > OBS Studio**, right-click **Add**, enter the same port and password, tick **Auto Connect**, then connect.

### Add a C# action
Every `.cs` file here is one action.
1. **Actions** tab, right-click the action list, **Add**, give it a name.
2. In **Sub-Actions**, right-click, **Core > C# > Execute C# Code**.
3. Delete the template code, paste in the whole `.cs` file, click **Compile**. The log at the bottom should say it compiled. Then **Save and Compile**.
4. Settings are at the top of each file (or in `LoadConfig()`). After changing one, compile again.

### Add a command
1. **Commands** tab, right-click, **Add**. Type the command (for several, one per line), pick who can use it, tick **Enabled**.
2. Open your action, right-click **Triggers**, **Core > Commands > Command Triggered**, and pick the command.

### Add a channel point reward (Twitch)
1. **Platforms > Twitch > Channel Point Rewards**, right-click, **Add**. Create the reward here rather than on Twitch's site: Twitch only lets the app that made a reward refund or complete its redemptions.
2. Tick **User Input Required** if the guide says the reward needs text.
3. Open your action, right-click **Triggers**, **Twitch > Channel Reward > Reward Redemption**, and pick the reward.

### Make it your own
Every tool has its settings grouped together, so you can change colours, sizes, messages and timings without touching the rest of the code. Each guide's **Make it your own** section lists them.

**In a `.cs` action (Streamer.bot):**
1. Open the action and double-click the **Execute C# Code** sub-action.
2. Change only the values: the text inside `"quotes"`, numbers, and `true` / `false`. Keep the quotes, commas and `;` as they are.
3. Click **Compile**. If the log shows an error, a quote or `;` was probably removed; undo and try again.
4. Keep a copy of your edited file. Pasting in a newer version from here replaces your changes, so note what you changed first.

**In an `.html` page (OBS browser source):**
1. Open the file in a text editor (Notepad, or VS Code), change the values in its settings block and save.
2. In OBS, open the browser source's properties and click **Refresh cache of current page**.
3. Many pages also take settings in the address (e.g. `?size=40`), which needs no editing at all.

Colours are hex codes like `#9146FF`. Search "colour picker" in your browser to find the code for any colour.

**Branding:** these tools were made for iTzTerryEpic's stream, so names like Epic Aura, Epic Badge and "Epicness fam" are that channel's branding. If you use them on your own channel, swap in your own names and wording. Where a tool has branding, the names are grouped together at the top of the file, and that tool's guide says which settings to change.

### Chat length
YouTube live chat cuts messages at 200 characters. The scripts keep their own replies short; keep any message text you change under 200 characters too.
