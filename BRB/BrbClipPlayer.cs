using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Twitch.Common.Models.Api;

/*
 * BRB Clip Reel — Streamer.bot "Execute C# Code" action
 * -------------------------------------------------------
 * Trigger this from an OBS "Scene Changed" trigger, condition: new scene ==
 * your BRB/Be Right Back scene name. See LoadConfig() -> brbSceneName.
 *
 * What it does:
 *   1. Pulls a pool of your OWN channel's clips (and optionally Highlights)
 *   2. Plays a random one — full length, no trim, by default — in an OBS
 *      Browser Source, with the same animated gradient border as the
 *      shoutout script
 *   3. Keeps picking and playing another random one, back-to-back, for as
 *      long as you stay on the BRB scene
 *   4. The moment you switch to any other scene, OBS itself hides this
 *      source automatically (scenes are mutually exclusive) — this script
 *      just stops queueing new clips and tidies up
 *
 * There's no text/name card here — just the clip, per your call. Clips play
 * with real audio via a direct video file (same technique as the shoutout
 * script). Highlights are full VODs, which Twitch only serves as HLS
 * streams — those play via the hls.js library loaded from a CDN, which is
 * why that path is flagged as more experimental and off by default.
 *
 * SETUP — every setting lives in LoadConfig() below.
 */

public class CPHInline
{
    // ============================================================
    //  CONFIG
    // ============================================================
    private string obsScene, obsClipSource, groupName, sceneOrGroup, brbSceneName, parentDomain;
    private int fallbackSeconds, bufferSeconds, maxClipSeconds;
    private bool includeClips, includeHighlights;
    private int clipsToConsider, highlightsToConsider;

    private bool enableClipGradientBorder;
    private int gradientBorderWidth;
    private double gradientSpeedSeconds;
    private string[] gradientColors;
    private bool useGradientClip;
    private string gradientStops, gradientKeyframesCss;

    // A single playable item — either one of your clips, or one of your
    // Highlights — normalized so the playback loop doesn't care which.
    private class PlayableItem
    {
        public bool IsHighlight;
        public string Id;
        public string Title;
        public double DurationSeconds;
    }

    // ============================================================
    //  ENTRY POINT
    // ============================================================
    public bool Execute()
    {
        LoadConfig();

        TwitchUserInfo me = CPH.TwitchGetBroadcaster();
        if (me == null)
        {
            CPH.LogInfo("[BrbPlayer] Could not resolve your own broadcaster info.");
            return false;
        }

        List<PlayableItem> pool = BuildPool(me);
        if (pool.Count == 0)
        {
            CPH.LogInfo("[BrbPlayer] No clips/highlights found to play — check includeClips/includeHighlights in LoadConfig().");
            return false;
        }

        CPH.LogInfo($"[BrbPlayer] Starting BRB reel with {pool.Count} item(s).");
        var rnd = new Random();
        bool firstItem = true;

        while (IsOnBrbScene())
        {
            PlayableItem item = pool[rnd.Next(pool.Count)];
            string videoUrl = item.IsHighlight ? GetHighlightVideoUrl(item.Id) : GetClipVideoUrl(item.Id);

            ShowClip(item, videoUrl);
            if (firstItem)
            {
                ObsSetVisible(sceneOrGroup, obsClipSource, true);
                firstItem = false;
            }

            CPH.LogInfo($"[BrbPlayer] Playing {(item.IsHighlight ? "highlight" : "clip")} '{item.Title}' ({item.DurationSeconds}s).");
            Thread.Sleep((GetWaitSeconds(item.DurationSeconds) + bufferSeconds) * 1000);
        }

        ObsSetVisible(sceneOrGroup, obsClipSource, false);
        ObsSetSourceUrl(obsClipSource, "about:blank");
        CPH.LogInfo("[BrbPlayer] Left the BRB scene, stopping the reel.");
        return true;
    }

    // ============================================================
    //  CONFIG — everything you'd want to tweak lives here.
    // ============================================================
    private void LoadConfig()
    {
        // ------------------------------------------------------
        // 1) OBS TARGETS
        // ------------------------------------------------------
        obsScene      = "Be Right Back";   // the scene this whole thing lives in / triggers from
        obsClipSource = "BrbClip";         // Browser Source that plays the clip
        parentDomain  = "localhost";       // only used by the rare embed-fallback path

        // If BrbClip sits inside an OBS Group, put the group's name here instead —
        // same as the shoutout script. Leave blank ("") if it's directly on the scene.
        groupName    = "";
        sceneOrGroup = string.IsNullOrWhiteSpace(groupName) ? obsScene : groupName;

        // Must exactly match the scene name your OBS "Scene Changed" trigger fires on.
        brbSceneName = "Be Right Back";

        // ------------------------------------------------------
        // 2) TIMING
        // ------------------------------------------------------
        fallbackSeconds = 30;   // used only if an item has no duration info
        bufferSeconds   = 2;    // gap between clips in the reel
        maxClipSeconds  = 0;    // 0 = no trim limit — full clip always plays, as requested

        // ------------------------------------------------------
        // 3) CONTENT SOURCE
        // ------------------------------------------------------
        includeClips      = true;    // viewer/mod-created Clips — on by default
        includeHighlights  = false;  // your curated Highlights (full VODs) — off by default, more experimental (see file header)
        clipsToConsider    = 30;     // pool size to pick randomly from
        highlightsToConsider = 20;

        // ------------------------------------------------------
        // 4) ANIMATED GRADIENT BORDER — same look as the shoutout script
        // ------------------------------------------------------
        enableClipGradientBorder = true;
        gradientBorderWidth      = 4;
        gradientSpeedSeconds     = 6;
        gradientColors = new[]
        {
            "#FF0000", "#FF9900", "#FFEE00", "#33FF00", "#00FFEE", "#0033FF", "#CC00FF"
        };

        // ---- Derived values, don't edit below this line ----
        useGradientClip = enableClipGradientBorder && gradientColors.Length > 0;
        gradientStops = string.Join(", ", gradientColors) +
            (gradientColors.Length > 0 ? $", {gradientColors[0]}" : "");
        gradientKeyframesCss = @"
  @keyframes gradientShift {
    0%   { background-position:0% 50%; }
    50%  { background-position:100% 50%; }
    100% { background-position:0% 50%; }
  }";
    }

    // ============================================================
    //  SCENE STATE
    // ============================================================
    private bool IsOnBrbScene()
    {
        string current = CPH.ObsGetCurrentScene();
        return string.Equals(current, brbSceneName, StringComparison.OrdinalIgnoreCase);
    }

    // ============================================================
    //  BUILD THE POOL (your own channel's clips + optionally highlights)
    // ============================================================
    private List<PlayableItem> BuildPool(TwitchUserInfo me)
    {
        var pool = new List<PlayableItem>();

        if (includeClips)
        {
            List<ClipData> clips = CPH.GetClipsForUser(me.UserLogin, clipsToConsider, null);
            if (clips != null)
            {
                foreach (ClipData c in clips)
                    pool.Add(new PlayableItem { IsHighlight = false, Id = c.Id, Title = c.Title, DurationSeconds = c.Duration });
            }
        }

        if (includeHighlights)
        {
            foreach (var h in FetchHighlights(me.UserId, highlightsToConsider))
                pool.Add(new PlayableItem { IsHighlight = true, Id = h.Id, Title = h.Title, DurationSeconds = h.DurationSeconds });
        }

        return pool;
    }

    private class HighlightInfo { public string Id; public string Title; public double DurationSeconds; }

    private List<HighlightInfo> FetchHighlights(string userId, int count)
    {
        var results = new List<HighlightInfo>();
        try
        {
            using (var http = new HttpClient())
            {
                http.DefaultRequestHeaders.Add("Client-Id", CPH.TwitchClientId);
                http.DefaultRequestHeaders.Add("Authorization", "Bearer " + CPH.TwitchOAuthToken);

                string url = $"https://api.twitch.tv/helix/videos?user_id={userId}&type=highlight&first={count}";
                HttpResponseMessage response = http.GetAsync(url).GetAwaiter().GetResult();
                string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

                // Twitch's Get Videos response lists id, then title, then duration
                // (as text like "1h2m3s") in that order for each video object.
                MatchCollection matches = Regex.Matches(body,
                    "\"id\"\\s*:\\s*\"(?<id>[^\"]+)\".*?\"title\"\\s*:\\s*\"(?<title>(?:[^\"\\\\]|\\\\.)*)\".*?\"duration\"\\s*:\\s*\"(?<duration>[^\"]+)\"",
                    RegexOptions.Singleline);

                foreach (Match m in matches)
                {
                    results.Add(new HighlightInfo
                    {
                        Id = m.Groups["id"].Value,
                        Title = Regex.Unescape(m.Groups["title"].Value),
                        DurationSeconds = ParseTwitchDuration(m.Groups["duration"].Value)
                    });
                }

                if (results.Count == 0)
                    CPH.LogInfo($"[BrbPlayer] No highlights found (or Get Videos call failed). Raw response: {body}");
            }
        }
        catch (Exception ex)
        {
            CPH.LogInfo($"[BrbPlayer] Fetching highlights failed: {ex.Message}");
        }
        return results;
    }

    // Twitch formats video duration like "1h2m3s", "5m10s", or "45s".
    private static double ParseTwitchDuration(string s)
    {
        Match m = Regex.Match(s ?? "", @"^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s)?$");
        if (!m.Success) return 0;
        int h = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0;
        int min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
        int sec = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
        return h * 3600 + min * 60 + sec;
    }

    private int GetWaitSeconds(double durationSeconds)
    {
        int wait = durationSeconds > 0 ? (int)Math.Ceiling(durationSeconds) : fallbackSeconds;
        if (maxClipSeconds > 0 && wait > maxClipSeconds) wait = maxClipSeconds;
        return wait;
    }

    // ============================================================
    //  OBS RAW HELPERS (same as the shoutout script — work whether
    //  sceneOrGroup is an actual scene or a group)
    // ============================================================
    private void ObsSetSourceUrl(string sourceName, string url)
    {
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
            CPH.LogInfo($"[BrbPlayer] Could not find '{sourceName}' inside '{sceneOrGroupName}'. Check the names in LoadConfig() match OBS exactly. Response: {idResponse}");
            return;
        }

        string visPayload = "{\"sceneName\":\"" + JsonEscape(sceneOrGroupName) + "\",\"sceneItemId\":" + itemId.Value +
            ",\"sceneItemEnabled\":" + (visible ? "true" : "false") + "}";
        CPH.ObsSendRaw("SetSceneItemEnabled", visPayload);
    }

    private static string JsonEscape(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    // ============================================================
    //  CLIP VIDEO URL (viewer-created Clips) — same self-healing GQL
    //  lookup as the shoutout script: fast hash-based request first,
    //  falls back to the full query text if Twitch rejects the hash.
    // ============================================================
    private string GetClipVideoUrl(string clipId)
    {
        string body = RunGqlQuery(BuildPersistedClipQueryPayload(clipId));
        if (body != null && body.Contains("PersistedQueryNotFound"))
        {
            CPH.LogInfo($"[BrbPlayer] Persisted query hash was rejected for clip '{clipId}', retrying with full query text.");
            body = RunGqlQuery(BuildFullClipQueryPayload(clipId));
        }
        return ParseSignedVideoUrlFromGql(body);
    }

    private static string BuildPersistedClipQueryPayload(string slug) =>
        "[{\"operationName\":\"VideoAccessToken_Clip\"," +
        "\"variables\":{\"slug\":\"" + slug + "\"}," +
        "\"extensions\":{\"persistedQuery\":{\"version\":1," +
        "\"sha256Hash\":\"36b89d2507fce29e5ca551df756d27c1cfe079e2609642b4390aa4c35796eb11\"}}}]";

    private static string BuildFullClipQueryPayload(string slug) =>
        "[{\"operationName\":\"VideoAccessToken_Clip\"," +
        "\"variables\":{\"slug\":\"" + slug + "\"}," +
        "\"query\":\"query VideoAccessToken_Clip($slug: ID!) { clip(slug: $slug) { " +
        "playbackAccessToken(params: {platform: \\\"web\\\", playerBackend: \\\"mediaplayer\\\", playerType: \\\"embed\\\"}) " +
        "{ signature value } videoQualities { sourceURL } } }\"}]";

    private string ParseSignedVideoUrlFromGql(string body)
    {
        string signature = ExtractJsonString(body, "signature");
        string value = ExtractJsonString(body, "value");
        string sourceUrl = ExtractJsonString(body, "sourceURL");
        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(sourceUrl))
        {
            CPH.LogInfo($"[BrbPlayer] GQL response missing expected fields. Raw response: {body}");
            return null;
        }
        return $"{sourceUrl}?sig={signature}&token={Uri.EscapeDataString(value)}";
    }

    // ============================================================
    //  HIGHLIGHT VIDEO URL (full VODs) — Twitch only serves these as
    //  HLS streams, so this resolves an HLS (.m3u8) URL, not a plain
    //  video file. Played in the browser via hls.js — see BuildVideoHtml.
    // ============================================================
    private string GetHighlightVideoUrl(string vodId)
    {
        string body = RunGqlQuery(BuildHighlightQueryPayload(vodId));
        string signature = ExtractJsonString(body, "signature");
        string value = ExtractJsonString(body, "value");

        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(value))
        {
            CPH.LogInfo($"[BrbPlayer] Could not get a playback token for highlight '{vodId}'. Raw response: {body}");
            return null;
        }

        return $"https://usher.ttvnw.net/vod/{vodId}.m3u8?nauth={Uri.EscapeDataString(value)}&nauthsig={signature}&allow_source=true&player=twitchweb";
    }

    private static string BuildHighlightQueryPayload(string vodId) =>
        "[{\"operationName\":\"VideoPlaybackAccessToken\"," +
        "\"variables\":{\"id\":\"" + vodId + "\"}," +
        "\"query\":\"query VideoPlaybackAccessToken($id: ID!) { videoPlaybackAccessToken(id: $id, params: {platform: \\\"web\\\", playerBackend: \\\"mediaplayer\\\", playerType: \\\"embed\\\"}) { signature value } }\"}]";

    private string RunGqlQuery(string payload)
    {
        try
        {
            using (var http = new HttpClient())
            {
                http.DefaultRequestHeaders.Add("Client-Id", "kimne78kx3ncx6brgo4mv6wki5h1ko");
                var content = new StringContent(payload, Encoding.UTF8, "application/json");
                HttpResponseMessage response = http.PostAsync("https://gql.twitch.tv/gql", content).GetAwaiter().GetResult();
                return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            CPH.LogInfo($"[BrbPlayer] Public GQL query failed: {ex.Message}");
            return null;
        }
    }

    private static string ExtractJsonString(string json, string key)
    {
        Match m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"(.*?)(?<!\\\\)\"");
        if (!m.Success) return null;
        return m.Groups[1].Value.Replace("\\/", "/").Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    // ============================================================
    //  OBS: SHOW THE CLIP
    // ============================================================
    private void ShowClip(PlayableItem item, string videoUrl)
    {
        if (string.IsNullOrWhiteSpace(videoUrl))
        {
            CPH.LogInfo($"[BrbPlayer] Could not resolve a playable URL for '{item.Title}' — skipping it this round.");
            return;
        }

        string html = item.IsHighlight ? BuildHlsVideoHtml(videoUrl) : BuildDirectVideoHtml(videoUrl);
        string dataUri = "data:text/html;charset=utf-8," + Uri.EscapeDataString(html);
        ObsSetSourceUrl(obsClipSource, dataUri);
    }

    // Shared frame CSS/markup for the animated gradient border, used by both
    // playback modes below so Clips and Highlights look identical on screen.
    private string BuildFrameCss()
    {
        return useGradientClip ? $@"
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
    }

    // Direct video file playback — used for Clips, matches the shoutout script exactly.
    private string BuildDirectVideoHtml(string videoUrl)
    {
        string openTag  = useGradientClip ? @"<div class=""video-frame"">" : "";
        string closeTag = useGradientClip ? "</div>" : "";

        return $@"
<html>
<head>
<style>
  html, body {{ margin:0; padding:0; background:black; overflow:hidden; width:100vw; height:100vh; }}
  video {{ width:100%; height:100%; object-fit:contain; display:block; background:black; }}
  {BuildFrameCss()}
</style>
</head>
<body>
  {openTag}
  <video id=""clipVideo"" src=""{videoUrl}"" autoplay playsinline></video>
  {closeTag}
  <script>
    var v = document.getElementById('clipVideo');
    v.muted = false;
    v.volume = 1.0;
    v.play().catch(function(e) {{ console.log('play() blocked:', e); }});
  </script>
</body>
</html>";
    }

    // HLS playback via hls.js — used for Highlights, since Twitch only serves
    // VODs as HLS streams (.m3u8), which OBS's browser engine can't play
    // natively the way it can a plain .mp4.
    private string BuildHlsVideoHtml(string m3u8Url)
    {
        string openTag  = useGradientClip ? @"<div class=""video-frame"">" : "";
        string closeTag = useGradientClip ? "</div>" : "";

        return $@"
<html>
<head>
<style>
  html, body {{ margin:0; padding:0; background:black; overflow:hidden; width:100vw; height:100vh; }}
  video {{ width:100%; height:100%; object-fit:contain; display:block; background:black; }}
  {BuildFrameCss()}
</style>
</head>
<body>
  {openTag}
  <video id=""clipVideo"" autoplay playsinline></video>
  {closeTag}
  <script src=""https://cdn.jsdelivr.net/npm/hls.js@1/dist/hls.min.js""></script>
  <script>
    var video = document.getElementById('clipVideo');
    var src = ""{m3u8Url}"";
    function startPlayback() {{
      video.muted = false;
      video.volume = 1.0;
      video.play().catch(function(e) {{ console.log('play() blocked:', e); }});
    }}
    if (window.Hls && Hls.isSupported()) {{
      var hls = new Hls();
      hls.loadSource(src);
      hls.attachMedia(video);
      hls.on(Hls.Events.MANIFEST_PARSED, startPlayback);
    }} else if (video.canPlayType('application/vnd.apple.mpegurl')) {{
      video.src = src;
      startPlayback();
    }}
  </script>
</body>
</html>";
    }
}
