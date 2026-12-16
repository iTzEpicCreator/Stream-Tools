# BRB Clip Reel

**What it is:** a BRB (Be Right Back) scene is what viewers see while you step away. Most streamers show a still image, a looping animation or a countdown.

**What this version adds:** it plays your own Twitch clips, full length and shuffled, so the stream keeps going with your best moments while you're away. It works through all your clips before repeating any.

A standalone OBS Browser Source that plays clips from a Twitch channel in
a shuffled order — full length, one after another — for as long as the
source stays visible. No bot, no server, no automation tool required.

**Author:** iTzTerryEpic (twitch.tv/itzterryepic)

## Setup

1. Save `BrbClipReel.html` somewhere permanent on your PC.
2. In your "Be Right Back" scene, add a Browser Source, tick **Local file**,
   and browse to the file.
3. Right-click the source → Properties → tick **"Shutdown source when not
   visible"**. This is what makes it start automatically when the scene
   becomes active, and stop the moment you switch away — OBS unloads the
   page while hidden and reloads it fresh next time.
4. Also tick **"Control audio via OBS"**, and confirm it isn't muted in
   your Audio Mixer.

## Make it your own

Open `BrbClipReel.html` in a text editor and edit the `CONFIG` object near the top of the `<script>` section ([how to edit](../README.md#make-it-your-own)). Every setting also has a comment in the file.

**Branding:** `channelLogin` is set to iTzTerryEpic's channel. Change it to your own Twitch login, or the reel plays iTzTerryEpic's clips.

**Clips**

| Setting | Default | What it does |
| --- | --- | --- |
| `channelLogin` | your channel | Your Twitch login. The only line you must change. |
| `clipRanges` | last week, last month, all time, weight 1 each | Time windows clips come from, and how often each is picked (see below). Add `LAST_DAY`, or remove a window to leave it out. |
| `maxClipsPerRange` | `300` | Most clips loaded from each window |
| `topViewed.enabled`, `topViewed.count` | `false`, `30` | Play only your most-viewed clips instead |
| `rememberPlayed` | `true` | Carry on the cycle between visits instead of restarting |
| `maxClipSeconds`, `bufferSeconds` | `0`, `1` | Longest a clip may play (0 = whole clip); gap between clips |

**Video look**

| Setting | Default | What it does |
| --- | --- | --- |
| `gradientColors` | white, light blue, grey, light blue | Colours of the animated border (as many as you like) |
| `enableGradientBorder`, `gradientBorderWidthPx` | `true`, `10` | Border around the video, and its thickness |
| `gradientSpeedSeconds` | `6` | Border speed. Lower = faster. |
| `enableRoundedCorners`, `cornerRadiusPx` | `true`, `24` | Rounded corners on the video |

**Overlay card** (inside `overlay`)

| Setting | Default | What it does |
| --- | --- | --- |
| `enabled` | `true` | The whole card on or off |
| `showAvatar`, `showHeader`, `showClipTitle`, `showClipDate` | all `true` | Each part of the card |
| `headerText` | `BE RIGHT BACK` | The header line |
| `scale` | `1` | Card size. `1.25` = 25% bigger. |
| `position` | `bottom-left` | `top-left`, `top-center`, `top-right`, `center-left`, `center`, `center-right`, `bottom-left`, `bottom-center` or `bottom-right` |
| `insetPx`, `maxWidthPx` | `40`, `420` | Gap from the video's edge; widest the card can grow |
| `enableGradientBorder`, `gradientBorderWidthPx` | `true`, `4` | The card's own border (same colours as the video's) |

## How clips are chosen

Clips are loaded from each time window in `CONFIG.clipRanges`
(`LAST_DAY`, `LAST_WEEK`, `LAST_MONTH`, `ALL_TIME`). Playback works like a
shuffled deck: every clip plays once before any clip repeats, and each
pick chooses a window by its `weight`, then a random unplayed clip from it.
Equal weights spread playback evenly across your timeline; raise a
window's weight to see more of it.

**Top viewed mode** (`CONFIG.topViewed`, off by default): when enabled, the
time windows are ignored and only your most-viewed clips of all time play —
the first `count` clips of Twitch's all-time list, which is ordered by views.
They are still shuffled with no repeats until every one has played. Turn it
back off to return to the spread across your timeline.

With `rememberPlayed` on, the play history is saved in the browser source's
local storage, so the cycle continues across visits to the scene rather
than restarting each time. Each mode keeps its own history. When every clip
has played, the history clears and a new cycle begins.

## Sharing this file

The only setting specific to any one person is `CONFIG.channelLogin`.
Everything else (the Twitch client ID used in requests) is Twitch's own
public data — safe to hand this file to someone else; they just change
that one line to their own Twitch login.

## Troubleshooting

If clips stop loading or playing:

1. Right-click the source in OBS → **Interact**.
2. Open dev tools (F12) → **Console** tab.
3. Status and error messages are logged there, prefixed `[BrbClipReel]`.

Twitch occasionally changes details of its public API, which is the most
likely cause if something that was working suddenly stops.

## Streamer.bot version (`BrbClipPlayer.cs`)

The older way to do the same thing, run by Streamer.bot instead of the page itself. **Use `BrbClipReel.html` unless you need something only this has:** it needs no bot, never repeats a clip until all have played, and has the overlay card. The Streamer.bot version can also play your Highlights (full past broadcasts; experimental and off by default), and it has no card.

### Install
1. Connect OBS to Streamer.bot ([Before you start](../README.md#before-you-start)).
2. In OBS, add a **Browser** source called `BrbClip` to your `Be Right Back` scene. Leave the URL as anything; the script sets it. Tick **Control audio via OBS**.
3. In Streamer.bot, add an action and paste in `BrbClipPlayer.cs` ([how](../README.md#add-a-c-action)).
4. Right-click **Triggers**, **OBS > Scene Changed**, so it runs when you switch scenes. The script only plays when the new scene is `brbSceneName`.
5. Switch to your BRB scene: clips play back to back until you switch away.

### Make it your own
All in `LoadConfig()` ([how to edit](../README.md#make-it-your-own)):

| Setting | Default | What it does |
| --- | --- | --- |
| `obsScene`, `brbSceneName` | `Be Right Back` | Your BRB scene's exact name |
| `obsClipSource` | `BrbClip` | The browser source's name |
| `groupName` | blank | If `BrbClip` is inside an OBS group, the group's name |
| `includeClips`, `clipsToConsider` | on, 30 | Play your clips, picked from this many |
| `includeHighlights`, `highlightsToConsider` | off, 20 | Also play Highlights (experimental) |
| `bufferSeconds`, `maxClipSeconds` | 2, 0 | Gap between clips; longest a clip may play (0 = whole clip) |
| `enableClipGradientBorder`, `gradientColors`, `gradientBorderWidth`, `gradientSpeedSeconds` | on, rainbow | Animated border, same look as the shoutout |

Don't run both versions on the same scene.

## Changelog

- Added a self-contained overlay card: avatar, "BE RIGHT BACK" header,
  clip title, and clip date — each independently toggleable, with a
  9-position placement system (corners, edges, and center) and an
  adjustable overall scale.
- Added an animated gradient border around the overlay card, sharing the
  same colour palette and speed as the video's border but with its own
  independent width and on/off toggle.
- Added adjustable spacing (`insetPx`) and a max width (`maxWidthPx`) for
  the overlay card, so it sits clearly inside the video frame rather than
  touching its edge.
- Fixed the overlay card scaling from its anchored corner/edge instead of
  its center, so it grows inward and never shifts past its inset —
  previously, longer clip titles could push the card past its left edge.
- Added a toggle for rounded corners on the video player itself.
- Simplified clip-list fetching to a single, self-authored GraphQL query
  with no dependency on Twitch's persisted-query hashes, which had
  intermittently gone stale.
- Replaced the single top-30 clip pool with clips drawn from several time
  windows (week, month, all-time), each paged deeper than before. The old
  pool only held the most-viewed clips, so recent clips were rarely shown.
- Replaced independent random picks with a shuffled-deck system: every
  clip plays once before any repeats, windows are chosen by adjustable
  weights, and play history is remembered between visits to the scene.
- Added a top viewed mode (off by default) that limits playback to your
  most-viewed clips of all time, with an adjustable count.
