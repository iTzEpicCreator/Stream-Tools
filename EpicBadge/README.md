# Epic Badge

**What it is:** a check-in redeem, a cheap channel point reward viewers click to say "I'm here". A lot of streamers have one. Usually it just shows up in an event list (Streamer.bot, StreamElements or similar event tools), and streamers use it as a reminder to thank everyone at the end of stream, or feed it into an end-credits screen.

**What this version adds:** it keeps count. Every redeem adds to that viewer's total and the channel's total, and chat celebrates it. There's also a second, pricier Prestige badge that only one viewer can hold at a time. The counts are saved in Streamer.bot variables ([Counts and resets](#counts-and-resets)), so a credits screen or other overlay can read them too.

Two channel point rewards that viewers collect:

- **Epic Badge:** each redeem adds to the viewer's count, and chat celebrates it, e.g. "✨ @name has claimed their 5th Epic Badge! (120 Epic Badges claimed overall)".
- **Epic Prestige Badge:** one viewer holds it at a time. Redeeming it takes it from the current holder, or extends your own streak if you already hold it. The longest streak is tracked as the record. Prestige messages can go out as a coloured Twitch announcement.

Viewers type `!badges` to see their counts, the current Prestige holder and the record.

**Platforms:** Twitch (channel point rewards and chat).

## What you need
- Streamer.bot with Twitch connected ([Before you start](../README.md#before-you-start)). For announcements, the bot account must be a mod in your channel.
- `EpicBadge.cs` from this folder.

## Install
1. Create two rewards in Streamer.bot, `Epic Badge` and `Epic Prestige Badge` ([how](../README.md#add-a-channel-point-reward-twitch)). Pick your own costs; a high Prestige cost makes holding it mean something.
2. Add an action and paste in `EpicBadge.cs` ([how](../README.md#add-a-c-action)).
3. Add both rewards as **Reward Redemption** triggers on the action.
4. Add a `!badges` command, permitted for everyone, as a **Command Triggered** trigger ([how](../README.md#add-a-command)).
5. Test: redeem each reward once, then type `!badges`.

## Make it your own
At the top of the file, under `CONFIG` ([how to edit](../README.md#make-it-your-own)):

| Setting | Default | What it does |
| --- | --- | --- |
| `BadgeName` | `Epic Badge` | The everyday badge's name in every chat message. An "s" is added for more than one. |
| `PrestigeName`, `PrestigeShortName` | `Epic Prestige Badge`, `Prestige Badge` | The Prestige badge's full name, and the shorter name used in counts |
| `BadgeRewardName`, `PrestigeRewardName` | same as `BadgeName`, `PrestigeName` | Must match your reward names (capitals don't matter). Only change these if your rewards are named differently from the names above. |
| `SendAsBot` | `true` | Post as the bot account. `false` = as you. |
| `PrestigeAsAnnouncement` | `true` | Prestige messages as a Twitch announcement. Falls back to a normal message if the bot isn't a mod. |
| `AnnouncementColour` | `purple` | `blue`, `green`, `orange`, `purple` or `primary` |

**Branding:** "Epic Badge" and "Epic Prestige Badge" are iTzTerryEpic's branding. Set `BadgeName`, `PrestigeName` and `PrestigeShortName` to your own, and every chat message uses them. Name your Twitch rewards the same.

The chat messages themselves are in `HandleBadge` and `HandlePrestige` further down. Change the wording inside the quotes, but leave anything in `{ }` (like `{user}` or `{total}`) as it is, since those are filled in. Keep messages under 500 characters (Twitch's limit).

## Counts and resets
Everything is saved in persisted Streamer.bot variables, so counts survive restarts:
- Per viewer (**Variables > User Variables**): `epicBadgeCount`, `epicPrestigeCount`.
- Overall (**Variables > Global Variables**): `epicBadgeTotal`, `epicPrestigeTotal`, the holder `epicPrestigeHolderId` / `epicPrestigeHolderName`, `epicPrestigeStreak`, and the record `epicPrestigeBestStreak` / `epicPrestigeBestStreakName`.

These names start with `epic` whatever you call your badges. Viewers never see them, and renaming them would lose the counts.

To fix a count or start a new season, edit or delete these variables. Do that while no one is redeeming.

## Troubleshooting
- **Redeem does nothing:** the reward name in Streamer.bot doesn't match `BadgeRewardName` / `PrestigeRewardName`, or the trigger isn't on the action.
- **Prestige posts as a normal message:** the bot account isn't a mod, so it can't announce.
