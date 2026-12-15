using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Twitch.Common.Models.Api;

/*
 * Clip Shoutout — Streamer.bot "Execute C# Code" action
 * -----------------------------------------------------
 * Trigger this from a chat command (e.g. !so <username>), a Twitch → Raid
 * trigger (the raiding channel is the one shouted out), or both. Put the action
 * in a blocking action queue and simultaneous shoutouts play one after another
 * instead of cutting each other off.
 *
 * What it does:
 *   1. Sends Twitch's native /shoutout (falls back to a plain chat message if
 *      Twitch's cooldown blocks it, or if you're shouting out yourself, which
 *      Twitch never allows)
 *   2. Pulls that user's recent clips and picks one at random
 *   3. Sends the shoutout chat message to Twitch, YouTube and Kick
 *   4. Optionally plays the clip (with real audio, via a direct video file rather
 *      than Twitch's own muted-by-default embed player) in an OBS Browser Source
 *   5. Optionally shows a second Browser Source with a "Shoutout" label,
 *      their avatar, name, and the clip title
 *   6. Waits for the clip's length (or your configured cap), then hides
 *      and resets both sources
 *
 * A user with no clips still gets the full shoutout: the chat message and the
 * overlay card, just without a video or clip title, shown for a set number of seconds.
 *
 * SETUP — every setting lives in LoadConfig() below, grouped into numbered
 * sections. That's the only place you should ever need to edit.
 */

public class CPHInline
{
    // ============================================================
    //  CONFIG — fields filled in by LoadConfig(), read everywhere else.
    //  Don't edit anything below LoadConfig() unless you're changing logic,
    //  not just values.
    // ============================================================
    private string obsScene, obsClipSource, obsTextSource, parentDomain, groupName, sceneOrGroup;
    private int fallbackSeconds, bufferSeconds, clipsToConsider, maxClipSeconds, noClipShowSeconds;
    private string shoutoutMessageTemplate, noClipMessageTemplate;
    private bool sendMessageToTwitch, alwaysSendTwitchMessage, sendMessageToYouTube, sendMessageToKick;

    private bool showClipVideo, enableClipGradientBorder;

    private bool showTextOverlay, showAvatar, showShoutoutLabel, enableCardGradientBorder;
    private string bgColor, bgOpacity, accentColor;
    private int cardMaxWidthPx;
    private int avatarSize;
    private string avatarBorderColor;
    private string shoutoutLabelText, shoutoutLabelColor, shoutoutLabelFontSize;
    private string nameColor, nameFontSize;
    private string titleLabelColor, titleColor, titleFontSize;
    private string fontFamily;

    private int gradientBorderWidth;
    private double gradientSpeedSeconds;
    private string[] gradientColors;

    // Derived once in LoadConfig(), shared by both HTML builders below
    private bool useGradientClip, useGradientCard;
    private string gradientStops, gradientKeyframesCss;

    // ============================================================
    //  ENTRY POINT
    // ============================================================
    public bool Execute()
    {
        LoadConfig();

        string target = GetTargetUsername();
        if (string.IsNullOrWhiteSpace(target))
        {
            // Only a chat command can arrive without a name — a raid always carries the raider.
            if (args.ContainsKey("command"))
                CPH.SendMessage("Usage: !so <username>");
            else
                CPH.LogInfo("[Shoutout] No username found in this trigger's arguments, nothing to shout out.");
            return false;
        }

        // Twitch's native /shoutout only exists on Twitch — no YouTube/Kick equivalent.
        // We still attempt it for the Twitch-side shoutout card, but the chat message
        // below is what actually reaches all three platforms.
        bool nativeShoutoutSent = CPH.TwitchSendShoutoutByLogin(target);
        string nativeState = nativeShoutoutSent ? "sent" : "not sent";
        CPH.LogInfo($"[Shoutout] Native Twitch shoutout for {target}: {nativeState}");

        // No clips is a normal outcome (new channel, clips disabled) — the shoutout
        // still goes out, just without a video.
        List<ClipData> clips = FetchClips(target);
        if (clips != null && clips.Count > 0)
            ShoutoutWithClip(target, clips[new Random().Next(clips.Count)], nativeShoutoutSent);
        else
            ShoutoutWithoutClip(target, nativeShoutoutSent);

        return true;
    }

    // ============================================================
    //  SHOUTOUT FLOWS
    // ============================================================
    private void ShoutoutWithClip(string target, ClipData clip, bool nativeShoutoutSent)
    {
        SendShoutoutMessage(target, shoutoutMessageTemplate, clip.Url ?? "", nativeShoutoutSent);

        if (showClipVideo)
            ShowClipVideo(clip, GetClipVideoUrl(clip));
        else
            ObsSetVisible(sceneOrGroup, obsClipSource, false);

        if (showTextOverlay)
            ShowTextOverlay(target, clip.Title ?? "");
        else
            ObsSetVisible(sceneOrGroup, obsTextSource, false);

        CPH.LogInfo($"[Shoutout] Playing clip '{clip.Title}' ({clip.Duration}s) for {target}");
        Thread.Sleep((GetWaitSeconds(clip) + bufferSeconds) * 1000);

        HideSources();
    }

    private void ShoutoutWithoutClip(string target, bool nativeShoutoutSent)
    {
        SendShoutoutMessage(target, noClipMessageTemplate, "", nativeShoutoutSent);

        ObsSetVisible(sceneOrGroup, obsClipSource, false);

        // Without the card there's nothing on screen, so there's nothing to hold the queue for.
        if (!showTextOverlay)
        {
            ObsSetVisible(sceneOrGroup, obsTextSource, false);
            return;
        }

        ShowTextOverlay(target, null);

        CPH.LogInfo($"[Shoutout] {target} has no clips — showing the card for {noClipShowSeconds}s");
        Thread.Sleep(noClipShowSeconds * 1000);

        HideSources();
    }

    // ============================================================
    //  CONFIG — everything you'd ever want to tweak lives here,
    //  grouped into numbered sections.
    // ============================================================
    private void LoadConfig()
    {
        // ------------------------------------------------------
        // 1) OBS TARGETS
        // ------------------------------------------------------
        obsScene      = "Live Scene";     // scene holding the sources — only used when groupName is blank
        obsClipSource = "ShoutoutClip";   // Browser Source that plays the clip
        obsTextSource = "ShoutoutText";   // Browser Source that shows the overlay card
        parentDomain  = "localhost";      // Twitch embed "parent" param — only used if the video URL lookup fails

        // The two sources sit inside an OBS Group or a nested Scene called "Shoutout",
        // so OBS's API addresses them by that name instead of obsScene. A nested Scene
        // added to several scenes (Live Scene, Freestyle, ...) shows the shoutout in all
        // of them from this one script. Leave blank ("") if the sources sit directly
        // inside obsScene.
        groupName    = "Shoutout";
        sceneOrGroup = string.IsNullOrWhiteSpace(groupName) ? obsScene : groupName;

        // ------------------------------------------------------
        // 2) TIMING
        // ------------------------------------------------------
        fallbackSeconds = 30;   // used only if a clip has no duration info
        bufferSeconds   = 2;    // extra pause after the clip before hiding
        clipsToConsider = 10;   // how many recent clips to pick randomly from
        maxClipSeconds  = 0;    // cap how long a clip is allowed to play, 0 = no cap
        noClipShowSeconds = 8;  // how long the card stays up for a user who has no clips

        // ------------------------------------------------------
        // 2b) CHAT SHOUTOUT MESSAGE
        //     Twitch's native /shoutout only exists on Twitch, so this message is
        //     what reaches YouTube and Kick — sent there every time. On Twitch,
        //     alwaysSendTwitchMessage decides: true posts the message every time,
        //     alongside Twitch's native shoutout card when that fires; false posts it
        //     only when the native shoutout can't fire (cooldown, or shouting out
        //     yourself), so you never get the card and the message together.
        //     %user% / %game% / %clip% get swapped for the real values — %game% is
        //     whatever category they last had their channel set to, %clip% is a link
        //     to the exact clip that just played.
        //     noClipMessageTemplate is used instead when the user has no clips,
        //     so it has no %clip% to fill in.
        // ------------------------------------------------------
        shoutoutMessageTemplate = "Please check out %user%, last seen playing %game%, https://twitch.tv/%user% — check out this clip: %clip%";
        noClipMessageTemplate   = "Please check out %user%, last seen playing %game%, https://twitch.tv/%user%";
        sendMessageToTwitch     = true;
        alwaysSendTwitchMessage = true;
        sendMessageToYouTube    = true;
        sendMessageToKick       = true;

        // ------------------------------------------------------
        // 3) CLIP VIDEO — the actual clip playback source
        // ------------------------------------------------------
        showClipVideo             = true;   // master on/off switch for the clip itself
        enableClipGradientBorder  = true;   // animated rainbow border around the clip video

        // ------------------------------------------------------
        // 4) OVERLAY CARD — avatar / "Shoutout" label / name / clip title
        // ------------------------------------------------------
        showTextOverlay           = true;   // master on/off switch for the whole card
        enableCardGradientBorder  = true;   // animated rainbow border around the card (independent of clip video's, above)

        // -- 4a) Card box --
        bgColor        = "#0e0e10";   // card background colour
        bgOpacity      = "0.85";      // 0.0–1.0
        accentColor    = "#9146FF";   // left accent bar colour (only used when enableCardGradientBorder is false)
        cardMaxWidthPx = 480;         // hard width cap in px — long clip titles truncate with "…" instead of stretching the card

        // -- 4b) Avatar --
        showAvatar        = true;      // profile picture
        avatarSize         = 72;        // diameter in px
        avatarBorderColor  = "#9146FF"; // ring colour around the avatar

        // -- 4c) "Shoutout" label (sits above the name) --
        showShoutoutLabel    = true;
        shoutoutLabelText     = "SHOUTOUT";
        shoutoutLabelColor    = "#9B9B9B";
        shoutoutLabelFontSize = "13px";

        // -- 4d) Streamer name --
        nameColor    = "#9146FF";   // Twitch purple by default
        nameFontSize = "28px";

        // -- 4e) Clip title (shown with a "Clip:" label so it reads unambiguously) --
        titleLabelColor = "#9B9B9B";
        titleColor      = "#FFFFFF";
        titleFontSize    = "18px";

        // -- 4f) Shared font for everything in the card --
        fontFamily = "Segoe UI, Arial, sans-serif";

        // ------------------------------------------------------
        // 5) SHARED GRADIENT PALETTE
        //    Used by whichever of enableClipGradientBorder / enableCardGradientBorder
        //    (section 3 / section 4) are switched on — one palette, two independent toggles.
        // ------------------------------------------------------
        gradientBorderWidth  = 4;   // thickness in px
        gradientSpeedSeconds = 6;   // lower = faster colour cycling
        gradientColors = new[]
        {
            "#000000", "#FFFFFF", "#9146FF"
            // Rainbow alternative:
            // "#FF0000", "#FF9900", "#FFEE00", "#33FF00", "#00FFEE", "#0033FF", "#CC00FF"
        };

        // ---- Derived values, don't edit below this line ----
        useGradientClip = enableClipGradientBorder && gradientColors.Length > 0;
        useGradientCard = enableCardGradientBorder && gradientColors.Length > 0;
        gradientStops = string.Join(", ", gradientColors) +
            (gradientColors.Length > 0 ? $", {gradientColors[0]}" : ""); // repeat first colour for a seamless loop
        gradientKeyframesCss = @"
  @keyframes gradientShift {
    0%   { background-position:0% 50%; }
    50%  { background-position:100% 50%; }
    100% { background-position:0% 50%; }
  }";
    }

    // ============================================================
    //  COMMAND ARGUMENT PARSING
    // ============================================================
    // Chat command: the name typed after !so. Raid trigger (no "command" argument):
    // the raiding channel, which Streamer.bot supplies as the triggering user.
    private string GetTargetUsername()
    {
        string target = GetArg("targetUserLogin");
        if (string.IsNullOrWhiteSpace(target)) target = GetArg("input0");
        if (string.IsNullOrWhiteSpace(target)) target = GetArg("rawInput").Split(' ')[0];

        // In a chat command, userName is whoever typed it, so it's only a
        // valid target when this wasn't started by a command.
        if (string.IsNullOrWhiteSpace(target) && !args.ContainsKey("command"))
        {
            target = GetArg("userName");
            if (string.IsNullOrWhiteSpace(target)) target = GetArg("user");
        }

        return target.TrimStart('@').Trim();
    }

    private string GetArg(string key) =>
        args.ContainsKey(key) ? Convert.ToString(args[key]) : "";

    // ============================================================
    //  CLIP LOOKUP
    // ============================================================
    // Returns null when the lookup itself fails; an empty or null list both mean "no clips".
    private List<ClipData> FetchClips(string target)
    {
        try
        {
            return CPH.GetClipsForUser(target, clipsToConsider, null);
        }
        catch (Exception ex)
        {
            CPH.LogInfo($"[Shoutout] Could not fetch clips for {target}: {ex.Message}");
            return null;
        }
    }

    // ============================================================
    //  CHAT SHOUTOUT
    // ============================================================
    private void SendShoutoutMessage(string target, string template, string clipUrl, bool nativeShoutoutSent)
    {
        string game = GetLastPlayedGame(target);
        string message = template
            .Replace("%user%", target)
            .Replace("%game%", game)
            .Replace("%clip%", clipUrl);

        BroadcastToAllPlatforms(message, nativeShoutoutSent);
    }

    // Twitch's native /shoutout only posts on Twitch, so it never reaches YouTube
    // or Kick — this sends the actual chat message to whichever platforms are
    // enabled. On Twitch it sends every time when alwaysSendTwitchMessage is on;
    // otherwise only when the native shoutout couldn't fire (cooldown, or
    // shouting out yourself), so the native card and the text message never
    // both appear there.
    private void BroadcastToAllPlatforms(string message, bool nativeShoutoutSent)
    {
        if (sendMessageToTwitch && (alwaysSendTwitchMessage || !nativeShoutoutSent))
            CPH.SendMessage(message);

        if (sendMessageToYouTube)
            CPH.SendYouTubeMessage(message);

        if (sendMessageToKick)
            CPH.SendKickMessage(message);
    }

    private string GetLastPlayedGame(string target)
    {
        try
        {
            TwitchUserInfoEx userInfo = CPH.TwitchGetExtendedUserInfoByLogin(target);
            return !string.IsNullOrWhiteSpace(userInfo?.Game) ? userInfo.Game : "something awesome";
        }
        catch (Exception ex)
        {
            CPH.LogInfo($"[Shoutout] Could not fetch last played game for {target}: {ex.Message}");
            return "something awesome";
        }
    }

    // ============================================================
    //  OBS RAW HELPERS (work correctly whether sceneOrGroup is an actual
    //  scene OR a group — Streamer.bot's high-level ObsSetSourceVisibility
    //  fails on groups with a "not a scene" error, so we talk to the OBS
    //  websocket API directly here instead.)
    // ============================================================
    private void ObsSetSourceUrl(string sourceName, string url)
    {
        // Browser Source URLs are a property of the input itself, not tied to any
        // particular scene or group, so this needs no scene/group context at all.
        string payload = "{\"inputName\":\"" + JsonEscape(sourceName) + "\",\"inputSettings\":{\"url\":\"" + JsonEscape(url) + "\"}}";
        CPH.ObsSendRaw("SetInputSettings", payload);
    }

    private void ObsSetVisible(string sceneOrGroupName, string sourceName, bool visible)
    {
        string idPayload = "{\"sceneName\":\"" + JsonEscape(sceneOrGroupName) + "\",\"sourceName\":\"" + JsonEscape(sourceName) + "\"}";
        string idResponse = CPH.ObsSendRaw("GetSceneItemId", idPayload);

        int? itemId = null;
        Match idMatch = Regex.Match(idResponse ?? "", "\"sceneItemId\"\\s*:\\s*(\\d+)");
        if (idMatch.Success) itemId = int.Parse(idMatch.Groups[1].Value);

        if (itemId == null)
        {
            CPH.LogInfo($"[Shoutout] Could not find '{sourceName}' inside '{sceneOrGroupName}'. Check the names in LoadConfig() match OBS exactly. Response: {idResponse}");
            return;
        }

        string visPayload = "{\"sceneName\":\"" + JsonEscape(sceneOrGroupName) + "\",\"sceneItemId\":" + itemId.Value +
            ",\"sceneItemEnabled\":" + (visible ? "true" : "false") + "}";
        CPH.ObsSendRaw("SetSceneItemEnabled", visPayload);
    }

    private static string JsonEscape(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    // ============================================================
    //  CLIP HELPERS
    // ============================================================
    // Twitch's iframe embed player force-mutes itself on autoplay and can't be
    // reliably unmuted via URL params, so we grab the raw clip video file and play
    // it ourselves in a plain <video> tag instead — no mute quirk to fight.
    // This calls Twitch's own public GraphQL endpoint — the exact same request
    // clips.twitch.tv itself makes to play any public clip. Works for any channel,
    // no login required, so there's no need for a second/different method per case.
    private string GetClipVideoUrl(ClipData clip)
    {
        // 1) Fast path: Twitch's Automatic Persisted Query (APQ) — a short hash
        //    instead of the full query text. This only works while Twitch's edge
        //    cache still has that hash "warmed"; it periodically expires/rotates,
        //    which shows up as a "PersistedQueryNotFound" error in the response.
        string body = RunClipGqlQuery(BuildPersistedQueryPayload(clip.Id));

        if (body != null && body.Contains("PersistedQueryNotFound"))
        {
            // 2) Fallback: send the FULL query text instead of a hash reference.
            //    There's no hash here to ever go stale, so this always works
            //    regardless of what Twitch does to the persisted-query cache.
            CPH.LogInfo($"[Shoutout] Persisted query hash was rejected for clip '{clip.Id}', retrying with full query text.");
            body = RunClipGqlQuery(BuildFullQueryPayload(clip.Id));
        }

        return ParseClipVideoUrlFromGql(clip, body);
    }

    private string RunClipGqlQuery(string payload)
    {
        try
        {
            using (var http = new HttpClient())
            {
                // This is Twitch's public web client ID — the same one clips.twitch.tv
                // itself uses in the browser. No account/token of ours involved.
                http.DefaultRequestHeaders.Add("Client-Id", "kimne78kx3ncx6brgo4mv6wki5h1ko");

                var content = new StringContent(payload, Encoding.UTF8, "application/json");
                HttpResponseMessage response = http.PostAsync("https://gql.twitch.tv/gql", content).GetAwaiter().GetResult();
                return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            CPH.LogInfo($"[Shoutout] Public GQL clip lookup failed: {ex.Message}");
            return null;
        }
    }

    private static string BuildPersistedQueryPayload(string slug) =>
        "[{\"operationName\":\"VideoAccessToken_Clip\"," +
        "\"variables\":{\"slug\":\"" + slug + "\"}," +
        "\"extensions\":{\"persistedQuery\":{\"version\":1," +
        "\"sha256Hash\":\"36b89d2507fce29e5ca551df756d27c1cfe079e2609642b4390aa4c35796eb11\"}}}]";

    // The same request, but with the actual query text instead of a hash — this
    // is what a browser sends the very first time a persisted query hash isn't
    // yet cached server-side, so Twitch is guaranteed to accept it.
    private static string BuildFullQueryPayload(string slug) =>
        "[{\"operationName\":\"VideoAccessToken_Clip\"," +
        "\"variables\":{\"slug\":\"" + slug + "\"}," +
        "\"query\":\"query VideoAccessToken_Clip($slug: ID!) { clip(slug: $slug) { " +
        "playbackAccessToken(params: {platform: \\\"web\\\", playerBackend: \\\"mediaplayer\\\", playerType: \\\"embed\\\"}) " +
        "{ signature value } videoQualities { sourceURL } } }\"}]";

    private string ParseClipVideoUrlFromGql(ClipData clip, string body)
    {
        string signature = ExtractJsonString(body, "signature");
        string value = ExtractJsonString(body, "value");
        string sourceUrl = ExtractJsonString(body, "sourceURL");

        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(sourceUrl))
        {
            CPH.LogInfo($"[Shoutout] GQL response missing expected fields for clip '{clip.Id}'. Raw response: {body}");
            return null;
        }

        return $"{sourceUrl}?sig={signature}&token={Uri.EscapeDataString(value)}";
    }

    // Pulls "key":"..." out of a JSON string by regex rather than a full JSON
    // library, so this script has no dependency beyond what's already referenced.
    private static string ExtractJsonString(string json, string key)
    {
        Match m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"(.*?)(?<!\\\\)\"");
        if (!m.Success) return null;
        return m.Groups[1].Value.Replace("\\/", "/").Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    private int GetWaitSeconds(ClipData clip)
    {
        int waitSeconds = clip.Duration > 0 ? (int)Math.Ceiling(clip.Duration) : fallbackSeconds;
        if (maxClipSeconds > 0 && waitSeconds > maxClipSeconds)
            waitSeconds = maxClipSeconds;
        return waitSeconds;
    }

    // ============================================================
    //  OBS: CLIP VIDEO SOURCE
    // ============================================================
    private void ShowClipVideo(ClipData clip, string videoUrl)
    {
        if (string.IsNullOrWhiteSpace(videoUrl))
        {
            // Fallback: couldn't resolve a direct file, use Twitch's embed (will autoplay muted)
            CPH.LogInfo($"[Shoutout] AUDIO WARNING: could not resolve a direct video URL for clip '{clip.Id}' (broadcaster: {clip.BroadcasterName}). Falling back to Twitch's embed player, which will be SILENT.");
            string embedUrl = $"{clip.EmbedUrl}&parent={parentDomain}&autoplay=true&muted=false";
            ObsSetSourceUrl(obsClipSource, embedUrl);
        }
        else
        {
            CPH.LogInfo($"[Shoutout] Got direct video URL for clip '{clip.Id}' (broadcaster: {clip.BroadcasterName}) — playing with audio.");
            string dataUri = "data:text/html;charset=utf-8," + Uri.EscapeDataString(BuildVideoHtml(videoUrl));
            ObsSetSourceUrl(obsClipSource, dataUri);
        }

        ObsSetVisible(sceneOrGroup, obsClipSource, true);
    }

    private string BuildVideoHtml(string videoUrl)
    {
        // When its gradient border is on, a full-viewport frame sits behind the video
        // with padding equal to the border width — the video fills the remaining inner
        // area, so the animated colours show all the way around it.
        string frameCss = useGradientClip ? $@"
  .video-frame {{
    position:absolute;
    top:0; left:0;
    width:100vw; height:100vh;
    box-sizing:border-box;
    padding:{gradientBorderWidth}px;
    background:linear-gradient(270deg, {gradientStops});
    background-size:600% 600%;
    animation:gradientShift {gradientSpeedSeconds}s ease infinite;
  }}
  {gradientKeyframesCss}" : "";

        string openTag  = useGradientClip ? @"<div class=""video-frame"">" : "";
        string closeTag = useGradientClip ? "</div>" : "";

        return $@"
<html>
<head>
<style>
  html, body {{ margin:0; padding:0; background:black; overflow:hidden; width:100vw; height:100vh; }}
  video {{ width:100%; height:100%; object-fit:contain; display:block; background:black; }}
  {frameCss}
</style>
</head>
<body>
  {openTag}
  <video id=""clipVideo"" src=""{videoUrl}"" autoplay playsinline></video>
  {closeTag}
  <script>
    // Belt-and-braces: force unmuted + full volume once metadata loads.
    // (Do NOT add a muted attribute to the <video> tag above — in HTML,
    // muted=""false"" still evaluates to muted=true because boolean
    // attributes only check presence, not value.)
    var v = document.getElementById('clipVideo');
    v.muted = false;
    v.volume = 1.0;
    v.play().catch(function(e) {{ console.log('play() blocked:', e); }});
  </script>
</body>
</html>";
    }

    // ============================================================
    //  OBS: OVERLAY CARD SOURCE
    // ============================================================
    // clipTitle is null for a user with no clips — the card then omits the clip title row.
    private void ShowTextOverlay(string target, string clipTitle)
    {
        string dataUri = "data:text/html;charset=utf-8," + Uri.EscapeDataString(BuildOverlayHtml(target, clipTitle));
        ObsSetSourceUrl(obsTextSource, dataUri);
        ObsSetVisible(sceneOrGroup, obsTextSource, true);
    }

    private string BuildOverlayHtml(string target, string clipTitle)
    {
        string safeName  = WebUtility.HtmlEncode(target);
        string titleRowHtml = clipTitle == null ? "" : $@"
      <div class=""title-row"">
        <span class=""title-label"">Clip:</span>
        <span class=""title"">{WebUtility.HtmlEncode(clipTitle)}</span>
      </div>";

        string avatarUrl = "";
        if (showAvatar)
        {
            try
            {
                TwitchUserInfoEx userInfo = CPH.TwitchGetExtendedUserInfoByLogin(target);
                avatarUrl = userInfo?.ProfileImageUrl ?? "";
            }
            catch (Exception ex)
            {
                CPH.LogInfo($"[Shoutout] Could not fetch avatar for {target}: {ex.Message}");
            }
        }
        string avatarHtml = (showAvatar && !string.IsNullOrWhiteSpace(avatarUrl))
            ? $@"<img class=""avatar"" src=""{avatarUrl}"" />"
            : "";

        string shoutoutLabelHtml = showShoutoutLabel
            ? $@"<div class=""shoutout-label"">{WebUtility.HtmlEncode(shoutoutLabelText)}</div>"
            : "";

        // Gradient frame wraps the card (padded background trick); falls back to a
        // plain solid left accent bar when this card's gradient border is disabled.
        // This is entirely independent of the clip video's gradient toggle above.
        string wrapperOpen = "", wrapperClose = "", gradientCss = "";
        string cardBorderCss = $"border-left:8px solid {accentColor};";

        if (useGradientCard)
        {
            cardBorderCss = "";
            wrapperOpen = @"<div class=""gradient-frame"">";
            wrapperClose = "</div>";
            gradientCss = $@"
  .gradient-frame {{
    display:inline-flex;
    padding:{gradientBorderWidth}px;
    border-radius:10px;
    background:linear-gradient(270deg, {gradientStops});
    background-size:600% 600%;
    animation:gradientShift {gradientSpeedSeconds}s ease infinite;
    margin:0 0 24px 24px;      /* gap from the bottom-left edge */
    max-width:{cardMaxWidthPx}px;
  }}
  {gradientKeyframesCss}";
        }

        return $@"
<html>
<head>
<style>
  html, body {{
    margin:0; padding:0; background:transparent; overflow:hidden;
    width:100vw; height:100vh;
    display:flex;
    align-items:flex-end;       /* anchor to bottom */
    justify-content:flex-start; /* anchor to left */
  }}
  {gradientCss}
  .card {{
    display:flex;
    align-items:center;
    font-family:{fontFamily};
    background:{bgColor};
    opacity:{bgOpacity};
    {cardBorderCss}
    padding:14px 24px;
    box-sizing:border-box;
    width:100%;
    max-width:{(useGradientCard ? "100%" : $"{cardMaxWidthPx}px")};
    margin:{(useGradientCard ? "0" : "0 0 24px 24px")};
    border-radius:6px;
    overflow:hidden;
  }}
  .avatar {{
    width:{avatarSize}px;
    height:{avatarSize}px;
    border-radius:50%;
    border:3px solid {avatarBorderColor};
    object-fit:cover;
    margin-right:16px;
    flex-shrink:0;
  }}
  .text {{ display:flex; flex-direction:column; justify-content:center; min-width:0; }}
  .shoutout-label {{ color:{shoutoutLabelColor}; font-size:{shoutoutLabelFontSize}; font-weight:700; text-transform:uppercase; letter-spacing:1px; margin-bottom:2px; }}
  .name {{ color:{nameColor}; font-size:{nameFontSize}; font-weight:700; line-height:1.2; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }}
  .title-row {{ display:flex; align-items:baseline; margin-top:4px; min-width:0; }}
  .title-label {{ color:{titleLabelColor}; font-size:calc({titleFontSize} - 3px); font-weight:600; text-transform:uppercase; letter-spacing:0.5px; margin-right:6px; flex-shrink:0; }}
  .title {{ color:{titleColor}; font-size:{titleFontSize}; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; min-width:0; }}
</style>
</head>
<body>
  {wrapperOpen}
  <div class=""card"">
    {avatarHtml}
    <div class=""text"">
      {shoutoutLabelHtml}
      <div class=""name"">{safeName}</div>{titleRowHtml}
    </div>
  </div>
  {wrapperClose}
</body>
</html>";
    }

    // ============================================================
    //  CLEANUP
    // ============================================================
    private void HideSources()
    {
        ObsSetVisible(sceneOrGroup, obsClipSource, false);
        ObsSetSourceUrl(obsClipSource, "about:blank");

        ObsSetVisible(sceneOrGroup, obsTextSource, false);
        ObsSetSourceUrl(obsTextSource, "about:blank");
    }
}