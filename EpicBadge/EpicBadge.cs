using System;

// Epic Badges: counters for the Epic Badge and Epic Prestige Badge Twitch redeems
// Triggers: Reward Redemption (Epic Badge), Reward Redemption (Epic Prestige Badge),
//           optional Command (!badges, Twitch source only) for viewers to check their stats
public class CPHInline
{
    // ===== CONFIG =====
    // Branding: the names chat sees in every message. Change these to your own.
    private const string BadgeName         = "Epic Badge";          // the everyday badge ("s" is added for more than one)
    private const string PrestigeName      = "Epic Prestige Badge"; // the badge one viewer holds at a time
    private const string PrestigeShortName = "Prestige Badge";      // shorter name used in counts, e.g. "their 3rd Prestige Badge"

    // Reward names must match the Twitch rewards (case doesn't matter). Same as the names above unless you change them here.
    private const string BadgeRewardName    = BadgeName;
    private const string PrestigeRewardName = PrestigeName;

    // Chat output
    private const bool   SendAsBot              = true;     // false = send as broadcaster
    private const bool   PrestigeAsAnnouncement = true;     // Twitch /announce for prestige (bot must be a mod, falls back to normal message)
    private const string AnnouncementColour     = "purple"; // blue, green, orange, purple, primary

    // Persisted variable names (visible in Streamer.bot > Variables for manual edits/resets)
    private const string VarBadgeUser      = "epicBadgeCount";        // per user
    private const string VarPrestigeUser   = "epicPrestigeCount";     // per user
    private const string VarBadgeTotal     = "epicBadgeTotal";        // global
    private const string VarPrestigeTotal  = "epicPrestigeTotal";     // global
    private const string VarHolderId       = "epicPrestigeHolderId";  // global, current holder
    private const string VarHolderName     = "epicPrestigeHolderName";
    private const string VarStreak         = "epicPrestigeStreak";    // current holder's streak
    private const string VarBestStreak     = "epicPrestigeBestStreak";
    private const string VarBestStreakName = "epicPrestigeBestStreakName";

    public bool Execute()
    {
        CPH.TryGetArg("userId", out string userId);
        CPH.TryGetArg("user", out string user);
        if (string.IsNullOrEmpty(userId)) return false;

        // Reward redemption
        if (CPH.TryGetArg("rewardName", out string rewardName))
        {
            if (Matches(rewardName, BadgeRewardName))         HandleBadge(userId, user);
            else if (Matches(rewardName, PrestigeRewardName)) HandlePrestige(userId, user);
            return true;
        }

        // Command trigger (!badges)
        if (CPH.TryGetArg("command", out string command))
            ShowStats(userId, user);

        return true;
    }

    // ===== EPIC BADGE =====
    private void HandleBadge(string userId, string user)
    {
        int mine  = IncrementUser(userId, VarBadgeUser);
        int total = IncrementGlobal(VarBadgeTotal);

        string msg = mine == 1
            ? $"✨ @{user} just claimed their first {BadgeName}! Great to have you here 💜 ({total} {BadgeName}s claimed overall)"
            : $"✨ @{user} has claimed their {Ordinal(mine)} {BadgeName}! Great to see you again 💜 ({total} {BadgeName}s claimed overall)";

        Say(msg);
    }

    // ===== EPIC PRESTIGE BADGE =====
    private void HandlePrestige(string userId, string user)
    {
        int mine  = IncrementUser(userId, VarPrestigeUser);
        int total = IncrementGlobal(VarPrestigeTotal);

        // Previous holder
        string prevId     = CPH.GetGlobalVar<string>(VarHolderId, true);
        string prevName   = CPH.GetGlobalVar<string>(VarHolderName, true);
        int    prevStreak = CPH.GetGlobalVar<int>(VarStreak, true);

        bool sameHolder = prevId == userId;
        int  streak     = sameHolder ? prevStreak + 1 : 1;

        // New holder / extended streak
        CPH.SetGlobalVar(VarHolderId, userId, true);
        CPH.SetGlobalVar(VarHolderName, user, true);
        CPH.SetGlobalVar(VarStreak, streak, true);

        bool   newRecord = UpdateBestStreak(streak, user);
        string counts    = $"That's their {Ordinal(mine)} {PrestigeShortName} ({total} claimed overall).";
        string thanks    = "Thank you for the support 💜";
        string challenge = "Can anyone take it off them next? 👀";
        string msg;

        if (sameHolder)
        {
            string record = newRecord ? " NEW STREAK RECORD! 🔥" : "";
            msg = $"👑 @{user} has claimed the {PrestigeName} {streak} times in a row!{record} {thanks} {counts} {challenge}";
        }
        else if (!string.IsNullOrEmpty(prevName) && prevStreak > 1)
        {
            msg = $"👑 @{user} has taken the {PrestigeName} from @{prevName}, ending their {prevStreak} in a row streak! {thanks} {counts} {challenge}";
        }
        else
        {
            msg = $"👑 @{user} has claimed the {PrestigeName}! {thanks} {counts} {challenge}";
        }

        SayPrestige(msg);
    }

    // Returns true only when a streak of 2+ beats the all-time best
    private bool UpdateBestStreak(int streak, string user)
    {
        int best = CPH.GetGlobalVar<int>(VarBestStreak, true);
        if (streak <= best) return false;

        CPH.SetGlobalVar(VarBestStreak, streak, true);
        CPH.SetGlobalVar(VarBestStreakName, user, true);
        return streak > 1;
    }

    // ===== !BADGES =====
    private void ShowStats(string userId, string user)
    {
        int    badges     = CPH.GetTwitchUserVarById<int>(userId, VarBadgeUser, true);
        int    prestige   = CPH.GetTwitchUserVarById<int>(userId, VarPrestigeUser, true);
        string holder     = CPH.GetGlobalVar<string>(VarHolderName, true);
        int    streak     = CPH.GetGlobalVar<int>(VarStreak, true);
        int    best       = CPH.GetGlobalVar<int>(VarBestStreak, true);
        string bestName   = CPH.GetGlobalVar<string>(VarBestStreakName, true);

        string holderText = string.IsNullOrEmpty(holder)
            ? $"Nobody holds the {PrestigeShortName} yet."
            : $"Current Prestige holder: @{holder} ({streak} in a row). Record: {best} by @{bestName}.";

        Say($"@{user} you have {badges} {BadgeName}s and {prestige} {PrestigeShortName}s. {holderText}");
    }

    // ===== HELPERS =====
    private int IncrementUser(string userId, string varName)
    {
        int value = CPH.GetTwitchUserVarById<int>(userId, varName, true) + 1;
        CPH.SetTwitchUserVarById(userId, varName, value, true);
        return value;
    }

    private int IncrementGlobal(string varName)
    {
        int value = CPH.GetGlobalVar<int>(varName, true) + 1;
        CPH.SetGlobalVar(varName, value, true);
        return value;
    }

    private bool Matches(string a, string b) =>
        string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);

    // 1st, 2nd, 3rd, 4th, 11th, 12th, 13th, 21st...
    private string Ordinal(int n)
    {
        int last2 = n % 100;
        if (last2 >= 11 && last2 <= 13) return n + "th";
        switch (n % 10)
        {
            case 1:  return n + "st";
            case 2:  return n + "nd";
            case 3:  return n + "rd";
            default: return n + "th";
        }
    }

    private void Say(string msg) => CPH.SendMessage(msg, SendAsBot, true);

    private void SayPrestige(string msg)
    {
        if (PrestigeAsAnnouncement) CPH.TwitchAnnounce(msg, SendAsBot, AnnouncementColour, true);
        else Say(msg);
    }
}