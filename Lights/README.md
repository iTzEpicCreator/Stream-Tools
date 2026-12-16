# Lights (Govee)

**What it is:** light redeems let viewers change the colour of the lights in your room with channel points. They're popular because viewers see the change happen live on camera. Streamers usually set them up through a third-party integration or app.

**What this version adds:** these scripts talk to the lights straight over your home network, so they react quickly, and they put your lights back to how they were afterwards. Along with the colour change there's a timed party mode, and a mode where the lights pulse with your voice.

Channel point redeems that control Govee lights on your network.

> **Govee only.** These scripts talk to Govee lights directly, using Govee's own LAN protocol and cloud API. They don't work with other brands (Philips Hue, Nanoleaf, LIFX, Elgato and so on). The same ideas could work with other smart lights, but each brand controls its lights differently, so it would take a lot of rewriting. This code doesn't support that.

| Script | What viewers get |
| --- | --- |
| `ChangeLightColour.cs` | They type a colour and your lights change to it, then go back to what they were. |
| `RaveTime.cs` | A party light scene on every light for 30 seconds or a minute, then back to normal. |
| `DemonVoiceLights.cs` | Your lights turn green and pulse with your voice while you talk, then go back to normal. |

**Platforms:** Twitch (channel point rewards). Change Light Colour and Rave Time post a thank-you in Twitch chat.

## What you need
- Streamer.bot with Twitch connected ([Before you start](../README.md#before-you-start)).
- Govee lights on the same network as the streaming PC, with **LAN Control** turned on for each one: Govee Home app, open the light, settings (gear), **LAN Control** on. Not every Govee model has it.
- For Change Light Colour and Rave Time: a free **Govee API key**. In the Govee Home app: **Profile > Settings (gear) > Apply for API Key**. It arrives by email.

## Shared setup

### 1. Store your API key in Streamer.bot
So the key never sits in the code:
1. **Variables** tab, **Global Variables**, right-click, **Add**.
2. Name `goveeApiKey`, value your key, tick **Persisted**.

### 2. Find each light's IP address
Look in your router's list of connected devices. Reserve a fixed IP for each light in the router, so the address doesn't change and break the redeem.

### 3. Find each light's model and device ID
Run this in PowerShell with your key. It lists every light with its `sku` (model, e.g. `H6008`) and `device` (an ID like `AA:BB:CC:DD:EE:FF:00:11`):
```powershell
$key = "YOUR_GOVEE_API_KEY"
(Invoke-RestMethod -Uri "https://openapi.api.govee.com/router/api/v1/user/devices" -Headers @{ "Govee-API-Key" = $key }).data | Select-Object deviceName, sku, device
```

Each script has placeholders (`192.168.0.X`, `YOUR_STRIP_DEVICE_ID`, ...) where these go. The scripts were written for two lights, a strip (`H618F`) and a bulb (`H6008`); change the models to yours.

## Change Light Colour

### Install
1. Create a reward, e.g. `Change Light Colour`, with **User Input Required** ticked ([how](../README.md#add-a-channel-point-reward-twitch)). Prompt: "Type a colour, e.g. light blue or #FF00FF".
2. Add an action and paste in `ChangeLightColour.cs` ([how](../README.md#add-a-c-action)). Add the reward as its **Reward Redemption** trigger.
3. In `RedeemTargets`, the name on the left must match the reward's name exactly. List each light as `(IP, model, device ID)`.

### What viewers can type
- Basic colours: red, orange, yellow, green, blue, purple, pink, cyan, brown, grey.
- A basic colour with `light`, `pale`, `pastel`, `dark` or `deep` in front: `light blue`, `dark red`.
- Named shades: white, black, lilac, lavender, violet, indigo, magenta, teal, turquoise, mint, gold, silver, beige, coral, salmon, crimson, maroon, navy, olive, peach, mauve, rose, amber, aqua.
- A hex code: `FF00FF` or `#FF00FF`.

Anything else turns the lights white.

### Settings
| Setting | Default | What it does |
| --- | --- | --- |
| `RedeemTargets` | | Reward name → the lights it controls |
| `revertAfterSeconds` | `900` | Seconds before the lights go back to their previous colour. `-1` = never. |

**A permanent version as well:** duplicate the action, create a second reward (e.g. `Change Light Colour Permanent`), rename the entry in `RedeemTargets` to match it, and set `revertAfterSeconds = -1`.

## Rave Time

### Install
1. Create a reward, e.g. `Rave Time`, and an action with `RaveTime.cs` and the reward as its trigger.
2. Fill in each light's IP, model and device ID, and the scene to play.
3. Find scene IDs for your model: this lists every scene with its `paramId` and `id`:
```powershell
$key = "YOUR_GOVEE_API_KEY"
$body = @{ requestId = "1"; payload = @{ sku = "H6008"; device = "YOUR_BULB_DEVICE_ID" } } | ConvertTo-Json
(Invoke-RestMethod -Method Post -Uri "https://openapi.api.govee.com/router/api/v1/device/scenes" -Headers @{ "Govee-API-Key" = $key } -ContentType "application/json" -Body $body).payload.capabilities.parameters.options | Select-Object name, @{n="paramId";e={$_.value.paramId}}, @{n="id";e={$_.value.id}}
```
   Put them in `stripScenePramId` / `stripSceneId` and `bulbScenePramId` / `bulbSceneId`.

### Settings
| Setting | Default | What it does |
| --- | --- | --- |
| `revertAfterSeconds` | `31` | How long Rave Time lasts. `60` for a minute, `-1` = stays on. |
| `startDelayMs` | `1500` | Wait before the lights start, to line up with music |
| `fallbackKelvin` | `4000` | White used if a light's previous colour can't be read |

**A one-minute version as well:** duplicate the action and set `revertAfterSeconds = 60`, with its own reward.

**Optional OBS effect:** add a source (e.g. a light-beam video called `Rave Lights`) to your scenes, hidden. After the C# sub-action add: **Delay** 1000 ms, **OBS > Source Visibility** (show `Rave Lights`), **Delay** for the Rave Time length (e.g. 31000 ms), then **Source Visibility** (hide). Repeat the show/hide for each scene that has the source.

## Demon Voice Lights

Uses your mic level directly from Windows, so it needs no API key, only LAN Control and the IPs.

### Install
1. Create an action with `DemonVoiceLights.cs`. Trigger it however you like, e.g. a reward (`Demon Voice`) or from another action with a **Run Action** sub-action.
2. Put your lights' IPs in `LightIPs`.
3. Set `MicNameContains` to part of your mic's name (e.g. `HyperX`), or leave it blank for the Windows default mic.
4. Calibrate: with `LogPeaks = true`, run it and talk. The Streamer.bot log lists every mic it can see and, each second, your loudest level. Set `TalkThreshold` a little above the level when you're quiet, then set `LogPeaks = false`.

### Settings
| Setting | Default | What it does |
| --- | --- | --- |
| `R`, `G`, `B` | 0, 200, 30 | Colour while it runs (dark green) |
| `SpeakBrightness`, `SilentBrightness` | 100, 25 | Brightness while you talk and while you're quiet |
| `DurationSeconds` | `120` | How long it runs. A `voiceLightSeconds` argument from the trigger overrides it. |
| `FlashCount`, `FlashMs` | 3, 150 | Intro flashes. 0 = none. |
| `TalkThreshold` | `0.06` | Mic level (0 to 1) that counts as talking |
| `HoldMs` | `250` | Stays bright this long after you stop, so it doesn't flicker between words |
| `RestoreR/G/B`, `RestoreBrightness` | warm white, 80 | Used if a light doesn't report its colour before starting |

It ignores a second trigger while it's already running.

## Make it your own
Each script's settings are at the top of its file ([how to edit](../README.md#make-it-your-own)). The tables above list them. A few more things you can change:
- **Colour words (Change Light Colour):** add your own to `BaseColors` or `NamedShades`, e.g. `{ "epic purple", (145, 70, 255) },`. The three numbers are red, green and blue, each 0 to 255. Names in `BaseColors` also work with `light` / `dark` in front.
- **Chat messages:** the thank-you messages are near the bottom of `Execute()` in Change Light Colour and Rave Time (search for `announcement`). Change the wording inside the quotes; leave anything in `{ }` (like `{userName}`) as it is.
- **Demon Voice colour:** `R`, `G`, `B` at the top (0 to 255 each).

## Troubleshooting
- **Nothing happens:** check LAN Control is on and the IPs are right (the IP may have changed; reserve it in your router). The Streamer.bot log shows the reason.
- **"No light mapped to redeem":** the reward name and the name in `RedeemTargets` don't match exactly.
- **"global variable 'goveeApiKey' is not set"** (Rave Time) **or Change Light Colour errors when reading the light's state:** add `goveeApiKey` in the Variables tab with **Persisted** ticked.
- **Lights don't go back to the old colour:** the cloud API couldn't read the previous state, so check the device IDs and the API key.
