# Clip Shoutout

**What it is:** a shoutout is when you point your viewers to another streamer, usually after they raid you or when a friend turns up in chat. Most chat bots have a `!so` command that posts a "go follow them" message, and Twitch has its own Shoutout button.

**What this version adds:** as well as Twitch's shoutout, it plays one of their clips on screen with a name card, so viewers see what the channel is like before they click. The message also goes to YouTube and Kick chat.

`!so <name>` (or an incoming raid) shouts someone out:

1. Sends Twitch's native shoutout. If Twitch's cooldown blocks it, or you shout yourself out, it posts a chat message instead.
2. Picks one of their 10 most recent clips at random and plays it, with sound, in an OBS browser source with an animated gradient border.
3. Shows an overlay card with their avatar, a "SHOUTOUT" label, their name and the clip title.
4. Posts the shoutout message on Twitch, YouTube and Kick.
5. Hides both sources again when the clip ends.

Someone with no clips still gets the message and the card, shown for 8 seconds.

**Platforms:** clips and the native shoutout are Twitch. The chat message goes to Twitch, YouTube and Kick.

## What you need
- Streamer.bot with Twitch connected, and OBS connected ([Before you start](../README.md#before-you-start)).
- `ClipShoutout.cs` from this folder.

## Install

### 1. OBS: add the two browser sources
1. Create a scene called `Shoutout` (a nested scene). Add it as a source to every scene you want shoutouts on, e.g. your main and freestyle scenes. One script then shows in all of them.
2. Inside `Shoutout`, add two **Browser** sources. Leave the URL as anything; the script replaces it each time.
   - `ShoutoutClip`: the clip. Set the width and height to the size you want the clip, e.g. 1280 x 720. Tick **Control audio via OBS**.
   - `ShoutoutText`: the card, e.g. 600 x 200.
3. Position them, then hide both (click the eye). The script shows them when needed.

Rather keep the sources directly in one scene? Set `groupName = ""` and `obsScene` to that scene's name.

### 2. Streamer.bot: the action
1. Add an action called `Clip Shoutout` and paste in `ClipShoutout.cs` ([how](../README.md#add-a-c-action)).
2. Put it in its own **blocking** queue so two shoutouts play one after another instead of over each other. Right-click the action, **Queue**, create a queue called `Shoutouts`, tick **Blocking**.

### 3. Triggers
- **Command:** add `!so`, permitted for **Moderators** (and you), and add it as a **Command Triggered** trigger ([how](../README.md#add-a-command)).
- **Raids (optional):** right-click **Triggers**, **Twitch > Raid**, to shout out whoever raids you.

### 4. Test
Type `!so <a channel with clips>` in Twitch chat. The clip and card should appear, the message should post, and both should hide when the clip ends.

## Make it your own
Everything is in `LoadConfig()`, near the top of the file, in numbered sections: the clip, the card's colours and sizes, the border and the chat message ([how to edit](../README.md#make-it-your-own)).

| Section | Setting | What it does |
| --- | --- | --- |
| 1 OBS targets | `obsScene`, `groupName`, `obsClipSource`, `obsTextSource` | Names of your scene, the nested scene/group and the two sources. Must match OBS exactly. |
| 2 Timing | `clipsToConsider` (10) | How many recent clips to pick from. |
| | `maxClipSeconds` (0) | Longest a clip may play. 0 = the whole clip. |
| | `noClipShowSeconds` (8) | How long the card stays up for someone with no clips. |
| | `bufferSeconds`, `fallbackSeconds` | Pause after the clip, and the length used if a clip has no duration. |
| 2b Message | `shoutoutMessageTemplate`, `noClipMessageTemplate` | The chat message. `%user%`, `%game%` (their last category) and `%clip%` (link to the clip that played) are filled in. Keep it under 200 characters for YouTube. |
| | `sendMessageToTwitch` / `YouTube` / `Kick` | Which chats get the message. |
| | `alwaysSendTwitchMessage` | `true` posts the message on Twitch every time, next to the native shoutout card. `false` only posts it when the native shoutout can't fire. |
| 3 Clip video | `showClipVideo`, `enableClipGradientBorder` | Turn the clip or its border off. |
| 4 Overlay card | `showTextOverlay`, `showAvatar`, `showShoutoutLabel`, colours, sizes, `fontFamily` | Look of the card. |
| 5 Gradient | `gradientColors`, `gradientBorderWidth`, `gradientSpeedSeconds` | Border colours, thickness and speed. A rainbow alternative is in a comment. |

## Optional extras
Add more sub-actions after the C# one to run things alongside each shoutout. For example, a Twitch **Send Message to Channel** sub-action with `!rain 200` rains [Epic Aura](../ViewerPointSystemWithGames/README.md) points on everyone watching.

## Troubleshooting
- **Nothing shows in OBS:** check the OBS connection in Streamer.bot, and that the source and scene names in `LoadConfig()` match OBS exactly (capitals count).
- **Clip plays without sound:** tick **Control audio via OBS** on `ShoutoutClip` and check it isn't muted in the Audio Mixer.
- **"Usage: !so <username>"** in chat: the command was typed without a name.
- **Details:** the Streamer.bot log shows lines starting `[Shoutout]`.
