# Stream-Tools

Streamer.bot actions and OBS / TikTok LIVE Studio overlays used on stream.

| Folder | What it is |
| --- | --- |
| [ViewerPointSystemWithGames](ViewerPointSystemWithGames) | **Epic Aura**: cross-platform points system with giveaways, predictions, goals and chat games (`EpicAura.cs`). Setup in its README. The viewer and mod pages are hosted in the [epic-aura](https://github.com/iTzEpicCreator/epic-aura) repo. |
| [songrequest](songrequest) | YouTube song requests: `SongRequest.cs` (Streamer.bot action: `!sr`, `!queue`, `!remove`, `!src`, mod controls) and `songrequest.html` (OBS browser source player). |
| [Shoutout](Shoutout) | `ClipShoutout.cs`: `!so` / raid shoutout that plays a random clip of the channel in OBS, with an overlay card. All settings are in `LoadConfig()`. |
| [chat-ticker](chat-ticker) | `chat-ticker.html` vertical chat overlay. `chat-ticker.bat` serves it at `http://127.0.0.1:8787/chat-ticker.html` for TikTok LIVE Studio (needs Python). |
| [Chat](Chat) | `chat-dock.html` chat dock. |
