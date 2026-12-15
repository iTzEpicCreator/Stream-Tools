# Stream-Tools

Streamer.bot actions and OBS / TikTok LIVE Studio overlays used on stream.

| Folder | What it is |
| --- | --- |
| [ViewerPointSystemWithGames](ViewerPointSystemWithGames) | **Epic Aura**: cross-platform points system with giveaways, predictions, goals and chat games (`EpicAura.cs`). Setup in its README. The viewer and mod pages are hosted in the [epic-aura](https://github.com/iTzEpicCreator/epic-aura) repo. |
| [songrequest](songrequest) | YouTube song requests: `SongRequest.cs` (Streamer.bot action: `!sr`, `!queue`, `!remove`, `!src`, mod controls) and `songrequest.html` (OBS browser source player). |
| [Shoutout](Shoutout) | `ClipShoutout.cs`: `!so` / raid shoutout that plays a random clip of the channel in OBS, with an overlay card. All settings are in `LoadConfig()`. |
| [chat-ticker](chat-ticker) | `chat-ticker.html` vertical chat overlay. `chat-ticker.bat` serves it at `http://127.0.0.1:8787/chat-ticker.html` for TikTok LIVE Studio (needs Python). |
| [Chat](Chat) | `chat-dock.html` chat dock. |
| [BRB](BRB) | `BrbClipReel.html`: OBS browser source for the BRB scene that plays your Twitch clips in shuffled order, with an overlay card. Needs no bot; setup in its README. `BrbClipPlayer.cs` is the older Streamer.bot version, started by an OBS scene-change trigger. |
| [Lights](Lights) | `ChangeLightColour.cs`: channel-point redeem that sets Govee lights to the colour a viewer types (a name like `red` or a hex code), then switches back after 30 seconds. Map redeem names to lights in `RedeemTargets`. Needs LAN Control turned on for each light in the Govee app. |
