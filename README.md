# Stream-Tools

Streamer.bot actions and OBS / TikTok LIVE Studio overlays used on stream.

| Folder | What it is |
| --- | --- |
| [ViewerPointSystemWithGames](ViewerPointSystemWithGames) | **Epic Aura**: cross-platform points system with giveaways, predictions, goals and chat games (`EpicAura.cs`). Setup in its README. The viewer and mod pages are hosted in the [epic-aura](https://github.com/iTzEpicCreator/epic-aura) repo. |
| [songrequest](songrequest) | YouTube song requests: `SongRequest.cs` (Streamer.bot action: `!sr`, `!queue`, `!remove`, `!src`, and mod-only `!skip`, `!next`, `!previous`, `!restart`, `!pause`, `!resume`, `!clearsongs`) and `songrequest.html` (OBS browser source player). |
| [Shoutout](Shoutout) | `ClipShoutout.cs`: `!so` / raid shoutout that plays a random clip of the channel in OBS, with an overlay card. All settings are in `LoadConfig()`. |
| [chat-ticker](chat-ticker) | `chat-ticker.html` vertical chat overlay. `chat-ticker.bat` serves it at `http://127.0.0.1:8787/chat-ticker.html` for TikTok LIVE Studio (needs Python). |
| [Chat](Chat) | `chat-dock.html` chat dock. |
| [BRB](BRB) | `BrbClipReel.html`: OBS browser source for the BRB scene that plays your Twitch clips in shuffled order, with an overlay card. Needs no bot; setup in its README. `BrbClipPlayer.cs` is the older Streamer.bot version, started by an OBS scene-change trigger. |
| [Lights](Lights) | Govee light redeems. All use LAN Control (turn it on for each light in the Govee app); put your lights' IPs and device IDs where the placeholders are. `ChangeLightColour.cs` and `RaveTime.cs` also read your Govee API key from a Streamer.bot global variable called `goveeApiKey` (Variables tab), so the key never goes in the code.<br>• `ChangeLightColour.cs`: sets the lights to the colour a viewer types (names like `light blue`, `dark red`, or a hex code). `revertAfterSeconds` sets how long it lasts; `-1` keeps it permanently.<br>• `RaveTime.cs`: runs a party scene on each light, then restores what they were before. `revertAfterSeconds` sets the length (31 for 30 seconds, 60 for 1 minute).<br>• `DemonVoiceLights.cs`: turns the lights green and pulses them with your mic while you talk, for `DurationSeconds`, then restores them. |
| [EpicBadge](EpicBadge) | `EpicBadge.cs`: counts Epic Badge and Epic Prestige Badge redeems per viewer, tracks the prestige holder and streaks; `!badges` shows a viewer's stats. |
| [LiveAnnouncement](LiveAnnouncement) | `LiveAnnouncement.cs`: posts "now live" with your title and game in the chat of each platform that goes live (Twitch, Kick, YouTube). Triggers are listed at the top of the file. |
