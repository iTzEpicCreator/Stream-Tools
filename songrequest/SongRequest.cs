using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    // ---- Config ----
    private const string SrCommand    = "!sr";
    private const string SkipCommand  = "!skip";        // set to Mods/Broadcaster in command permissions
    private const string ClearCommand = "!clearsongs";  // set to Mods/Broadcaster in command permissions
    private const string PauseCommand  = "!pause";      // set to Mods/Broadcaster in command permissions
    private const string ResumeCommand = "!resume";     // set to Mods/Broadcaster in command permissions
    private const string QueueCommand  = "!queue";      // everyone
    private const string RemoveCommand = "!remove";     // everyone: own requests only, mods can remove any
    private const string HelpCommand   = "!src";        // everyone: explains how song requests work
    private const string NextCommand     = "!next";     // mods: same as !skip
    private const string PreviousCommand = "!previous"; // mods: replays the last song
    private const string RestartCommand  = "!restart";  // mods: current song from the start

    // Commands only the broadcaster and mods can use (checked here as well as in Streamer.bot)
    private static readonly string[] ModCommands =
        { SkipCommand, NextCommand, PreviousCommand, RestartCommand, ClearCommand, PauseCommand, ResumeCommand };
    private const string WsSource     = "songrequest";  // tag the OBS page listens for

    // Subs, VIPs, mods and the broadcaster can use !sr directly. Everyone else on Twitch uses the channel points reward.
    private const bool RestrictSrToModsVips = true;
    // Platforms with no channel points, where everyone can still use !sr (remove one to restrict it too)
    private static readonly string[] OpenPlatforms = { "youtube", "kick" };
    private const string RewardName = "Song Request"; // only used in the chat reply below

    // Song length limit. The broadcaster skips it; everyone else is refused with a chat message.
    private const int  MaxDurationSec           = 300;   // 600 = 10 minutes, 0 = no limit
    private const bool BroadcasterBypassesLimit = true;

    // !queue reply size. YouTube chat cuts messages at 200 characters, so keep these small.
    private const int QueueListMax   = 4;   // songs listed before "+N more"
    private const int TitleMaxLength = 28;  // longer titles are shortened with "..."

    // The player page keeps these up to date so !queue and !remove know what's queued
    private const string QueueVar   = "songRequestQueue";
    private const string CurrentVar = "songRequestCurrent";
    private const string HistoryVar = "songRequestHistoryCount";

    private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };

    // Matches watch?v=, youtu.be/, shorts/, embed/, live/ and music.youtube.com links
    private static readonly Regex VideoIdRegex = new Regex(
        @"(?:youtube\.com/(?:watch\?(?:[^#]*&)?v=|shorts/|embed/|live/)|youtu\.be/)([A-Za-z0-9_-]{11})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Song length as it appears in the YouTube watch page
    private static readonly Regex LengthRegex = new Regex(@"""lengthSeconds"":""(\d+)""", RegexOptions.Compiled);

    public bool Execute()
    {
        // The player page reports its queue after every change (sent via WebSocket DoAction)
        if (GetArg("srSync") == "1")
        {
            CPH.SetGlobalVar(QueueVar, GetArg("srQueue"), false);
            CPH.SetGlobalVar(CurrentVar, GetArg("srCurrent"), false);
            CPH.SetGlobalVar(HistoryVar, GetArg("srHistoryCount"), false);
            return true;
        }

        string input = GetArg("rawInput").Trim();
        string user  = GetArg("user");

        // Channel points redemption: the viewer's text is just the link
        if (CPH.TryGetArg("rewardId", out string rewardId) && !string.IsNullOrEmpty(rewardId))
            return HandleRedeem(user, input, rewardId);

        string command = GetArg("command").ToLowerInvariant();
        if (Array.IndexOf(ModCommands, command) >= 0 && !IsMod())
        {
            Reply($"@{user} {command} is for mods only.");
            return false;
        }

        switch (command)
        {
            case SrCommand:
                if (!CanUseSrCommand())
                {
                    Reply($"@{user} !sr is for subs, VIPs and mods. Use the \"{RewardName}\" channel points reward instead.");
                    return false;
                }
                return HandleRequest(user, input);
            case SkipCommand:
            case NextCommand:
                Broadcast(new JObject { ["cmd"] = "skip" });
                Reply("Song skipped.");
                return true;
            case PreviousCommand:
                if (!int.TryParse(CPH.GetGlobalVar<string>(HistoryVar, false), out int played) || played < 1)
                {
                    Reply($"@{user} there's no previous song to go back to.");
                    return false;
                }
                Broadcast(new JObject { ["cmd"] = "previous" });
                Reply("Playing the previous song.");
                return true;
            case RestartCommand:
                Broadcast(new JObject { ["cmd"] = "restart" });
                Reply("Restarting the song.");
                return true;
            case ClearCommand:
                Broadcast(new JObject { ["cmd"] = "clear" });
                Reply("Song queue cleared.");
                return true;
            case PauseCommand:
                Broadcast(new JObject { ["cmd"] = "pause" });
                Reply("Song paused. Type !resume to carry on.");
                return true;
            case ResumeCommand:
                Broadcast(new JObject { ["cmd"] = "resume" });
                Reply("Song resumed.");
                return true;
            case QueueCommand:
                ShowQueue();
                return true;
            case RemoveCommand:
                return HandleRemove(user, input);
            case HelpCommand:
                ShowHelp();
                return true;
        }
        return false;
    }

    // !src: explains song requests, worded for the platform it was asked on
    private void ShowHelp()
    {
        string source = GetArg("commandSource").ToLowerInvariant();
        bool srOpenHere = !RestrictSrToModsVips || Array.IndexOf(OpenPlatforms, source) >= 0;
        string limit = MaxDurationSec > 0 ? $" Max length {FormatTime(MaxDurationSec)} per song." : "";

        var lines = new List<string>();
        if (srOpenHere)
            lines.Add($"Song requests: type !sr followed by a YouTube link.{limit}");
        else
            lines.Add($"Song requests: subs, VIPs and mods type !sr followed by a YouTube link. Everyone else, redeem the \"{RewardName}\" channel points reward and paste the link.{limit}");
        lines.Add("!queue shows what's playing and up next. !remove <number> takes out your own request (use the number from !queue).");
        lines.Add("Mods: !next, !previous, !restart, !pause, !resume, !clearsongs");

        // Twitch and Kick allow long messages, YouTube cuts at 200 characters
        int maxLength = source == "youtube" ? 200 : 500;
        string chunk = "";
        foreach (string line in lines)
        {
            if (chunk.Length > 0 && chunk.Length + 3 + line.Length > maxLength)
            {
                Reply(chunk);
                chunk = "";
            }
            chunk = chunk.Length == 0 ? line : chunk + " | " + line;
        }
        if (chunk.Length > 0) Reply(chunk);
    }

    // Lists what's playing and what's next, numbered for !remove
    private void ShowQueue()
    {
        JArray queue = LoadQueue();
        JObject current = LoadCurrent();
        if (current == null && queue.Count == 0)
        {
            Reply("The song queue is empty.");
            return;
        }

        var parts = new List<string>();
        if (current != null) parts.Add($"Now: {Shorten((string)current["title"])} ({current["user"]})");

        int shown = Math.Min(queue.Count, QueueListMax);
        for (int i = 0; i < shown; i++)
            parts.Add($"{i + 1}. {Shorten((string)queue[i]["title"])} ({queue[i]["user"]})");
        if (queue.Count > shown) parts.Add($"+{queue.Count - shown} more");
        if (queue.Count == 0) parts.Add("Nothing up next");

        Reply(string.Join(" | ", parts));
    }

    // !remove <number>: viewers can remove their own requests, mods can remove any
    private bool HandleRemove(string user, string input)
    {
        if (!int.TryParse(input.TrimStart('#'), out int number))
        {
            Reply($"@{user} usage: !remove <number>. Type !queue to see the numbers.");
            return false;
        }

        JArray queue = LoadQueue();
        if (number < 1 || number > queue.Count)
        {
            Reply($"@{user} there's no song #{number} in the queue.");
            return false;
        }

        JObject song = (JObject)queue[number - 1];
        bool ownRequest = string.Equals((string)song["user"], user, StringComparison.OrdinalIgnoreCase);
        if (!ownRequest && !IsMod())
        {
            Reply($"@{user} you can only remove your own requests.");
            return false;
        }

        Broadcast(new JObject { ["cmd"] = "remove", ["index"] = number - 1, ["id"] = (string)song["id"] });

        // Update the stored copy straight away so a quick second !remove uses the right numbers
        queue.RemoveAt(number - 1);
        CPH.SetGlobalVar(QueueVar, queue.ToString(Formatting.None), false);

        Reply($"@{user} removed #{number}: {song["title"]}");
        return true;
    }

    private JArray LoadQueue()
    {
        try { return JArray.Parse(CPH.GetGlobalVar<string>(QueueVar, false) ?? "[]"); }
        catch { return new JArray(); }
    }

    private JObject LoadCurrent()
    {
        try
        {
            string json = CPH.GetGlobalVar<string>(CurrentVar, false);
            return string.IsNullOrEmpty(json) ? null : JObject.Parse(json);
        }
        catch { return null; }
    }

    private string Shorten(string text)
    {
        if (string.IsNullOrEmpty(text)) return "?";
        return text.Length <= TitleMaxLength ? text : text.Substring(0, TitleMaxLength - 3).TrimEnd() + "...";
    }

    // Complete the redemption if the song was added, refund the points if it wasn't
    private bool HandleRedeem(string user, string input, string rewardId)
    {
        string redemptionId = GetArg("redemptionId");
        bool added = HandleRequest(user, input);

        if (added) CPH.TwitchRedemptionFulfill(rewardId, redemptionId);
        else
        {
            CPH.TwitchRedemptionCancel(rewardId, redemptionId);
            Reply($"@{user} your points have been refunded.");
        }
        return added;
    }

    private bool CanUseSrCommand()
    {
        if (!RestrictSrToModsVips) return true;
        if (Array.IndexOf(OpenPlatforms, GetArg("commandSource").ToLowerInvariant()) >= 0) return true;

        return IsBroadcaster() || GetBool("isModerator") || GetBool("isVip") || GetBool("isSubscribed");
    }

    // Validate link, confirm the video is embeddable, send it to the OBS player
    private bool HandleRequest(string user, string input)
    {
        string id = ExtractVideoId(input);
        if (id == null)
        {
            Reply($"@{user} that's not a YouTube link. Example: https://youtu.be/xxxxxxxxxxx");
            return false;
        }

        JObject info = FetchVideoInfo(id);
        if (info == null)
        {
            Reply($"@{user} that video can't be played (private, removed, or embedding disabled).");
            return false;
        }

        string title = (string)info["title"] ?? id;
        bool bypass = BroadcasterBypassesLimit && IsBroadcaster();
        int limit = bypass ? 0 : MaxDurationSec;

        if (limit > 0 && !PassesLengthCheck(user, id, limit)) return false;

        Broadcast(new JObject { ["cmd"] = "add", ["id"] = id, ["title"] = title, ["user"] = user, ["maxSec"] = limit });
        Reply($"@{user} added: {title}");
        return true;
    }

    // Refuse songs over the limit and live streams. If the length can't be read, let it through
    // and the player page still enforces the limit as a backup.
    private bool PassesLengthCheck(string user, string id, int limit)
    {
        int? length = FetchDurationSec(id);
        if (length == null) return true;

        if (length == 0)
        {
            Reply($"@{user} live streams can't be requested.");
            return false;
        }
        if (length > limit)
        {
            Reply($"@{user} that song is {FormatTime(length.Value)} long. The limit is {FormatTime(limit)}.");
            return false;
        }
        return true;
    }

    // Reads the length from the YouTube watch page (no API key needed)
    private int? FetchDurationSec(string id)
    {
        try
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "https://www.youtube.com/watch?v=" + id + "&hl=en");
            req.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36");
            req.Headers.Add("Accept-Language", "en-GB,en;q=0.9");
            req.Headers.Add("Cookie", "SOCS=CAI; CONSENT=YES+1"); // skips the UK/EU cookie consent page
            string html = Http.SendAsync(req).GetAwaiter().GetResult().Content.ReadAsStringAsync().GetAwaiter().GetResult();

            Match m = LengthRegex.Match(html);
            return m.Success ? int.Parse(m.Groups[1].Value) : (int?)null;
        }
        catch (Exception ex)
        {
            CPH.LogWarn("[SongRequest] length lookup failed: " + ex.Message);
            return null;
        }
    }

    private string FormatTime(int seconds)
    {
        TimeSpan t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }

    private string ExtractVideoId(string input)
    {
        if (string.IsNullOrEmpty(input)) return null;
        Match m = VideoIdRegex.Match(input);
        return m.Success ? m.Groups[1].Value : null;
    }

    // YouTube oEmbed: no API key needed, returns 401/404 for blocked or missing videos
    private JObject FetchVideoInfo(string id)
    {
        try
        {
            string watchUrl = "https://www.youtube.com/watch?v=" + id;
            string url = "https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(watchUrl);
            HttpResponseMessage res = Http.GetAsync(url).GetAwaiter().GetResult();
            if (!res.IsSuccessStatusCode) return null;
            return JObject.Parse(res.Content.ReadAsStringAsync().GetAwaiter().GetResult());
        }
        catch (Exception ex)
        {
            CPH.LogWarn("[SongRequest] oEmbed lookup failed: " + ex.Message);
            return null;
        }
    }

    // Sends JSON to every client on the Streamer.bot WebSocket server (the OBS page)
    private void Broadcast(JObject payload)
    {
        payload["source"] = WsSource;
        CPH.WebsocketBroadcastJson(payload.ToString(Formatting.None));
    }

    // Reply on the platform the command came from
    private void Reply(string message)
    {
        switch (GetArg("commandSource").ToLowerInvariant())
        {
            case "youtube": CPH.SendYouTubeMessage(message); break;
            case "kick":    CPH.SendKickMessage(message); break;    // needs Streamer.bot 1.0.0 or newer
            default:        CPH.SendMessage(message); break; // Twitch
        }
    }

    private bool IsMod()
    {
        return IsBroadcaster() || GetBool("isModerator");
    }

    private bool IsBroadcaster()
    {
        string userId = GetArg("userId");
        return userId != "" && userId == GetArg("broadcastUserId");
    }

    private bool GetBool(string name)
    {
        return CPH.TryGetArg(name, out object value) && value != null && bool.TryParse(value.ToString(), out bool b) && b;
    }

    private string GetArg(string name)
    {
        return CPH.TryGetArg(name, out string value) && value != null ? value : "";
    }
}