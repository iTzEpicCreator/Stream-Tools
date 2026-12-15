# Stream-Tools

Streamer.bot actions and OBS / TikTok LIVE Studio overlays used on stream. Each folder has its own setup guide.

| Tool | What it does | Platforms | Guide |
| --- | --- | --- | --- |
| **Epic Aura** ([ViewerPointSystemWithGames](ViewerPointSystemWithGames)) | Points currency with giveaways, predictions, community goals and chat games. The viewer and mod pages are in the [epic-aura](https://github.com/iTzEpicCreator/epic-aura) repo. | Twitch, YouTube, Kick | [Setup](ViewerPointSystemWithGames/README.md) |
| **Song Request** ([songrequest](songrequest)) | YouTube song requests by command or channel points, with a queue, mod controls and a now-playing card. | Twitch, YouTube, Kick | [Setup](songrequest/README.md) |
| **Clip Shoutout** ([Shoutout](Shoutout)) | `!so` and raid shoutouts that play a random clip of the channel in OBS, with an overlay card. | Twitch clips, message on all three | [Setup](Shoutout/README.md) |
| **BRB Clip Reel** ([BRB](BRB)) | Plays your Twitch clips in shuffled order on your Be Right Back scene. | Twitch | [Setup](BRB/README.md) |
| **Chat Ticker** ([chat-ticker](chat-ticker)) | One scrolling line of chat from every platform, for OBS or TikTok LIVE Studio. | Twitch, YouTube, Kick, TikTok | [Setup](chat-ticker/README.md) |
| **Chat Dock** ([Chat](Chat)) | Puts any chat widget in an OBS dock. | Any | [Setup](Chat/README.md) |
| **Lights** ([Lights](Lights)) | Govee light redeems: change colour, Rave Time, and lights that react to your voice. | Twitch | [Setup](Lights/README.md) |
| **Epic Badge** ([EpicBadge](EpicBadge)) | Counts badge redeems per viewer and tracks who holds the Prestige Badge. | Twitch | [Setup](EpicBadge/README.md) |
| **Live Announcement** ([LiveAnnouncement](LiveAnnouncement)) | Posts "now live" with your title and game in each platform's chat when it goes live. | Twitch, YouTube, Kick | [Setup](LiveAnnouncement/README.md) |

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

### Chat length
YouTube live chat cuts messages at 200 characters. The scripts keep their own replies short; keep any message text you change under 200 characters too.
