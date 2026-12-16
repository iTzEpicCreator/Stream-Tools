# Changelog

Every change to Stream-Tools, newest first. When a change touches a Streamer.bot action (a `.cs` file), paste the new version into your action and compile to get it. Changes to `songrequest/songrequest.html` go live on the hosted player page as soon as they're pushed.

## 2026-12-16

### Added
- This changelog.
- Branding settings, so the tools are easy to make your own:
  - Epic Aura: `StreamerName` and `CommunityName` alongside `CurrencyName`. The welcome and `!epicaura` lines fill in `{currency}`, `{streamer}` and `{community}`, and the `!auraexport` leaderboard's column header uses `CurrencyName`.
  - Epic Badge: `BadgeName`, `PrestigeName` and `PrestigeShortName`, used in every chat message. The reward names default to these.
  - With the default settings every message reads the same as before. Re-paste `EpicAura.cs` and `EpicBadge.cs` to get it.

### Changed
- Every guide now opens with what the tool is, how streamers usually do it, and what this version adds.
- The guides say what's iTzTerryEpic's branding and which settings change it (main README, Epic Aura, Epic Badge, Live Announcement, BRB Clip Reel, Chat Ticker).
- The tool table in the main README says what each tool is and what it adds.

## 2026-12-15

### Added
- Clip Shoutout (`Shoutout/ClipShoutout.cs`): `!so` and raid shoutouts that play a random clip in OBS with a name card.
- Song Request action (`songrequest/SongRequest.cs`), to go with the player page.
- `chat-ticker/chat-ticker.bat`, which serves the Chat Ticker page so TikTok LIVE Studio can load it.
- BRB Clip Reel (`BRB/BrbClipReel.html`), plus a Streamer.bot version (`BRB/BrbClipPlayer.cs`).
- Govee light redeems: Change Light Colour, Rave Time and Demon Voice Lights.
- Epic Badge and Live Announcement actions.
- A setup guide for every tool, and a shared **Before you start** section in the main README.
- A **Make it your own** section in every guide, with a shared how-to for editing settings.

### Changed
- Epic Aura, Clip Shoutout, Song Request and Change Light Colour updated to the versions running in Streamer.bot.
- Song Request guide: how to host your own copy of the player page, which browsers work, adverts and YouTube Premium, and a section on your responsibility when running it.
