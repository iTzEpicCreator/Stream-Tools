// LiveAnnouncement.cs
// Streamer.bot 1.0.x: posts a "now live" message in chat with your title and game.
// Replaces the StreamElements Live Announcement module.
//
// Add all three triggers to the SAME action. Each one posts only in the chat of the platform that went live:
//   Twitch  > Channel   > Stream Online
//   Kick    > Channel   > Stream Online
//   YouTube > Broadcast > Broadcast Started   (fires once per YouTube broadcast, so horizontal and vertical each get their own post)

using System;

public class CPHInline
{
    // ================= CONFIG =================

    // Message template. Tokens: {user} {game} {title} {platform}
    // Default matches the StreamElements Live Announcement wording.
    private const string MessageTemplate = "{user} is now live! Streaming {game}: {title}";

    private const string DisplayName = "iTzTerryEpic";

    // Used only if a platform gives no game or title
    private const string FallbackGame = "something Epic";
    private const string FallbackTitle = "Come hang out!";

    // Post from the bot account (BakaOwnage) where it's connected, otherwise fall back to your broadcaster account
    private const bool UseBot = true;
    private const bool FallbackToBroadcaster = true;

    // Stops a repeat post if a stream drops and reconnects. 0 = always post
    private static readonly int CooldownMinutes = 30;

    // Chat length limits (YouTube live chat caps messages at 200 characters)
    private const int TwitchMaxLength = 500;
    private const int KickMaxLength = 500;
    private const int YouTubeMaxLength = 200;

    private const string LogPrefix = "[LiveAnnouncement] ";

    // ==========================================

    public bool Execute()
    {
        string platform = GetPlatform();
        if (platform == "")
        {
            CPH.LogWarn(LogPrefix + "Not run from a Twitch, Kick or YouTube go-live trigger. Nothing sent.");
            return true;
        }

        // YouTube can have more than one broadcast live at once (horizontal + vertical), so it's tracked per broadcast
        string youTubeBroadcastId = platform == "YouTube" ? GetArg("broadcast.id", "broadcastId") : "";
        string cooldownKey = "liveAnnounceLast_" + platform + youTubeBroadcastId;

        if (IsOnCooldown(cooldownKey))
        {
            CPH.LogInfo(LogPrefix + platform + " skipped (already posted in the last " + CooldownMinutes + " minutes).");
            return true;
        }

        string title;
        string game;
        GetStreamInfo(platform, out title, out game);

        string message = BuildMessage(platform, title, game);
        SendToPlatform(platform, message, youTubeBroadcastId);
        StartCooldown(cooldownKey);

        CPH.LogInfo(LogPrefix + "Sent to " + platform + ": " + message);
        return true;
    }

    // Which platform fired the trigger: "Twitch", "Kick", "YouTube", or "" for anything else
    private string GetPlatform()
    {
        string source = CPH.GetSource().ToString();
        if (source == "Twitch" || source == "Kick" || source == "YouTube")
            return source;
        return "";
    }

    // Title and game from the trigger first, then your Twitch channel info for anything missing
    private void GetStreamInfo(string platform, out string title, out string game)
    {
        title = "";
        game = "";

        switch (platform)
        {
            case "Twitch":
                // Stream Online gives the game but not the title, so the title comes from channel info below
                game = GetArg("game");
                break;
            case "Kick":
                title = GetArg("title");
                game = GetArg("category.name");
                break;
            case "YouTube":
                // YouTube doesn't share the game, so the game comes from your Twitch category below
                title = GetArg("broadcast.title", "title");
                break;
        }

        if (title == "" || game == "")
            FillFromTwitchChannel(ref title, ref game);

        if (title == "") title = FallbackTitle;
        if (game == "") game = FallbackGame;
    }

    // Fills a blank title or game from the title and category currently set on your Twitch channel
    private void FillFromTwitchChannel(ref string title, ref string game)
    {
        try
        {
            var broadcaster = CPH.TwitchGetBroadcaster();
            if (broadcaster == null) return;

            var info = CPH.TwitchGetExtendedUserInfoById(broadcaster.UserId);
            if (info == null) return;

            if (title == "" && !string.IsNullOrWhiteSpace(info.ChannelTitle)) title = info.ChannelTitle.Trim();
            if (game == "" && !string.IsNullOrWhiteSpace(info.Game)) game = info.Game.Trim();
        }
        catch (Exception ex)
        {
            CPH.LogWarn(LogPrefix + "Couldn't read Twitch channel info: " + ex.Message);
        }
    }

    // Returns the first argument that exists and isn't blank
    private string GetArg(params string[] names)
    {
        foreach (string name in names)
        {
            string value;
            if (CPH.TryGetArg(name, out value) && !string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }
        return "";
    }

    private string BuildMessage(string platform, string title, string game)
    {
        // {title} goes last so text inside your title is never treated as a token
        string message = MessageTemplate
            .Replace("{user}", DisplayName)
            .Replace("{platform}", platform)
            .Replace("{game}", game)
            .Replace("{title}", title);

        return TrimToLimit(message, GetMaxLength(platform));
    }

    private int GetMaxLength(string platform)
    {
        if (platform == "YouTube") return YouTubeMaxLength;
        if (platform == "Kick") return KickMaxLength;
        return TwitchMaxLength;
    }

    // Shortens long messages to the platform limit so the platform doesn't reject them
    private string TrimToLimit(string message, int maxLength)
    {
        if (message.Length <= maxLength) return message;

        int cut = maxLength - 3;
        if (char.IsHighSurrogate(message[cut - 1])) cut--; // don't split an emoji in half
        return message.Substring(0, cut).TrimEnd() + "...";
    }

    private void SendToPlatform(string platform, string message, string youTubeBroadcastId)
    {
        switch (platform)
        {
            case "Twitch":
                CPH.SendMessage(message, UseBot, FallbackToBroadcaster);
                break;
            case "Kick":
                CPH.SendKickMessage(message, UseBot, FallbackToBroadcaster);
                break;
            case "YouTube":
                // Post into the chat of the broadcast that just started; if no id came through, use the latest one
                if (youTubeBroadcastId != "")
                    CPH.SendYouTubeMessage(message, UseBot, broadcastId: youTubeBroadcastId);
                else
                    CPH.SendYouTubeMessageToLatestMonitored(message, UseBot);
                break;
        }
    }

    private bool IsOnCooldown(string key)
    {
        if (CooldownMinutes <= 0) return false;

        long lastTicks = CPH.GetGlobalVar<long>(key, false);
        if (lastTicks <= 0) return false;

        TimeSpan sinceLast = DateTime.UtcNow - new DateTime(lastTicks, DateTimeKind.Utc);
        return sinceLast < TimeSpan.FromMinutes(CooldownMinutes);
    }

    private void StartCooldown(string key)
    {
        // Not persisted, so it clears when Streamer.bot closes
        CPH.SetGlobalVar(key, DateTime.UtcNow.Ticks, false);
    }
}
