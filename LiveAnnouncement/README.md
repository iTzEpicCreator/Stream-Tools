# Live Announcement

**What it is:** a live announcement is a "we're live" message posted in chat the moment the stream starts, so people already in chat, and anyone scrolling back, know what's on. Most chat bots offer one, usually for a single platform.

**What this version adds:** one action covers Twitch, YouTube and Kick. Each chat gets its own message with your title and game, cut to fit that platform's length limit, and it won't post twice if your stream drops and reconnects.

When you go live, posts a message in that platform's chat with your title and game, e.g. "iTzTerryEpic is now live! Streaming Apex Legends: Ranked grind". It replaces the StreamElements Live Announcement module.

**Platforms:** Twitch, Kick and YouTube. Each platform gets the message in its own chat, when that platform goes live. On YouTube, horizontal and vertical broadcasts each get their own post.

## What you need
- Streamer.bot with your platforms connected ([Before you start](../README.md#before-you-start)).
- `LiveAnnouncement.cs` from this folder.

## Install
1. Add an action and paste in `LiveAnnouncement.cs` ([how](../README.md#add-a-c-action)).
2. Add all three triggers to this same action (right-click **Triggers**):
   - **Twitch > Channel > Stream Online**
   - **Kick > Channel > Stream Online**
   - **YouTube > Broadcast > Broadcast Started**
3. Set `DisplayName` to your channel name.
4. Test: go live (or use a test stream) and watch each chat.

## Make it your own
At the top of the file, under `CONFIG` ([how to edit](../README.md#make-it-your-own)):

| Setting | Default | What it does |
| --- | --- | --- |
| `MessageTemplate` | `{user} is now live! Streaming {game}: {title}` | The message. `{user}`, `{game}`, `{title}` and `{platform}` are filled in. |
| `DisplayName` | | Your name, used for `{user}` |
| `FallbackGame`, `FallbackTitle` | `something Epic`, `Come hang out!` | Used when a platform gives no game or title |
| `UseBot`, `FallbackToBroadcaster` | `true`, `true` | Post from the bot account where it's connected, otherwise from you |
| `CooldownMinutes` | `30` | Stops a second post if your stream drops and reconnects. 0 = always post. |
| `TwitchMaxLength`, `KickMaxLength`, `YouTubeMaxLength` | 500, 500, 200 | Longer messages are shortened to fit each chat |

**Branding:** `DisplayName` is set to iTzTerryEpic; change it to your channel name. Change `FallbackGame` too if "something Epic" doesn't suit your channel.

**Where the title and game come from:** Kick gives both. Twitch gives the game, and the title comes from your Twitch channel info. YouTube gives the title, and the game comes from your Twitch category.

## Troubleshooting
- **No post:** the Streamer.bot log shows lines starting `[LiveAnnouncement]`. "skipped (already posted...)" means the cooldown stopped a repeat.
- **Wrong game on YouTube:** it uses your Twitch category; update it on Twitch before going live.
