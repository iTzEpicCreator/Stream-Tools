# BRB Clip Reel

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

## Configuration

Open the file in a text editor and edit the `CONFIG` object near the top
of the `<script>` section. Every setting has a comment explaining what it
does — channel, which time windows clips are drawn from (and how often
each is picked), the optional top viewed mode, play-history memory,
gradient border colours/width/speed,
rounded corners, and the overlay card (avatar/header/title/date, per-item
toggles, scale, and placement into any of 9 positions).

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
