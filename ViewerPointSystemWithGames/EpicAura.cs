using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

// Epic Aura - cross-platform points system for Streamer.bot (Twitch, YouTube, Kick)
// One action holds this code. Present Viewers triggers, the promo Timer and all commands point at it.
// Data saved to data\EpicAura\epicaura.json in the Streamer.bot folder.
//
// Viewer commands:  !epicaura, !giveawayhelp, !aura (!points) [name], !auratop [earned], !stats [name], !gametop <category>, !give, !gamble, !duel, !accept, !deny,
//                   !heist, !fight, !ring, !enter, !bet, !contribute, !claim, !link, !unlink, !auraid,
//                   !giveaway, !predict, !goal (status when used without admin words), !aurahelp
// Admin commands:   !auraexport, !addaura, !takeaura, !aurareset [all|balances|stats|warn <when>|confirm], !drop, !rain (!giveall), !aurainfo [n], !giveaway start|close|draw|reroll|cancel|end,
//                   !predict open|lock|result|cancel, !goal start|cancel|end, !ring cancel,
// Timed message:    add a Streamer.bot Timer (Settings > Timers) and a Timed Actions trigger on this action
public class CPHInline
{
    // ============================================================
    // CONFIG: BRANDING (change these to your own names; every chat message uses them)
    // ============================================================

    private const string CurrencyName = "Epic Aura";        // your currency's name, used in every message and as {currency}
    private const string StreamerName = "Terry";            // what chat calls you, used as {streamer}
    private const string CommunityName = "Epicness fam";    // your community's name, used as {community}

    // ============================================================
    // CONFIG: CURRENCY AND EARNING
    // ============================================================

    private const double AuraPerMinute = 5.0;     // 300 per hour, similar to Twitch channel points
    private const double SubMultiplier = 1.5;     // Twitch subs, YouTube members, Kick subs
    private const double MaxGapMinutes = 15.0;    // gap longer than this = new session, no back pay

    // ============================================================
    // CONFIG: GAMES
    // ============================================================

    // Gamble (roll 1-100, GambleWinRoll or higher doubles your bet)
    private const long GambleMin = 10;
    private const long GambleMax = 10000;
    private const int GambleWinRoll = 56;         // 45% win chance
    private const double GambleCooldownSec = 30;

    // Duel (50/50, winner takes the bet)
    private const long DuelMin = 10;
    private const double DuelTimeoutSec = 60;

    // Heist (group game, each crew member rolls separately)
    private const long HeistMin = 50;
    private const double HeistJoinSec = 60;
    private const double HeistCooldownSec = 300;
    private const int HeistBaseChance = 35;       // % success for a solo heist
    private const int HeistChancePerMember = 4;   // extra % per extra crew member
    private const int HeistMaxChance = 55;
    private const double HeistPayout = 1.8;       // survivors get stake x this

    // Drop (first to !claim wins)
    private const double DropClaimSec = 60;

    // Rain (admin gives everyone present the same amount)
    private const double RainWindowMin = 15;      // "present" = seen by Present Viewers or used a command this recently

    // Giveaways
    private const bool GiveawayAutoDraw = false;      // true = draw a winner automatically when a timed giveaway's time runs out
    private const double GiveawayReminderSec = 60;   // "1 minute left" reminder for timed giveaways
    private const int SubBonusEntries = 1;           // free extra entries for subs/members in every giveaway (0 = off)
    private const int VipBonusEntries = 1;           // free extra entries for VIPs (stacks with the sub bonus)
    private const int ActiveWindowDays = 30;         // "active 5" = seen on 5+ stream days within this many days

    // ChatRD (and similar tools) post one message on every platform at once, so a command arrives 2 or 3 times.
    // When the same person sends the same command from a different platform within this window, only the first one runs.
    private const bool IgnoreCrossPlatformDuplicates = true;
    private const double DuplicateWindowSec = 20;

    // ============================================================
    // CONFIG: APEX FIGHT   !fight <legend> <1v1|1v2|1v3> <amount>
    // ============================================================

    private const long FightMin = 10;
    private const long FightMax = 5000;
    private const double FightCooldownSec = 20;

    // Win chance % and payout (stake included). All slightly house-favoured so Aura drains slowly.
    private static readonly Dictionary<string, FightOdds> FightSizes = new Dictionary<string, FightOdds>
    {
        { "1v1", new FightOdds(45, 2.0) },
        { "1v2", new FightOdds(29, 3.0) },
        { "1v3", new FightOdds(17, 5.0) }
    };

    private const int KraberChance = 5;           // % of wins that are Kraber headshots (double payout)
    private const int RezChance = 8;              // % of losses where a teammate pulls your banner (half back)
    private const int StreakShoutout = 3;         // wins in a row before chat hears about it
    private const int KillLeaderStreak = 5;       // wins in a row to become Kill Leader (announced everywhere)

    // "Display name|alias|alias". Add new legends here as they release.
    private static readonly string[] LegendList =
    {
        "Pathfinder|path|pathy", "Wraith", "Bloodhound|bh|blood", "Gibraltar|gibby|gib", "Lifeline|ll",
        "Bangalore|bang|banga", "Caustic", "Mirage", "Octane|oct|octavio", "Wattson|watt", "Crypto",
        "Revenant|rev", "Loba", "Rampart|ramp", "Horizon|hori", "Fuse", "Valkyrie|valk", "Seer", "Ash",
        "Mad Maggie|maggie", "Newcastle|newy", "Vantage", "Catalyst|cata", "Ballistic", "Conduit",
        "Alter", "Sparrow", "Axle"
    };

    // Tokens: {legend} {size}
    private static readonly string[] FightWinLines =
    {
        "your {legend} won the {size}. Clean. Too clean. Are you on PC?",
        "{legend} won the {size} and walked off with a full shield. Disgusting.",
        "{size} won! The enemy squad is writing an angry tweet about {legend}.",
        "{legend} won the {size} without even popping a batt. Built different.",
        "W {legend}. That {size} never stood a chance.",
        "{legend} won the {size}. Somebody check this person's hardware."
    };

    private static readonly string[] FightLossLines =
    {
        "your {legend} lost the {size}. Skill issue, do better.",
        "{legend} got beamed in the {size}. Have you tried aiming?",
        "{size} lost. Your {legend} is a deathbox now. Very shiny though.",
        "{legend} pushed the {size} with 0 heals. Bold strategy. Didn't work.",
        "you lost the {size}. Ratio + deathbox + banner'd.",
        "{legend} got third partied mid {size}. Classic Apex.",
        "the {size} is over and so is your {legend}. Back to the lobby.",
        "{legend} lost the {size}. Even the Firing Range dummies are laughing."
    };

    private static readonly string[] SquadWipeLines =
    {
        "SQUAD WIPE! {legend} just 1v3'd and the lobby is in shambles!",
        "{legend} wiped a whole squad solo. Predator energy."
    };

    private static readonly string[] OneVOneLossLines =
    {
        "you lost a 1v1. A ONE v ONE. {legend} needs to go back to the Firing Range.",
        "lost the 1v1. Your {legend} is getting clipped and posted, sorry."
    };

    private static readonly Dictionary<string, string[]> LegendWinLines = new Dictionary<string, string[]>
    {
        { "Pathfinder", new[] { "Pathy ziplined in and won the {size}. Happy robot noises." } },
        { "Wraith", new[] { "Wraith phased in, won the {size}, phased out. Rude." } },
        { "Octane", new[] { "Octane stimmed into a {size} and somehow won. Pure chaos." } },
        { "Gibraltar", new[] { "Gibby domed up and bodied the {size}. Big man, big W." } },
        { "Bloodhound", new[] { "Bloodhound scanned, saw everything, won the {size}. The Allfather approves." } },
        { "Mirage", new[] { "Mirage decoyed the whole {size}. Who was real? Doesn't matter, W." } },
        { "Caustic", new[] { "Caustic gassed the {size}. Nobody likes Caustic, but they respect him now." } },
        { "Wattson", new[] { "Wattson fenced the door and won the {size}. Pylon diff." } },
        { "Seer", new[] { "Seer heartbeat sensed the whole {size}. Honestly unfair." } },
        { "Lifeline", new[] { "Lifeline won the {size} and still had time to res the whole squad." } }
    };

    private static readonly Dictionary<string, string[]> LegendLossLines = new Dictionary<string, string[]>
    {
        { "Pathfinder", new[] { "your Pathy lost the {size}. Biggest hitbox in the game, what did you expect?" } },
        { "Wraith", new[] { "your Wraith portalled into the {size} and straight back to the lobby." } },
        { "Octane", new[] { "Octane stimmed into the {size} on 20 HP. Classic Octane." } },
        { "Gibraltar", new[] { "Gibby's dome couldn't save that {size}. Too big to miss." } },
        { "Lifeline", new[] { "Lifeline sent the drone to heal and the {size} ended before it arrived." } },
        { "Bloodhound", new[] { "Bloodhound scanned the {size}, saw they were losing, lost anyway." } },
        { "Mirage", new[] { "they shot the real Mirage. Again. {size} lost." } },
        { "Revenant", new[] { "Revenant was hanging on a wall so long the {size} ended without him." } },
        { "Crypto", new[] { "Crypto was in the drone the whole {size}. His body got beamed meanwhile." } },
        { "Horizon", new[] { "Horizon lifted up and got beamed mid air. {size} lost." } },
        { "Valkyrie", new[] { "Valk ulted away from the {size}. Tactical retreat or cowardice?" } }
    };

    // ============================================================
    // CONFIG: RING (battle royale)
    // !ring <buy-in> [legend] starts a lobby, !ring [legend] joins at the same buy-in
    // ============================================================

    private const long RingMinBuyIn = 50;
    private const long RingMaxBuyIn = 10000;
    private const double RingJoinSec = 90;
    private const double RingRoundSec = 12;              // time between ring closes
    private const int RingMinPlayers = 3;                // fewer than this and everyone is refunded
    private const double RingEliminatePerRound = 0.35;   // share of the lobby knocked out each ring
    private const double RingCooldownSec = 300;
    private const int RingHouseCutPercent = 10;          // taken off the pot so Aura drains slowly
    private const int RingRunnerUpPercent = 20;          // runner up's share of the pot after the cut

    // Tokens: {name} {legend}
    private static readonly string[] RingElimLines =
    {
        "{name}'s {legend} got caught in the ring looting a deathbox.",
        "{name} got third partied while healing.",
        "{name}'s {legend} took a Kraber to the dome.",
        "{name} rotated straight into a full squad. Bad call.",
        "{name} died to ring damage holding 3 batts. Why?",
        "{name}'s {legend} got thirsted on a knockdown shield.",
        "{name} pinged an enemy, then ran straight at them.",
        "{name} hot dropped the busiest POI and never recovered.",
        "{name}'s {legend} went for the care package. The care package won.",
        "{name} got grenade spammed off a cliff.",
        "{name}'s {legend} was AFK in the dropship. Shame.",
        "{name} tried to 1v3 for content. It was not content."
    };

    private static readonly string[] UnknownLegendLines =
    {
        "that's not a legend. Are you thinking of Fortnite?",
        "never heard of that legend. Did you make them up in the dropship?"
    };

    // Linking
    private const double LinkRequestMinutes = 10.0;

    // ============================================================
    // CONFIG: PROMO (timed welcome message, !aurainfo to fire it, !aurahelp for viewers)
    // ============================================================

    private const double PromoLiveWindowMin = 15;   // timer only posts if viewers were seen this recently (so never offline)
    private const double HelpCooldownSec = 30;      // per platform, stops !aurahelp spam
    // !epicaura hype message. One line is picked at random each time. Keep each under 200 characters (YouTube limit).
    // In these lines and PromoLines, {currency}, {streamer} and {community} are filled in from BRANDING above.
    private const double EpicAuraCooldownSec = 30;   // per platform, mods and owner skip it
    private static readonly string[] EpicAuraLines =
    {
        "{currency} is our own currency across Twitch, YouTube and Kick! Earn it just by hanging out, then spend it on Apex inspired chat games like !fight and !ring. Type !aurahelp to dive in!",
        "Welcome to {currency}! Stack it up just by watching, then take a 1v3 with !fight, drop into a !ring battle royale or win giveaways. Check your balance with !aura!",
        "{currency} = free points for chilling here! Duel your mates, bet on {streamer}'s matches and fight to be crowned Apex Champion in !ring. !aura for your balance, !aurahelp for more!",
        "This chat runs on {currency}! You're earning it right now just by being here. Spend it on !fight, !ring, !duel, giveaways and more. Type !aurahelp to get started!"
    };

    private const string HelpUrl = "https://itzepiccreator.github.io/epic-aura/index.html";   // paste your viewer guide share link here, sent as a second message after !aurahelp. "" turns it off

    // Rotates in order. Keep each under 200 characters (YouTube limit).
    private static readonly string[] PromoLines =
    {
        "Welcome in! You earn {currency} just by hanging out here. Check yours with !aura and see who's flexing with !auratop.",
        "Got {currency} burning a hole in your pocket? Try !fight wraith 1v2 300, !gamble 200, !duel <name> 100 or start a battle royale with !ring 500.",
        "Watching on more than one platform? Link them with !link <platform> <name> and all your {currency} stacks in one wallet.",
        "{currency} gets you into giveaways (!enter), predictions (!bet) and community goals (!contribute). The longer you hang out, the more you can do.",
        "New here? Welcome to the {community}! Say hi in chat, stack some {currency} and type !aurahelp to see every command.",
        "Subs and members earn 1.5x {currency}. Keep an eye out for drops too, first to !claim wins. Feeling generous? !give <name> <amount>."
    };

    // ============================================================
    // CONFIG: COMMANDS (lowercase, must match the Streamer.bot command text)
    // ============================================================

    // Core
    private const string CmdBalance = "!aura";
    private const string CmdBalanceAlt = "!points";
    private const string CmdTop = "!auratop";
    private const string CmdStats = "!stats";
    private const string CmdGameTop = "!gametop";
    private const string CmdGive = "!give";
    private const string CmdLink = "!link";
    private const string CmdUnlink = "!unlink";
    private const string CmdId = "!auraid";
    private const string CmdHelp = "!aurahelp";
    private const string CmdInfo = "!aurainfo";
    private const string CmdEpicAura = "!epicaura";

    // Games
    private const string CmdGamble = "!gamble";
    private const string CmdDuel = "!duel";
    private const string CmdAccept = "!accept";
    private const string CmdDeny = "!deny";
    private const string CmdHeist = "!heist";
    private const string CmdClaim = "!claim";
    private const string CmdFight = "!fight";
    private const string CmdRing = "!ring";

    // Events
    private const string CmdGiveaway = "!giveaway";
    private const string CmdEnter = "!enter";
    private const string CmdGiveawayHelp = "!giveawayhelp";
    private const string CmdExport = "!auraexport";
    private const string CmdPredict = "!predict";
    private const string CmdBet = "!bet";
    private const string CmdGoal = "!goal";
    private const string CmdContribute = "!contribute";

    // Admin
    private const string CmdAdd = "!addaura";
    private const string CmdTake = "!takeaura";
    private const string CmdReset = "!aurareset";
    private const string CmdDrop = "!drop";
    private const string CmdRain = "!rain";
    private const string CmdGiveAll = "!giveall";

    // ============================================================
    // CONFIG: ADMINS, IGNORED ACCOUNTS, CHAT
    // ============================================================

    private const bool ModsAreAdmins = true;

    // Owner only features. Owner = the IDs in AdminIds below. Set true to let mods run them too.
    private const bool ModsCanRunGiveaways = false;
    private const bool ModsCanRunGoals = false;
    private const bool ModsCanReset = false;
    private static readonly List<string> AdminIds = new List<string>
    {
        // Use !auraid on each platform and paste the result here, e.g. "twitch:12345678"
    };

    private static readonly List<string> IgnoredNames = new List<string>
    {
        "streamelements", "nightbot", "moobot", "sery_bot", "streamlabs", "fossabot"
    };

    private static readonly string[] AnnouncePlatforms = { "twitch", "youtube", "kick" };
    private const int YouTubeMaxChars = 200;      // YouTube chat limit
    private const int OtherMaxChars = 480;

    // Storage (inside the Streamer.bot folder)
    private static readonly string DataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "EpicAura");
    private static readonly string DataPath = Path.Combine(DataDir, "epicaura.json");

    // ============================================================
    // DATA (saved to disk)
    // ============================================================

    public class Wallet
    {
        public string Id;
        public string Name;
        public long Aura;
        public long Lifetime;                     // earned from watching and admin adds
        public double Carry;                      // fractional aura carried between ticks
        public DateTime LastAccrualUtc;
        public List<string> Accounts = new List<string>();   // "platform:userId"
        public Dictionary<string, long> Stats = new Dictionary<string, long>();   // game stats, see GameTopCategories
        public List<string> ActiveDays = new List<string>();   // dates (yyyy-MM-dd) seen while live, kept for 60 days
    }

    public class GiveawayState
    {
        public string Prize;
        public long TicketCost;
        public int MaxTickets;
        public bool Open;
        public bool Drawn;
        public Dictionary<string, int> Tickets = new Dictionary<string, int>();   // walletId -> tickets
        public List<string> Winners = new List<string>();
        public bool FollowersOnly;                                   // Twitch followers only
        public DateTime EndsUtc = DateTime.MinValue;                 // MinValue = no time limit
        public bool ReminderSent;
        public List<string> VerifiedFollowers = new List<string>();  // walletIds already checked this giveaway
        public int MinFollowDays;                                    // 0 = any follower
        public int MinActiveDays;                                    // 0 = no activity requirement
        public Dictionary<string, int> Bonus = new Dictionary<string, int>();   // walletId -> free sub/VIP entries
    }

    public class PredictionBet
    {
        public int Option;                        // 1-based
        public long Amount;
    }

    public class PredictionState
    {
        public string Question;
        public List<string> Options = new List<string>();
        public bool Locked;
        public Dictionary<string, PredictionBet> Bets = new Dictionary<string, PredictionBet>();
    }

    public class GoalState
    {
        public string Reward;
        public long Target;
        public long Progress;
        public Dictionary<string, long> Contributors = new Dictionary<string, long>();
    }

    public class Store
    {
        public Dictionary<string, Wallet> Wallets = new Dictionary<string, Wallet>();
        public Dictionary<string, string> AccountToWallet = new Dictionary<string, string>();
        public Dictionary<string, string> AccountNames = new Dictionary<string, string>();
        public Dictionary<string, string> AccountLogins = new Dictionary<string, string>();   // Twitch login names, e.g. hatattackgaming
        public GiveawayState Giveaway;
        public PredictionState Prediction;
        public GoalState Goal;
        public int Season = 1;
        public string TwitchBroadcasterId;   // learned from Twitch events, used for follow-age lookups
    }

    // ============================================================
    // DATA (in memory, short lived)
    // ============================================================

    private class LinkRequest { public string FromAccount; public DateTime ExpiresUtc; }
    private class DuelRequest { public string ChallengerId; public long Amount; public DateTime ExpiresUtc; }
    private class HeistState { public Dictionary<string, long> Crew = new Dictionary<string, long>(); }
    private class DropState { public long Amount; public DateTime ExpiresUtc; }
    private class RingPlayer { public string WalletId; public string Name; public string Legend; }
    private class RingState
    {
        public long BuyIn;
        public bool Started;
        public int Round;
        public List<RingPlayer> All = new List<RingPlayer>();
        public List<RingPlayer> Alive = new List<RingPlayer>();
    }
    private class FightOdds { public int WinChance; public double Payout; public FightOdds(int w, double p) { WinChance = w; Payout = p; } }

    private class Ctx
    {
        public string Platform, Key, Name;
        public Wallet Me;
        public string[] Parts;
        public bool Admin;
        public bool Owner;
    }

    private static readonly object Gate = new object();
    private static readonly Random Rng = new Random();
    private static Store store;

    private static readonly Dictionary<string, LinkRequest> linkRequests = new Dictionary<string, LinkRequest>(); // "platform:normalisedname"
    private static readonly Dictionary<string, DuelRequest> duels = new Dictionary<string, DuelRequest>();        // target walletId
    private static readonly Dictionary<string, DateTime> gambleCooldowns = new Dictionary<string, DateTime>();    // walletId
    private static HeistState heist;
    private static System.Threading.Timer heistTimer;
    private static DateTime heistCooldownUntil = DateTime.MinValue;
    private static DropState drop;
    private static System.Threading.Timer giveawayTimer;
    private static readonly Dictionary<string, KeyValuePair<DateTime, DateTime>> followCache = new Dictionary<string, KeyValuePair<DateTime, DateTime>>();   // twitchId -> (followedAt or MinValue, checkedAt)
    private static readonly Dictionary<string, KeyValuePair<string, DateTime>> recentCommands = new Dictionary<string, KeyValuePair<string, DateTime>>();   // "name|command" -> (platform, time)
    private class PendingReset { public string AdminKey; public string Scope; public DateTime ExpiresUtc; }
    private static PendingReset pendingReset;
    private static readonly Dictionary<string, DateTime> fightCooldowns = new Dictionary<string, DateTime>();   // walletId
    private static readonly Dictionary<string, int> fightStreaks = new Dictionary<string, int>();             // walletId
    private static RingState ring;
    private static System.Threading.Timer ringTimer;
    private static DateTime ringCooldownUntil = DateTime.MinValue;
    private static Dictionary<string, string> legendLookup;
    private static readonly Dictionary<string, DateTime> lastSeen = new Dictionary<string, DateTime>();   // walletId, for !rain
    private static DateTime lastPresentTickUtc = DateTime.MinValue;
    private static int promoIndex;
    private static readonly Dictionary<string, DateTime> epicAuraCooldowns = new Dictionary<string, DateTime>();   // platform
    private static readonly Dictionary<string, DateTime> giveawayHelpCooldowns = new Dictionary<string, DateTime>();   // platform
    private static readonly Dictionary<string, DateTime> helpCooldowns = new Dictionary<string, DateTime>();   // platform
    private static readonly List<string> loggedKeysFor = new List<string>();

    // ============================================================
    // ENTRY
    // ============================================================

    public bool Execute()
    {
        lock (Gate)
        {
            try
            {
                EnsureLoaded();

                if (args.ContainsKey("command"))
                    return HandleCommand();

                string evt = EventName();
                if (evt.IndexOf("Timer", StringComparison.OrdinalIgnoreCase) >= 0 || evt.IndexOf("Timed", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HandlePromoTimer();

                if (evt.Contains("PresentViewers") || args.ContainsKey("users"))
                    return HandlePresentViewers(evt);

                CPH.LogWarn("[EpicAura] Unhandled trigger: " + evt);
            }
            catch (Exception ex)
            {
                CPH.LogError("[EpicAura] " + ex);
            }
        }
        return true;
    }

    // ============================================================
    // EARNING
    // ============================================================

    private bool HandlePresentViewers(string evt)
    {
        string platform = PlatformFrom(evt);
        if (platform == null) return true;

        lastPresentTickUtc = DateTime.UtcNow;   // used by the promo timer as a "we're live" check
        LearnTwitchBroadcaster(platform);

        // Kick/YouTube pass isLive, skip if offline
        object live;
        if (args.TryGetValue("isLive", out live) && live is bool && !(bool)live) return true;

        var users = args.ContainsKey("users") ? args["users"] as List<Dictionary<string, object>> : null;
        if (users == null || users.Count == 0) return true;

        LogUserKeysOnce(platform, users[0]);

        DateTime now = DateTime.UtcNow;
        var paidThisTick = new List<string>();

        foreach (var u in users)
        {
            string id = Str(u, "id", "userId", "user_id");
            string login = Str(u, "login", "userName", "username");
            string name = FirstNonEmpty(Str(u, "display", "displayName", "user", "name"), login);
            if (string.IsNullOrEmpty(id) || IsIgnored(name, login)) continue;

            Wallet w = GetOrCreateWallet(platform, id, name, login);
            lastSeen[w.Id] = now;
            MarkActive(w);
            if (paidThisTick.Contains(w.Id)) continue;
            paidThisTick.Add(w.Id);   // linked accounts present on two platforms

            bool isSub = Bool(u, "subscribed", "isSubscribed", "isSponsor", "isMember");
            Accrue(w, now, isSub);
        }

        Save();
        return true;
    }

    private void Accrue(Wallet w, DateTime now, bool isSub)
    {
        double minutes = (now - w.LastAccrualUtc).TotalMinutes;

        // First sighting or long gap: start the clock, no back pay
        if (w.LastAccrualUtc == DateTime.MinValue || minutes > MaxGapMinutes || minutes < 0)
        {
            w.LastAccrualUtc = now;
            return;
        }

        double earned = minutes * AuraPerMinute * (isSub ? SubMultiplier : 1.0) + w.Carry;
        long whole = (long)Math.Floor(earned);

        w.Carry = earned - whole;
        w.Aura += whole;
        w.Lifetime += whole;
        w.LastAccrualUtc = now;
    }

    // ============================================================
    // COMMAND ROUTER
    // ============================================================

    private bool HandleCommand()
    {
        string cmd = Arg("command").Trim().ToLowerInvariant();
        string rawInput = Arg("rawInput");

        // All commands can live on ONE Streamer.bot command, so read the real command word from the message
        string msg = StripInvisible(Arg("message")).Trim();
        rawInput = StripInvisible(rawInput);
        if (msg.StartsWith("!"))
        {
            int space = msg.IndexOf(' ');
            cmd = (space < 0 ? msg : msg.Substring(0, space)).ToLowerInvariant();
            rawInput = space < 0 ? "" : msg.Substring(space + 1);
        }

        string platform = PlatformFrom(Arg("userType")) ?? PlatformFrom(EventName()) ?? "twitch";
        string userId = Arg("userId");
        string userName = FirstNonEmpty(Arg("user"), Arg("userName"));
        if (string.IsNullOrEmpty(userId)) return true;

        var c = new Ctx
        {
            Platform = platform,
            Key = AccountKey(platform, userId),
            Name = userName,
            Parts = rawInput.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
        };
        c.Me = GetOrCreateWallet(platform, userId, userName, Arg("userName"));
        c.Admin = IsAdmin(c.Key);
        c.Owner = AdminIds.Contains(c.Key) || IsBroadcaster(platform, userId);
        if (c.Owner) c.Admin = true;
        CPH.LogInfo($"[EpicAura] {cmd} from {c.Key} ({userName}) admin={c.Admin} owner={c.Owner}");

        if (IgnoreCrossPlatformDuplicates && IsCrossPlatformDuplicate(c, cmd + " " + rawInput))
        {
            CPH.LogInfo($"[EpicAura] Skipped {cmd} from {c.Key}, same command already ran from another platform");
            return true;
        }
        lastSeen[c.Me.Id] = DateTime.UtcNow;
        MarkActive(c.Me);
        LearnTwitchBroadcaster(platform);

        switch (cmd)
        {
            // Core
            case CmdBalance:
            case CmdBalanceAlt: ShowBalance(c); break;
            case CmdTop: ShowTop(c); break;
            case CmdStats: ShowStats(c); break;
            case CmdGameTop: ShowGameTop(c); break;
            case CmdGive: Give(c); break;
            case CmdLink: LinkAccounts(c); break;
            case CmdUnlink: UnlinkAccount(c); break;
            case CmdId: Say(c, "your ID is " + c.Key); break;
            case CmdHelp: ShowHelp(c); break;
            case CmdInfo: if (c.Admin) FirePromo(c); else ShowHelp(c); break;
            case CmdEpicAura: ShowEpicAura(c); break;

            // Games
            case CmdGamble: Gamble(c); break;
            case CmdDuel: Duel(c); break;
            case CmdAccept: AcceptDuel(c); break;
            case CmdDeny: DenyDuel(c); break;
            case CmdHeist: Heist(c); break;
            case CmdClaim: Claim(c); break;
            case CmdFight: Fight(c); break;
            case CmdRing: Ring(c); break;

            // Events
            case CmdGiveaway: Giveaway(c); break;
            case CmdEnter: EnterGiveaway(c); break;
            case CmdGiveawayHelp: GiveawayHelp(c); break;
            case CmdExport: if (c.Admin) ExportLeaderboard(c); else NotAdmin(c); break;
            case CmdPredict: Predict(c); break;
            case CmdBet: Bet(c); break;
            case CmdGoal: Goal(c); break;
            case CmdContribute: Contribute(c); break;


            // Admin
            case CmdAdd: if (c.Admin) AddAura(c, false); else NotAdmin(c); break;
            case CmdTake: if (c.Admin) AddAura(c, true); else NotAdmin(c); break;
            case CmdReset:
                if (c.Owner || (c.Admin && ModsCanReset)) ResetAll(c);
                else if (c.Admin) Say(c, "resets are owner only.");
                break;
            case CmdDrop: if (c.Admin) StartDrop(c); else NotAdmin(c); break;
            case CmdRain:
            case CmdGiveAll: if (c.Admin) Rain(c); else NotAdmin(c); break;
        }

        Save();
        return true;
    }

    // ============================================================
    // PROMO
    // Timer fires HandlePromoTimer, !aurainfo [n] fires it on demand (admin), !aurahelp lists commands
    // ============================================================

    private bool HandlePromoTimer()
    {
        if ((DateTime.UtcNow - lastPresentTickUtc).TotalMinutes > PromoLiveWindowMin)
        {
            CPH.LogInfo("[EpicAura] Promo skipped, not live");
            return true;
        }
        Announce(NextPromo());
        return true;
    }

    // !aurainfo      next message in the rotation
    // !aurainfo 3    a specific message
    private void FirePromo(Ctx c)
    {
        int n;
        if (c.Parts.Length > 0 && int.TryParse(c.Parts[0], out n) && n >= 1 && n <= PromoLines.Length)
            Announce(Brand(PromoLines[n - 1]));
        else
            Announce(NextPromo());
    }

    // Base lines plus live event reminders when a giveaway or goal is running
    private string NextPromo()
    {
        var pool = PromoLines.Select(Brand).ToList();
        if (store.Giveaway != null && store.Giveaway.Open) pool.Add("Giveaway running! " + GiveawayStatus(store.Giveaway));
        if (store.Goal != null) pool.Add("Community goal! " + GoalStatus(store.Goal));

        string line = pool[promoIndex % pool.Count];
        promoIndex++;
        return line;
    }

    // !epicaura  quick hype summary on the platform it was typed on, plus the guide link if HelpUrl is set
    private void ShowEpicAura(Ctx c)
    {
        DateTime now = DateTime.UtcNow;
        DateTime until;
        if (!c.Admin && epicAuraCooldowns.TryGetValue(c.Platform, out until) && until > now) return;
        epicAuraCooldowns[c.Platform] = now.AddSeconds(EpicAuraCooldownSec);

        Reply(c.Platform, Brand(Pick(EpicAuraLines)));
        if (HelpUrl != "") Reply(c.Platform, "Full guide: " + HelpUrl);
    }

    private void ShowHelp(Ctx c)
    {
        DateTime now = DateTime.UtcNow;
        DateTime until;
        if (helpCooldowns.TryGetValue(c.Platform, out until) && until > now) return;
        helpCooldowns[c.Platform] = now.AddSeconds(HelpCooldownSec);

        string help = $"{CurrencyName}: earn it by watching. Check {CmdBalance} {CmdTop} | Play {CmdFight} {CmdRing} {CmdGamble} {CmdDuel} {CmdHeist} | Events {CmdEnter} {CmdBet} {CmdContribute} | Link {CmdLink}";
        Reply(c.Platform, help);

        // Separate message so the link never gets cut off by YouTube's 200 character limit
        if (HelpUrl != "") Reply(c.Platform, "Full guide: " + HelpUrl);
    }

    // ============================================================
    // CORE
    // ============================================================

    private void ShowBalance(Ctx c)
    {
        if (c.Parts.Length > 0)
        {
            Wallet t = FindWalletByName(c.Platform, JoinParts(c.Parts, 0, c.Parts.Length));
            if (t == null) { NotFound(c); return; }
            Reply(c.Platform, $"{t.Name} has {Fmt(t.Aura)} {CurrencyName}.");
            return;
        }
        Say(c, $"you have {Fmt(c.Me.Aura)} {CurrencyName}.");
    }

    // !auratop          richest right now
    // !auratop earned   most earned from watching, all time
    private void ShowTop(Ctx c)
    {
        bool earned = c.Parts.Length > 0 && c.Parts[0].ToLowerInvariant().StartsWith("earn");
        Func<Wallet, long> by = w => earned ? w.Lifetime : w.Aura;

        var top = store.Wallets.Values.Where(w => by(w) > 0).OrderByDescending(by).Take(5).ToList();
        if (top.Count == 0) { Reply(c.Platform, $"Nobody has any {CurrencyName} yet."); return; }

        var lines = top.Select((w, i) => $"{i + 1}. {w.Name} ({Fmt(by(w))})");
        string season = SeasonsEnabled ? $" (Season {store.Season})" : "";
        Reply(c.Platform, (earned ? $"Most earned{season}: " : $"Top {CurrencyName}{season}: ") + string.Join(" | ", lines));
    }

    // ============================================================
    // GAME STATS
    // !stats [name]          one person's record
    // !gametop <category>    leaderboard for one stat
    // ============================================================

    // category word -> stat key, label
    private static readonly string[][] GameTopCategories =
    {
        new[] { "fights",  "fightWins",    "Most fight wins" },
        new[] { "streak",  "bestStreak",   "Best fight win streak" },
        new[] { "kraber",  "krabers",      "Most Kraber headshots" },
        new[] { "ring",    "ringWins",     "Most Apex Champions" },
        new[] { "duels",   "duelWins",     "Most duels won" },
        new[] { "heist",   "heistEscapes", "Most heist escapes" },
        new[] { "gamble",  "gambleWins",   "Most gamble wins" },
        new[] { "bigwin",  "biggestWin",   "Biggest single win" }
    };

    private static void AddStat(Wallet w, string key, long amount = 1)
    {
        long v;
        w.Stats.TryGetValue(key, out v);
        w.Stats[key] = v + amount;
    }

    private static void MaxStat(Wallet w, string key, long value)
    {
        long v;
        if (!w.Stats.TryGetValue(key, out v) || value > v) w.Stats[key] = value;
    }

    private static long GetStat(Wallet w, string key)
    {
        long v;
        return w.Stats.TryGetValue(key, out v) ? v : 0;
    }

    // Records a win's profit towards the biggest win stat
    private static void RecordWin(Wallet w, long profit)
    {
        if (profit > 0) MaxStat(w, "biggestWin", profit);
    }

    private void ShowStats(Ctx c)
    {
        Wallet w = c.Me;
        if (c.Parts.Length > 0)
        {
            w = FindWalletByName(c.Platform, JoinParts(c.Parts, 0, c.Parts.Length));
            if (w == null) { NotFound(c); return; }
        }

        Func<string, long> s = k => GetStat(w, k);
        if (w.Stats.Count == 0) { Reply(c.Platform, $"{w.Name} hasn't played any games yet."); return; }

        Reply(c.Platform,
            $"{w.Name}: Fights {s("fightWins")}W/{s("fightLosses")}L (best streak {s("bestStreak")}) | " +
            $"Champion {s("ringWins")}/{s("ringPlays")} | Duels {s("duelWins")}-{s("duelLosses")} | " +
            $"Heists {s("heistEscapes")}/{s("heistEscapes") + s("heistCaught")} | Biggest win {Fmt(s("biggestWin"))}");
    }

    private void ShowGameTop(Ctx c)
    {
        string want = c.Parts.Length > 0 ? c.Parts[0].ToLowerInvariant() : "";
        string[] cat = GameTopCategories.FirstOrDefault(x => x[0] == want || x[0].TrimEnd('s') == want.TrimEnd('s'));

        if (cat == null)
        {
            Say(c, $"usage: {CmdGameTop} <" + string.Join("|", GameTopCategories.Select(x => x[0])) + ">");
            return;
        }

        var top = store.Wallets.Values.Where(w => GetStat(w, cat[1]) > 0).OrderByDescending(w => GetStat(w, cat[1])).Take(5).ToList();
        if (top.Count == 0) { Reply(c.Platform, $"{cat[2]}: nobody yet. Be the first!"); return; }

        var lines = top.Select((w, i) => $"{i + 1}. {w.Name} ({Fmt(GetStat(w, cat[1]))})");
        Reply(c.Platform, $"{cat[2]}: " + string.Join(" | ", lines));
    }

    // !give name amount
    private void Give(Ctx c)
    {
        if (c.Parts.Length < 2) { Say(c, $"usage: {CmdGive} <name> <amount>"); return; }

        Wallet t = FindWalletByName(c.Platform, JoinParts(c.Parts, 0, c.Parts.Length - 1));
        long amount = ParseAmount(c.Parts.Last(), c.Me.Aura);

        if (t == null) { NotFound(c); return; }
        if (t.Id == c.Me.Id) { Say(c, "you can't give to yourself."); return; }
        if (amount <= 0 || !TrySpend(c.Me, amount)) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }

        t.Aura += amount;
        Say(c, $"gave {Fmt(amount)} {CurrencyName} to {t.Name}.");
    }

    // ============================================================
    // LINKING
    // !link youtube MyName   (on platform A)
    // !link confirm          (on platform B, as MyName)
    // ============================================================

    private void LinkAccounts(Ctx c)
    {
        PurgeExpiredLinks();

        // Step 2: confirm a request aimed at this account
        if (c.Parts.Length == 1 && c.Parts[0].ToLowerInvariant() == "confirm")
        {
            string reqKey = c.Platform + ":" + NormName(c.Name);
            LinkRequest req;
            if (!linkRequests.TryGetValue(reqKey, out req))
            {
                Say(c, $"no link request waiting. Start one on your other platform with {CmdLink} {c.Platform} {c.Name}");
                return;
            }
            linkRequests.Remove(reqKey);
            Say(c, MergeAccounts(req.FromAccount, c.Key));
            return;
        }

        // Step 1: request a link to an account on another platform
        if (c.Parts.Length >= 2)
        {
            string targetPlatform = PlatformFrom(c.Parts[0]);
            string targetName = JoinParts(c.Parts, 1, c.Parts.Length - 1);   // YouTube names can have spaces

            if (targetPlatform != null && targetPlatform != c.Platform)
            {
                string reqKey = targetPlatform + ":" + NormName(targetName);

                // Someone else already asked to link this name: cancel both so nobody can hijack a wallet
                LinkRequest other;
                if (linkRequests.TryGetValue(reqKey, out other) && other.FromAccount != c.Key)
                {
                    linkRequests.Remove(reqKey);
                    Say(c, "there was already a link request for that account, both cancelled for safety. Try again.");
                    return;
                }

                linkRequests[reqKey] = new LinkRequest
                {
                    FromAccount = c.Key,
                    ExpiresUtc = DateTime.UtcNow.AddMinutes(LinkRequestMinutes)
                };
                Say(c, $"now go to {Cap(targetPlatform)} as {CleanName(targetName)} and type {CmdLink} confirm within {LinkRequestMinutes} mins.");
                return;
            }
        }

        Say(c, $"usage: {CmdLink} <twitch|youtube|kick> <your name there>, then {CmdLink} confirm on that platform.");
    }

    private string MergeAccounts(string fromKey, string toKey)
    {
        string keepId, mergeId;
        if (!store.AccountToWallet.TryGetValue(fromKey, out keepId) || !store.AccountToWallet.TryGetValue(toKey, out mergeId))
            return "link failed, try again.";
        if (keepId == mergeId)
            return "those accounts are already linked.";

        Wallet keep = store.Wallets[keepId];
        Wallet merge = store.Wallets[mergeId];

        // One account per platform per wallet (stops alt pooling)
        var keepPlatforms = keep.Accounts.Select(PlatformOfKey).ToList();
        if (merge.Accounts.Any(a => keepPlatforms.Contains(PlatformOfKey(a))))
            return $"that wallet already has an account on one of those platforms. Use {CmdUnlink} first.";

        // Don't merge mid-game, stakes are tracked per wallet
        if (HasActiveStake(merge.Id))
            return "finish your current giveaway, bet, duel or heist first, then link.";

        keep.Aura += merge.Aura;
        keep.Lifetime += merge.Lifetime;
        foreach (var st in merge.Stats)
        {
            if (st.Key == "bestStreak" || st.Key == "biggestWin") MaxStat(keep, st.Key, st.Value);
            else AddStat(keep, st.Key, st.Value);
        }
        if (merge.LastAccrualUtc > keep.LastAccrualUtc) keep.LastAccrualUtc = merge.LastAccrualUtc;
        foreach (string day in merge.ActiveDays) if (!keep.ActiveDays.Contains(day)) keep.ActiveDays.Add(day);

        foreach (string acc in merge.Accounts)
        {
            keep.Accounts.Add(acc);
            store.AccountToWallet[acc] = keep.Id;
        }

        // Carry goal contributions across
        long contributed;
        if (store.Goal != null && store.Goal.Contributors.TryGetValue(merge.Id, out contributed))
        {
            store.Goal.Contributors.Remove(merge.Id);
            long existing;
            store.Goal.Contributors.TryGetValue(keep.Id, out existing);
            store.Goal.Contributors[keep.Id] = existing + contributed;
        }

        store.Wallets.Remove(merge.Id);
        return $"linked! Combined balance: {Fmt(keep.Aura)} {CurrencyName}.";
    }

    private bool HasActiveStake(string walletId)
    {
        if (store.Giveaway != null && !store.Giveaway.Drawn && store.Giveaway.Tickets.ContainsKey(walletId)) return true;
        if (store.Prediction != null && store.Prediction.Bets.ContainsKey(walletId)) return true;
        if (heist != null && heist.Crew.ContainsKey(walletId)) return true;
        if (ring != null && ring.All.Any(p => p.WalletId == walletId)) return true;
        if (duels.ContainsKey(walletId) || duels.Values.Any(d => d.ChallengerId == walletId)) return true;
        return false;
    }

    private void UnlinkAccount(Ctx c)
    {
        if (c.Me.Accounts.Count <= 1) { Say(c, "this account isn't linked to anything."); return; }

        c.Me.Accounts.Remove(c.Key);
        Wallet fresh = NewWallet(c.Name);
        fresh.Accounts.Add(c.Key);
        store.AccountToWallet[c.Key] = fresh.Id;

        Say(c, "unlinked. Your balance stays with your other accounts, this one starts at 0.");
    }

    // ============================================================
    // GAMBLE
    // !gamble 500 | all | half | 2k
    // ============================================================

    private void Gamble(Ctx c)
    {
        if (c.Parts.Length < 1) { Say(c, $"usage: {CmdGamble} <amount|all|half>"); return; }

        DateTime now = DateTime.UtcNow;
        DateTime until;
        if (gambleCooldowns.TryGetValue(c.Me.Id, out until) && until > now)
        {
            Say(c, $"cooldown, try again in {Math.Ceiling((until - now).TotalSeconds)}s.");
            return;
        }

        long bet = Math.Min(ParseAmount(c.Parts[0], c.Me.Aura), GambleMax);
        if (bet < GambleMin) { Say(c, $"minimum bet is {Fmt(GambleMin)}."); return; }
        if (!TrySpend(c.Me, bet)) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }

        gambleCooldowns[c.Me.Id] = now.AddSeconds(GambleCooldownSec);
        int roll = Rng.Next(1, 101);

        if (roll >= GambleWinRoll)
        {
            c.Me.Aura += bet * 2;
            AddStat(c.Me, "gambleWins");
            RecordWin(c.Me, bet);
            Say(c, $"rolled {roll} and won {Fmt(bet)}! You now have {Fmt(c.Me.Aura)}.");
        }
        else
        {
            AddStat(c.Me, "gambleLosses");
            Say(c, $"rolled {roll} and lost {Fmt(bet)}. You now have {Fmt(c.Me.Aura)}.");
        }
    }

    // ============================================================
    // DUEL
    // !duel name 500  ->  target types !accept or !deny
    // ============================================================

    private void Duel(Ctx c)
    {
        if (c.Parts.Length < 2) { Say(c, $"usage: {CmdDuel} <name> <amount>"); return; }

        Wallet t = FindWalletByName(c.Platform, JoinParts(c.Parts, 0, c.Parts.Length - 1));
        long amount = ParseAmount(c.Parts.Last(), c.Me.Aura);

        if (t == null) { NotFound(c); return; }
        if (t.Id == c.Me.Id) { Say(c, "you can't duel yourself."); return; }
        if (amount < DuelMin) { Say(c, $"minimum duel is {Fmt(DuelMin)}."); return; }
        if (c.Me.Aura < amount) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }
        if (t.Aura < amount) { Say(c, $"{t.Name} only has {Fmt(t.Aura)}."); return; }

        duels[t.Id] = new DuelRequest { ChallengerId = c.Me.Id, Amount = amount, ExpiresUtc = DateTime.UtcNow.AddSeconds(DuelTimeoutSec) };
        ReplyMany(PlatformsFor(c.Platform, t),
            $"@{t.Name} {c.Name} challenged you to a duel for {Fmt(amount)} {CurrencyName}! Type {CmdAccept} or {CmdDeny} within {DuelTimeoutSec}s.");
    }

    private void AcceptDuel(Ctx c)
    {
        DuelRequest d;
        if (!duels.TryGetValue(c.Me.Id, out d) || d.ExpiresUtc < DateTime.UtcNow)
        {
            duels.Remove(c.Me.Id);
            Say(c, "no duel waiting for you.");
            return;
        }
        duels.Remove(c.Me.Id);

        Wallet challenger;
        if (!store.Wallets.TryGetValue(d.ChallengerId, out challenger)) { Say(c, "that duel is no longer valid."); return; }
        if (challenger.Aura < d.Amount || c.Me.Aura < d.Amount) { Say(c, "someone can't cover the bet any more, duel cancelled."); return; }

        bool challengerWins = Rng.Next(2) == 0;
        Wallet winner = challengerWins ? challenger : c.Me;
        Wallet loser = challengerWins ? c.Me : challenger;

        loser.Aura -= d.Amount;
        winner.Aura += d.Amount;
        AddStat(winner, "duelWins");
        AddStat(loser, "duelLosses");
        RecordWin(winner, d.Amount);

        ReplyMany(PlatformsFor(c.Platform, challenger),
            $"{winner.Name} won the duel against {loser.Name} and took {Fmt(d.Amount)} {CurrencyName}!");
    }

    private void DenyDuel(Ctx c)
    {
        DuelRequest d;
        if (!duels.TryGetValue(c.Me.Id, out d)) { Say(c, "no duel waiting for you."); return; }
        duels.Remove(c.Me.Id);

        Wallet challenger;
        if (store.Wallets.TryGetValue(d.ChallengerId, out challenger))
            ReplyMany(PlatformsFor(c.Platform, challenger), $"{c.Name} declined the duel from {challenger.Name}.");
    }

    // ============================================================
    // HEIST
    // !heist 500  (first one starts it, others join within the window)
    // ============================================================

    private void Heist(Ctx c)
    {
        DateTime now = DateTime.UtcNow;

        if (heist == null && now < heistCooldownUntil)
        {
            Say(c, $"the crew is laying low, next heist in {Math.Ceiling((heistCooldownUntil - now).TotalSeconds)}s.");
            return;
        }
        if (c.Parts.Length < 1) { Say(c, $"usage: {CmdHeist} <amount>"); return; }
        if (heist != null && heist.Crew.ContainsKey(c.Me.Id)) { Say(c, "you're already in the crew."); return; }

        long stake = ParseAmount(c.Parts[0], c.Me.Aura);
        if (stake < HeistMin) { Say(c, $"minimum stake is {Fmt(HeistMin)}."); return; }
        if (!TrySpend(c.Me, stake)) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }

        if (heist == null)
        {
            heist = new HeistState();
            heist.Crew[c.Me.Id] = stake;

            if (heistTimer != null) heistTimer.Dispose();
            heistTimer = new System.Threading.Timer(OnHeistTimer, null, (int)(HeistJoinSec * 1000), System.Threading.Timeout.Infinite);

            Announce($"{c.Name} is planning a heist! Type {CmdHeist} <amount> in the next {HeistJoinSec}s to join the crew.");
            return;
        }

        heist.Crew[c.Me.Id] = stake;
        Say(c, $"you're in! Crew size: {heist.Crew.Count}.");
    }

    private void OnHeistTimer(object state)
    {
        lock (Gate)
        {
            try { ResolveHeist(); Save(); }
            catch (Exception ex) { CPH.LogError("[EpicAura] Heist: " + ex); }
        }
    }

    private void ResolveHeist()
    {
        if (heist == null) return;

        var crew = heist.Crew;
        heist = null;
        heistCooldownUntil = DateTime.UtcNow.AddSeconds(HeistCooldownSec);

        int chance = Math.Min(HeistMaxChance, HeistBaseChance + HeistChancePerMember * (crew.Count - 1));
        var survivors = new List<string>();

        foreach (var kv in crew)
        {
            Wallet w;
            if (!store.Wallets.TryGetValue(kv.Key, out w)) continue;
            if (Rng.Next(100) >= chance) { AddStat(w, "heistCaught"); continue; }

            long payout = (long)Math.Floor(kv.Value * HeistPayout);
            w.Aura += payout;
            AddStat(w, "heistEscapes");
            RecordWin(w, payout - kv.Value);
            survivors.Add($"{w.Name} (+{Fmt(payout - kv.Value)})");
        }

        if (survivors.Count == 0)
            Announce($"The heist went wrong! All {crew.Count} crew got caught and lost their {CurrencyName}.");
        else
            Announce($"Heist over! {survivors.Count}/{crew.Count} made it out: " + string.Join(", ", survivors));
    }

    // ============================================================
    // DROP (admin)
    // !drop 500  ->  first to type !claim gets it
    // ============================================================

    private void StartDrop(Ctx c)
    {
        long amount = c.Parts.Length > 0 ? ParseAmount(c.Parts[0], long.MaxValue) : -1;
        if (amount <= 0) { Say(c, $"usage: {CmdDrop} <amount>"); return; }

        drop = new DropState { Amount = amount, ExpiresUtc = DateTime.UtcNow.AddSeconds(DropClaimSec) };
        Announce($"{CurrencyName} drop! First to type {CmdClaim} gets {Fmt(amount)}!");
    }

    private void Claim(Ctx c)
    {
        if (drop == null) return;                                    // silent, avoids chat spam
        if (drop.ExpiresUtc < DateTime.UtcNow) { drop = null; return; }

        long amount = drop.Amount;
        drop = null;
        c.Me.Aura += amount;
        Announce($"{c.Name} grabbed the drop and got {Fmt(amount)} {CurrencyName}!");
    }

    // ============================================================
    // APEX FIGHT
    // !fight pathy 1v2 500   (any order, size defaults to 1v1, legend defaults to random)
    // ============================================================

    private void Fight(Ctx c)
    {
        if (c.Parts.Length == 0)
        {
            Say(c, $"usage: {CmdFight} <legend|random> <1v1|1v2|1v3> <amount>. 1v1 pays 2x, 1v2 pays 3x, 1v3 pays 5x.");
            return;
        }

        DateTime now = DateTime.UtcNow;
        DateTime until;
        if (fightCooldowns.TryGetValue(c.Me.Id, out until) && until > now)
        {
            Say(c, $"still healing up, fight again in {Math.Ceiling((until - now).TotalSeconds)}s.");
            return;
        }

        // Pull size and amount out, whatever is left is the legend
        string size = "1v1";
        string amountRaw = null;
        var legendWords = new List<string>();
        foreach (string p in c.Parts)
        {
            string l = p.ToLowerInvariant();
            if (FightSizes.ContainsKey(l)) size = l;
            else if (amountRaw == null && IsAmountToken(l)) amountRaw = l;
            else legendWords.Add(p);
        }

        string legend = ResolveLegend(string.Join(" ", legendWords));
        if (legend == null) { Say(c, Pick(UnknownLegendLines)); return; }
        if (amountRaw == null) { Say(c, $"how much? e.g. {CmdFight} {legend} {size} 500"); return; }

        long stake = Math.Min(ParseAmount(amountRaw, c.Me.Aura), FightMax);
        if (stake < FightMin) { Say(c, $"minimum fight is {Fmt(FightMin)}."); return; }
        if (!TrySpend(c.Me, stake)) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }

        fightCooldowns[c.Me.Id] = now.AddSeconds(FightCooldownSec);
        FightOdds odds = FightSizes[size];
        bool won = Rng.Next(100) < odds.WinChance;

        if (won) FightWin(c, legend, size, stake, odds);
        else FightLoss(c, legend, size, stake);
    }

    private void FightWin(Ctx c, string legend, string size, long stake, FightOdds odds)
    {
        bool kraber = Rng.Next(100) < KraberChance;
        long payout = (long)Math.Floor(stake * odds.Payout * (kraber ? 2 : 1));
        c.Me.Aura += payout;
        AddStat(c.Me, "fightWins");
        if (kraber) AddStat(c.Me, "krabers");
        RecordWin(c.Me, payout - stake);

        string line;
        if (kraber) line = "KRABER HEADSHOT! {legend} one tapped the {size}. Double payout!";
        else if (size == "1v3" && Rng.Next(2) == 0) line = Pick(SquadWipeLines);
        else line = PickLegendLine(legend, LegendWinLines, FightWinLines);

        Say(c, $"{FillFight(line, legend, size)} (+{Fmt(payout - stake)}, now {Fmt(c.Me.Aura)})");

        // Streaks
        int streak;
        fightStreaks.TryGetValue(c.Me.Id, out streak);
        fightStreaks[c.Me.Id] = ++streak;
        MaxStat(c.Me, "bestStreak", streak);

        if (streak >= KillLeaderStreak)
            Announce($"{c.Name} is the KILL LEADER with {streak} fight wins in a row! Somebody stop them!");
        else if (streak >= StreakShoutout)
            Reply(c.Platform, $"{c.Name} is on a {streak} fight win streak. Getting sweaty in here.");
        else if (size == "1v3")
            Announce($"{c.Name}'s {legend} just won a 1v3 for {Fmt(payout - stake)} {CurrencyName}!");
    }

    private void FightLoss(Ctx c, string legend, string size, long stake)
    {
        bool rezzed = Rng.Next(100) < RezChance;
        string line;

        if (rezzed)
        {
            long back = stake / 2;
            c.Me.Aura += back;
            line = "{legend} lost the {size} but a teammate pulled the banner. Half your Aura back.";
            Say(c, $"{FillFight(line, legend, size)} (-{Fmt(stake - back)}, now {Fmt(c.Me.Aura)})");
        }
        else
        {
            if (size == "1v1" && Rng.Next(3) == 0) line = Pick(OneVOneLossLines);
            else line = PickLegendLine(legend, LegendLossLines, FightLossLines);
            Say(c, $"{FillFight(line, legend, size)} (-{Fmt(stake)}, now {Fmt(c.Me.Aura)})");
        }

        AddStat(c.Me, "fightLosses");

        // Streak broken
        int streak;
        if (fightStreaks.TryGetValue(c.Me.Id, out streak) && streak >= StreakShoutout)
            Reply(c.Platform, $"SHUTDOWN! {c.Name}'s {streak} win streak is over.");
        fightStreaks[c.Me.Id] = 0;
    }

    // Half the time use a legend specific line if there is one
    private string PickLegendLine(string legend, Dictionary<string, string[]> specific, string[] generic)
    {
        string[] lines;
        if (specific.TryGetValue(legend, out lines) && Rng.Next(2) == 0) return Pick(lines);
        return Pick(generic);
    }

    private string ResolveLegend(string raw)
    {
        if (legendLookup == null)
        {
            legendLookup = new Dictionary<string, string>();
            foreach (string entry in LegendList)
            {
                string[] names = entry.Split('|');
                foreach (string n in names) legendLookup[NormName(n)] = names[0];
            }
        }

        string key = NormName(raw);
        if (key == "" || key == "random")
        {
            string[] first = LegendList[Rng.Next(LegendList.Length)].Split('|');
            return first[0];
        }

        string legend;
        return legendLookup.TryGetValue(key, out legend) ? legend : null;
    }

    private static bool IsAmountToken(string s)
    {
        return s == "all" || s == "half" || ParseAmount(s, 1) > 0;
    }

    private static string FillFight(string line, string legend, string size)
    {
        return line.Replace("{legend}", legend).Replace("{size}", size);
    }

    private static string Pick(string[] options) { return options[Rng.Next(options.Length)]; }

    // Fills {currency}, {streamer} and {community} in a message from the BRANDING settings
    private static string Brand(string text)
    {
        return text.Replace("{currency}", CurrencyName).Replace("{streamer}", StreamerName).Replace("{community}", CommunityName);
    }

    // ============================================================
    // RING (battle royale)
    // !ring 500 wraith   starts a lobby (legend optional, random if left out)
    // !ring octane       joins at the lobby's buy-in
    // !ring cancel       admin, refunds everyone
    // ============================================================

    private void Ring(Ctx c)
    {
        DateTime now = DateTime.UtcNow;
        string first = c.Parts.Length > 0 ? c.Parts[0].ToLowerInvariant() : "";

        if (first == "cancel") { if (c.Admin) CancelRing(); return; }
        if (ring != null && ring.Started) { Say(c, "the ring is already closing, catch the next one."); return; }
        if (ring != null && ring.All.Any(p => p.WalletId == c.Me.Id)) { Say(c, "you're already in the dropship."); return; }

        // Split out the buy-in, whatever is left is the legend
        string amountRaw = null;
        var legendWords = new List<string>();
        foreach (string p in c.Parts)
        {
            if (amountRaw == null && IsAmountToken(p.ToLowerInvariant())) amountRaw = p;
            else legendWords.Add(p);
        }

        string legend = ResolveLegend(string.Join(" ", legendWords));
        if (legend == null) { Say(c, Pick(UnknownLegendLines)); return; }

        // Start a new lobby
        if (ring == null)
        {
            if (now < ringCooldownUntil)
            {
                Say(c, $"the next ring opens in {Math.Ceiling((ringCooldownUntil - now).TotalSeconds)}s.");
                return;
            }
            if (amountRaw == null) { Say(c, $"usage: {CmdRing} <buy-in> [legend] to start a battle royale."); return; }

            long buyIn = Math.Min(ParseAmount(amountRaw, c.Me.Aura), RingMaxBuyIn);
            if (buyIn < RingMinBuyIn) { Say(c, $"minimum buy-in is {Fmt(RingMinBuyIn)}."); return; }
            if (!TrySpend(c.Me, buyIn)) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }

            ring = new RingState { BuyIn = buyIn };
            AddRingPlayer(c, legend);

            if (ringTimer != null) ringTimer.Dispose();
            ringTimer = new System.Threading.Timer(OnRingTimer, null, (int)(RingJoinSec * 1000), (int)(RingRoundSec * 1000));

            Announce($"{c.Name} started a battle royale! Buy-in {Fmt(buyIn)} {CurrencyName}. Type {CmdRing} (add a legend if you want) in the next {RingJoinSec}s to drop in.");
            return;
        }

        // Join the open lobby
        if (!TrySpend(c.Me, ring.BuyIn)) { Say(c, $"buy-in is {Fmt(ring.BuyIn)}, you have {Fmt(c.Me.Aura)}."); return; }
        AddRingPlayer(c, legend);
        Say(c, $"your {legend} dropped in! {ring.All.Count} in the lobby, pot is {Fmt(RingPot())}.");
    }

    private void AddRingPlayer(Ctx c, string legend)
    {
        var p = new RingPlayer { WalletId = c.Me.Id, Name = c.Name, Legend = legend };
        ring.All.Add(p);
        ring.Alive.Add(p);
    }

    private void OnRingTimer(object state)
    {
        lock (Gate)
        {
            try { RingTick(); Save(); }
            catch (Exception ex) { CPH.LogError("[EpicAura] Ring: " + ex); }
        }
    }

    private void RingTick()
    {
        if (ring == null) { EndRing(false); return; }

        // First tick: lobby closes
        if (!ring.Started)
        {
            if (ring.All.Count < RingMinPlayers)
            {
                RefundRing();
                Announce($"Only {ring.All.Count} legend(s) dropped in, need {RingMinPlayers}. Buy-ins refunded.");
                EndRing(false);
                return;
            }

            ring.Started = true;
            foreach (var p in ring.All)
            {
                Wallet pw;
                if (store.Wallets.TryGetValue(p.WalletId, out pw)) AddStat(pw, "ringPlays");
            }
            Announce($"Dropship is empty! {ring.All.Count} legends, {Fmt(RingPot())} {CurrencyName} on the line. Ring 1 is closing...");
            return;
        }

        // Each tick after that: a ring closes
        ring.Round++;
        int alive = ring.Alive.Count;
        int cut = Math.Max(1, (int)Math.Ceiling(alive * RingEliminatePerRound));
        if (alive > 2) cut = Math.Min(cut, alive - 2);   // always leave a final 1v1
        else cut = 1;

        var knocked = new List<RingPlayer>();
        for (int i = 0; i < cut; i++)
        {
            int idx = Rng.Next(ring.Alive.Count);
            knocked.Add(ring.Alive[idx]);
            ring.Alive.RemoveAt(idx);
        }

        if (ring.Alive.Count == 1)
        {
            FinishRing(ring.Alive[0], knocked[0]);
            return;
        }

        string flavour = FillRing(Pick(RingElimLines), knocked[0]);
        string others = knocked.Count > 1 ? " Also out: " + string.Join(", ", knocked.Skip(1).Select(p => p.Name)) + "." : "";
        string next = ring.Alive.Count == 2 ? $"Final 1v1: {ring.Alive[0].Name} vs {ring.Alive[1].Name}!" : $"{ring.Alive.Count} left.";

        Announce($"RING {ring.Round} CLOSES! {flavour}{others} {next}");
    }

    private void FinishRing(RingPlayer champ, RingPlayer runnerUp)
    {
        long afterCut = RingPot() * (100 - RingHouseCutPercent) / 100;
        long runnerPrize = afterCut * RingRunnerUpPercent / 100;
        long champPrize = afterCut - runnerPrize;

        Wallet w;
        if (store.Wallets.TryGetValue(champ.WalletId, out w))
        {
            w.Aura += champPrize;
            AddStat(w, "ringWins");
            RecordWin(w, champPrize - ring.BuyIn);
        }
        if (store.Wallets.TryGetValue(runnerUp.WalletId, out w)) w.Aura += runnerPrize;

        Announce($"{champ.Name}'s {champ.Legend} won the final 1v1 and is the APEX CHAMPION! +{Fmt(champPrize)} {CurrencyName}. {runnerUp.Name} takes 2nd for {Fmt(runnerPrize)}.");
        EndRing(true);
    }

    private void CancelRing()
    {
        if (ring == null) return;
        RefundRing();
        Announce("Battle royale cancelled, buy-ins refunded.");
        EndRing(false);
    }

    private void RefundRing()
    {
        foreach (var p in ring.All)
        {
            Wallet w;
            if (store.Wallets.TryGetValue(p.WalletId, out w)) w.Aura += ring.BuyIn;
        }
    }

    private void EndRing(bool startCooldown)
    {
        ring = null;
        if (ringTimer != null) { ringTimer.Dispose(); ringTimer = null; }
        if (startCooldown) ringCooldownUntil = DateTime.UtcNow.AddSeconds(RingCooldownSec);
    }

    private long RingPot() { return ring.BuyIn * ring.All.Count; }

    private static string FillRing(string line, RingPlayer p)
    {
        return line.Replace("{name}", p.Name).Replace("{legend}", p.Legend);
    }

    // ============================================================
    // GIVEAWAY
    // !giveaway                                    status (anyone)
    // !giveaway start <ticketCost> <maxTickets> <prize>   cost 0 = free, 1 entry each
    // !giveaway close | draw | reroll | cancel | end
    // !enter [tickets]
    // ============================================================

    private void Giveaway(Ctx c)
    {
        string sub = c.Parts.Length > 0 ? c.Parts[0].ToLowerInvariant() : "";
        var g = store.Giveaway;
        bool canRun = c.Owner || (c.Admin && ModsCanRunGiveaways);

        // Owner only: saves the entry list to a file for you, nothing is posted in chat
        if (c.Owner && (sub == "entries" || sub == "list")) { ShowEntries(c, g); return; }

        if (c.Admin && !canRun && sub != "") { Say(c, "giveaways are owner only for now."); return; }

        if (!canRun || sub == "")
        {
            if (g == null) { Reply(c.Platform, "No giveaway running right now."); return; }
            Reply(c.Platform, GiveawayStatus(g));
            return;
        }

        switch (sub)
        {
            case "start":
                if (g != null) { Say(c, $"a giveaway is already running. Use {CmdGiveaway} cancel (refunds everyone) or {CmdGiveaway} end (after the draw) first."); return; }

                long cost; int max;
                if (c.Parts.Length < 4 || !long.TryParse(c.Parts[1], out cost) || !int.TryParse(c.Parts[2], out max) || cost < 0 || max < 1)
                {
                    Say(c, $"that's not quite right. Use {CmdGiveaway} start <ticket price> <max tickets each> [followers 30d] [active 5] [10m] <prize>, e.g. {CmdGiveaway} start 0 1 followers 30d active 5 10m Apex Coins. Price 0 = free.");
                    return;
                }
                if (cost == 0) max = 1;   // free giveaway: one entry each

                // Optional settings between the numbers and the prize: followers, and a time limit like 10m
                bool followersOnly = false;
                int minFollowDays = 0, minActiveDays = 0;
                TimeSpan length = TimeSpan.Zero;
                int prizeStart = 3;
                while (prizeStart < c.Parts.Length)
                {
                    string opt = c.Parts[prizeStart].ToLowerInvariant();
                    TimeSpan t;
                    int n;
                    string followWord = new[] { "followers", "follower", "follows" }.FirstOrDefault(w => opt.StartsWith(w));
                    if (followWord != null && (opt == followWord || TryParseDays(opt.Substring(followWord.Length), out n)))
                    {
                        // followers, followers 30d, followers30d
                        followersOnly = true;
                        prizeStart++;
                        if (opt != followWord) TryParseDays(opt.Substring(followWord.Length), out minFollowDays);
                        else if (prizeStart < c.Parts.Length && TryParseDays(c.Parts[prizeStart].ToLowerInvariant(), out n)) { minFollowDays = n; prizeStart++; }
                    }
                    else if (opt == "active" || opt == "regulars")
                    {
                        // active 5 = seen on 5+ stream days in the last 30 days
                        prizeStart++;
                        if (prizeStart >= c.Parts.Length || !int.TryParse(c.Parts[prizeStart], out minActiveDays) || minActiveDays < 1 || minActiveDays > ActiveWindowDays)
                        {
                            Say(c, $"put a number of stream days after active (1 to {ActiveWindowDays}), e.g. active 5");
                            return;
                        }
                        prizeStart++;
                    }
                    else if (opt.StartsWith("active") && int.TryParse(opt.Substring(6), out n) && n >= 1 && n <= ActiveWindowDays) { minActiveDays = n; prizeStart++; }
                    else if (TryParseLength(opt, out t)) { length = t; prizeStart++; }
                    else break;
                }

                if (prizeStart >= c.Parts.Length)
                {
                    Say(c, $"add a prize at the end, e.g. {CmdGiveaway} start 0 1 followers 10m Apex Coins");
                    return;
                }
                if (length != TimeSpan.Zero && (length.TotalSeconds < 30 || length.TotalHours > 24))
                {
                    Say(c, "the time limit needs to be between 30s and 24h, e.g. 10m or 1h.");
                    return;
                }

                store.Giveaway = new GiveawayState
                {
                    Prize = JoinParts(c.Parts, prizeStart, c.Parts.Length - prizeStart),
                    TicketCost = cost,
                    MaxTickets = max,
                    Open = true,
                    FollowersOnly = followersOnly,
                    MinFollowDays = minFollowDays,
                    MinActiveDays = minActiveDays,
                    EndsUtc = length == TimeSpan.Zero ? DateTime.MinValue : DateTime.UtcNow.Add(length),
                    ReminderSent = length.TotalSeconds <= GiveawayReminderSec * 2   // no "1 minute left" on very short giveaways
                };
                Announce("Giveaway open! " + GiveawayStatus(store.Giveaway));
                if (length != TimeSpan.Zero) ArmGiveawayTimer();
                break;

            case "close":
                if (g == null) { Say(c, NoGiveaway()); return; }
                g.Open = false;
                Announce($"Giveaway entries closed. {GiveawayCounts(g)}");
                break;

            case "draw":
            case "reroll":
                if (g == null) { Say(c, NoGiveaway()); return; }
                g.Open = false;
                g.Drawn = true;
                DrawWinner(g);
                SaveEntries(g);   // keeps a record of who entered, with the winner marked
                break;

            case "cancel":
                if (g == null) { Say(c, NoGiveaway()); return; }
                if (!g.Drawn)
                {
                    foreach (var kv in g.Tickets)
                    {
                        Wallet w;
                        if (store.Wallets.TryGetValue(kv.Key, out w)) w.Aura += kv.Value * g.TicketCost;
                    }
                }
                store.Giveaway = null;
                Announce("Giveaway cancelled, tickets refunded.");
                break;

            case "end":
                if (g == null) { Say(c, NoGiveaway()); return; }
                store.Giveaway = null;
                Say(c, "giveaway cleared.");
                break;

            default:
                Say(c, $"didn't recognise \"{sub}\". Use {CmdGiveaway} start, close, draw, reroll, cancel, end or entries.");
                break;
        }
    }

    // !giveawayhelp  explains how to enter, tailored to the giveaway running right now.
    // Mods and owner: posts on every platform. Viewers: their platform only, 30s cooldown.
    private void GiveawayHelp(Ctx c)
    {
        var g = store.Giveaway;
        string msg;
        if (g == null || !g.Open)
            msg = $"How giveaways work: when one is running, type {CmdEnter} to join. Some are free, some cost {CurrencyName} per ticket. More tickets = better odds. Winners are picked at random!";
        else if (g.TicketCost == 0 && (g.FollowersOnly || g.MinActiveDays > 0 || g.EndsUtc != DateTime.MinValue))
            msg = $"The giveaway for {g.Prize} is FREE!{GiveawayRules(g)} Type {CmdEnter} once to join.{BonusNote()} Good luck!";
        else if (g.TicketCost == 0)
            msg = $"The giveaway for {g.Prize} is FREE! Just type {CmdEnter} once to join.{BonusNote()} The winner is picked at random and announced in chat. Good luck!";
        else
            msg = $"Giveaway for {g.Prize}: tickets are {Fmt(g.TicketCost)} {CurrencyName} each.{GiveawayRules(g)} {CmdEnter} buys 1, {CmdEnter} 3 buys 3, {CmdEnter} max buys up to {g.MaxTickets}. More tickets = better odds!{BonusNote()}";

        if (c.Admin) { Announce(msg); return; }

        DateTime now = DateTime.UtcNow;
        DateTime until;
        if (giveawayHelpCooldowns.TryGetValue(c.Platform, out until) && until > now) return;
        giveawayHelpCooldowns[c.Platform] = now.AddSeconds(30);
        Reply(c.Platform, msg);
    }

    // !auraexport  saves everyone's balance and stats to data\EpicAura\leaderboard.csv (opens in Excel)
    private void ExportLeaderboard(Ctx c)
    {
        var rows = store.Wallets.Values.OrderByDescending(w => w.Aura).ThenByDescending(w => w.Lifetime).ToList();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Rank,Name,Platforms," + CurrencyName + ",Earned from watching,Fight wins,Fight losses,Best streak,Apex Champion wins,Duels won,Heist escapes,Biggest win");

        int rank = 0;
        foreach (var w in rows)
        {
            rank++;
            string platforms = string.Join(" + ", w.Accounts.Select(a => Cap(PlatformOfKey(a))).Distinct());
            sb.AppendLine(string.Join(",", new[]
            {
                rank.ToString(), Csv(w.Name), Csv(platforms), w.Aura.ToString(), w.Lifetime.ToString(),
                GetStat(w, "fightWins").ToString(), GetStat(w, "fightLosses").ToString(), GetStat(w, "bestStreak").ToString(),
                GetStat(w, "ringWins").ToString(), GetStat(w, "duelWins").ToString(), GetStat(w, "heistEscapes").ToString(),
                GetStat(w, "biggestWin").ToString()
            }));
        }

        string file = Path.Combine(DataDir, "leaderboard.csv");
        try
        {
            File.WriteAllText(file, sb.ToString(), new System.Text.UTF8Encoding(true));   // BOM so Excel shows names correctly
            CPH.LogInfo("[EpicAura] Leaderboard exported to " + file);
            Say(c, "leaderboard exported.");
        }
        catch (Exception ex)
        {
            CPH.LogWarn("[EpicAura] Export failed: " + ex.Message);
            Say(c, "couldn't export the leaderboard. If it's open in Excel, close it and try again.");
        }
    }

    private static string Csv(string v)
    {
        v = v ?? "";
        return v.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    // !giveaway entries  owner only. Saves everyone who has entered to data\EpicAura\giveaway-entries.csv
    // (opens in Excel). Names are never posted in chat.
    private void ShowEntries(Ctx c, GiveawayState g)
    {
        if (g == null) { Say(c, NoGiveaway()); return; }
        if (g.Tickets.Count == 0) { Say(c, "nobody has entered yet."); return; }

        string file = SaveEntries(g);
        if (file == null) { Say(c, "couldn't save the entries. If giveaway-entries.csv is open in Excel, close it and try again."); return; }
        Say(c, "entries saved to giveaway-entries.csv.");
    }

    // Writes the entry list, most tickets first. Returns the file path, or null if it couldn't save.
    private string SaveEntries(GiveawayState g)
    {
        var entries = g.Tickets
            .Where(kv => store.Wallets.ContainsKey(kv.Key))
            .Select(kv => new { W = store.Wallets[kv.Key], T = kv.Value, B = BonusFor(g, kv.Key) })
            .OrderByDescending(x => x.T + x.B).ThenBy(x => x.W.Name)
            .ToList();

        try
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("Prize,").Append(Csv(g.Prize)).Append("\r\n");
            sb.Append("Ticket price,").Append(g.TicketCost).Append("\r\n");
            sb.Append("People,").Append(entries.Count).Append("\r\n");
            sb.Append("Tickets,").Append(entries.Sum(e => e.T)).Append("\r\n\r\n");
            sb.Append("Name,Platforms,Tickets,Bonus entries,Chance,Won\r\n");

            double total = Math.Max(1, entries.Sum(e => e.T + e.B));
            foreach (var e in entries)
                sb.Append(Csv(e.W.Name)).Append(',')
                  .Append(Csv(string.Join(" + ", e.W.Accounts.Select(a => Cap(PlatformOfKey(a))).Distinct()))).Append(',')
                  .Append(e.T).Append(',')
                  .Append(e.B).Append(',')
                  .Append(((e.T + e.B) / total * 100).ToString("0.0", CultureInfo.InvariantCulture)).Append("%,")
                  .Append(g.Winners.Contains(e.W.Id) ? "Yes" : "").Append("\r\n");

            string file = Path.Combine(DataDir, "giveaway-entries.csv");
            File.WriteAllText(file, sb.ToString(), new System.Text.UTF8Encoding(true));
            CPH.LogInfo("[EpicAura] Giveaway entries saved to " + file);
            return file;
        }
        catch (Exception ex)
        {
            CPH.LogWarn("[EpicAura] Couldn't save giveaway entries: " + ex.Message);
            return null;
        }
    }

    // " Twitch followers only. Closes in 9m." style extras for giveaway messages
    private string GiveawayRules(GiveawayState g)
    {
        string rules = !g.FollowersOnly ? "" : g.MinFollowDays > 0 ? $" Twitch followers of {g.MinFollowDays}+ days." : " Twitch followers only.";
        if (g.MinActiveDays > 0) rules += $" Regulars only ({g.MinActiveDays}+ stream days).";
        if (g.Open && g.EndsUtc != DateTime.MinValue)
        {
            TimeSpan left = g.EndsUtc - DateTime.UtcNow;
            rules += left.TotalSeconds > 0 ? $" Closes in {FmtLength(left)}." : " Closing now.";
        }
        return rules;
    }

    private static int BonusFor(GiveawayState g, string walletId)
    {
        int b;
        return g.Bonus != null && g.Bonus.TryGetValue(walletId, out b) ? b : 0;
    }

    private static string BonusNote()
    {
        if (SubBonusEntries > 0 && VipBonusEntries > 0) return $" Subs and VIPs get +{SubBonusEntries} bonus entry!";
        if (SubBonusEntries > 0) return $" Subs get +{SubBonusEntries} bonus entry!";
        if (VipBonusEntries > 0) return $" VIPs get +{VipBonusEntries} bonus entry!";
        return "";
    }

    // ============================================================
    // LOYALTY: stream days and follow age
    // ============================================================

    // Records today as a stream day for this viewer, only while live (a viewer tick in the last 15 mins)
    private void MarkActive(Wallet w)
    {
        if ((DateTime.UtcNow - lastPresentTickUtc).TotalMinutes > PromoLiveWindowMin) return;
        string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (w.ActiveDays.Contains(today)) return;

        w.ActiveDays.Add(today);
        string oldest = DateTime.Now.AddDays(-60).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        w.ActiveDays.RemoveAll(d => string.CompareOrdinal(d, oldest) < 0);
    }

    private static int ActiveDayCount(Wallet w)
    {
        string from = DateTime.Now.AddDays(-(ActiveWindowDays - 1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return w.ActiveDays.Count(d => string.CompareOrdinal(d, from) >= 0);
    }

    // Twitch events carry the channel's ID, which the follow-age lookup needs
    private void LearnTwitchBroadcaster(string platform)
    {
        if (platform != "twitch") return;
        string id = Arg("broadcastUserId");
        if (id != "" && id != store.TwitchBroadcasterId) store.TwitchBroadcasterId = id;
    }

    private string TwitchBroadcasterId()
    {
        if (!string.IsNullOrEmpty(store.TwitchBroadcasterId)) return store.TwitchBroadcasterId;
        string own = AdminIds.FirstOrDefault(a => a.StartsWith("twitch:"));   // your own Twitch ID from AdminIds
        return own == null ? null : own.Substring(7);
    }

    // 30d, 2w, 30 -> days
    private static bool TryParseDays(string text, out int days)
    {
        days = 0;
        if (string.IsNullOrEmpty(text)) return false;
        int mult = 1;
        if (text.EndsWith("d")) text = text.Substring(0, text.Length - 1);
        else if (text.EndsWith("w")) { text = text.Substring(0, text.Length - 1); mult = 7; }
        else return false;   // needs d or w, so it can't be mixed up with a time limit like 10m
        int n;
        if (!int.TryParse(text, out n) || n < 1 || n > 3650) return false;
        days = n * mult;
        return true;
    }

    private bool HasFollowedLongEnough(Ctx c, GiveawayState g, string twitchId)
    {
        DateTime followedAt;
        string error;
        if (!TryGetFollowDate(twitchId, out followedAt, out error))
        {
            CPH.LogWarn($"[EpicAura] Follow age check failed for twitch:{twitchId}: {error}");
            Say(c, "couldn't check your follow age right now, try again in a moment.");
            return false;
        }

        if (followedAt == DateTime.MinValue)
        {
            Say(c, $"this giveaway is for Twitch followers of {g.MinFollowDays}+ days. Follow on Twitch to be ready for the next one!");
            return false;
        }

        int days = (int)Math.Floor((DateTime.UtcNow - followedAt).TotalDays);
        CPH.LogInfo($"[EpicAura] Follow age twitch:{twitchId} = {days} days");
        if (days < g.MinFollowDays)
        {
            Say(c, $"this one's for followers of {g.MinFollowDays}+ days, you're on {days}. Stick around, there'll be more!");
            return false;
        }

        g.VerifiedFollowers.Add(c.Me.Id);
        return true;
    }

    // Asks Twitch when this user followed. followedAt = MinValue means they don't follow.
    // Results are kept for 10 minutes so !enter spam doesn't hammer Twitch.
    private bool TryGetFollowDate(string twitchId, out DateTime followedAt, out string error)
    {
        followedAt = DateTime.MinValue;
        error = null;

        KeyValuePair<DateTime, DateTime> cached;
        if (followCache.TryGetValue(twitchId, out cached) && (DateTime.UtcNow - cached.Value).TotalMinutes < 10)
        {
            followedAt = cached.Key;
            return true;
        }

        string broadcasterId = TwitchBroadcasterId();
        if (string.IsNullOrEmpty(broadcasterId)) { error = "don't know your Twitch channel ID yet. Add your twitch ID to AdminIds."; return false; }

        string token = CphString("TwitchOAuthToken");
        string clientId = CphString("TwitchClientId");
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(clientId)) { error = "couldn't read the Twitch login from Streamer.bot. Is the broadcaster account connected?"; return false; }

        string body;
        if (!HttpGet($"https://api.twitch.tv/helix/channels/followers?broadcaster_id={broadcasterId}&user_id={twitchId}",
                     new[] { "Client-Id", clientId, "Authorization", "Bearer " + token }, out body, out error))
            return false;

        // {"data":[{"user_id":"..","followed_at":"2024-01-02T03:04:05Z"}],...}  An empty data list = not following.
        const string marker = "\"followed_at\":\"";
        int at = body.IndexOf(marker, StringComparison.Ordinal);
        if (at >= 0)
        {
            int startAt = at + marker.Length;
            int endAt = body.IndexOf('"', startAt);
            DateTime parsed;
            if (endAt < 0 || !DateTime.TryParse(body.Substring(startAt, endAt - startAt), CultureInfo.InvariantCulture,
                                                 DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
            {
                error = "unexpected reply from Twitch: " + body;
                return false;
            }
            followedAt = parsed;
        }
        else if (body.IndexOf("\"data\"", StringComparison.Ordinal) < 0)
        {
            error = "unexpected reply from Twitch: " + body;
            return false;
        }

        followCache[twitchId] = new KeyValuePair<DateTime, DateTime>(followedAt, DateTime.UtcNow);
        return true;
    }

    // Reads a Streamer.bot string property by name, so a missing one is a clear log message instead of a compile error
    private string CphString(string property)
    {
        try
        {
            var prop = CPH.GetType().GetProperty(property);
            object value = prop == null ? null : prop.GetValue(CPH, null);
            return value == null ? null : value.ToString();
        }
        catch { return null; }
    }

    // Plain web GET with a 5 second timeout. Uses .NET's WebRequest through reflection,
    // so Streamer.bot needs no extra references added.
    private static bool HttpGet(string url, string[] headerPairs, out string body, out string error)
    {
        body = null;
        error = null;
        try
        {
            Type requestType = Type.GetType("System.Net.WebRequest, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089")
                               ?? Type.GetType("System.Net.WebRequest, System.Net.Requests");
            if (requestType == null) { error = "web requests aren't available"; return false; }

            object request = requestType.GetMethod("Create", new[] { typeof(string) }).Invoke(null, new object[] { url });
            request.GetType().GetProperty("Timeout").SetValue(request, 5000, null);

            object headers = request.GetType().GetProperty("Headers").GetValue(request, null);
            var add = headers.GetType().GetMethod("Add", new[] { typeof(string), typeof(string) });
            for (int i = 0; i + 1 < headerPairs.Length; i += 2) add.Invoke(headers, new object[] { headerPairs[i], headerPairs[i + 1] });

            object response = request.GetType().GetMethod("GetResponse", Type.EmptyTypes).Invoke(request, null);
            try
            {
                var stream = (Stream)response.GetType().GetMethod("GetResponseStream", Type.EmptyTypes).Invoke(response, null);
                using (var reader = new StreamReader(stream)) body = reader.ReadToEnd();
            }
            finally { ((IDisposable)response).Dispose(); }
            return true;
        }
        catch (System.Reflection.TargetInvocationException ex)
        {
            error = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
            if (error.Contains("401")) error += " (Twitch refused: reconnect the broadcaster account in Streamer.bot so it has the follower permission)";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // Twitch follow check for followers-only giveaways. Viewers on other platforms count if their wallet has a linked Twitch account.
    private bool IsTwitchFollower(Ctx c, GiveawayState g)
    {
        if (g.VerifiedFollowers.Contains(c.Me.Id)) return true;

        string twitchKey = c.Me.Accounts.FirstOrDefault(a => PlatformOfKey(a) == "twitch");
        if (twitchKey == null)
        {
            Say(c, $"this giveaway is for Twitch followers only. Enter from Twitch, or link your Twitch with {CmdLink} twitch <your Twitch name>.");
            return false;
        }

        string twitchId = twitchKey.Substring(twitchKey.IndexOf(':') + 1);
        if (g.MinFollowDays > 0) return HasFollowedLongEnough(c, g, twitchId);

        bool following;
        try
        {
            var info = CPH.TwitchGetExtendedUserInfoById(twitchId);
            if (info == null) throw new Exception("no user info returned");
            following = info.IsFollowing;
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"[EpicAura] Follow check failed for twitch:{twitchId}: {ex.Message}");
            Say(c, "couldn't check your follow right now, try again in a moment.");
            return false;
        }

        CPH.LogInfo($"[EpicAura] Follow check twitch:{twitchId} following={following}");
        if (!following)
        {
            Say(c, $"this giveaway is for Twitch followers only. Hit follow on Twitch, then type {CmdEnter} again!");
            return false;
        }

        g.VerifiedFollowers.Add(c.Me.Id);
        return true;
    }

    // Checks every 5 seconds: posts the reminder, then closes entries when time is up
    private void ArmGiveawayTimer()
    {
        if (giveawayTimer != null) giveawayTimer.Dispose();
        giveawayTimer = new System.Threading.Timer(OnGiveawayTimer, null, 5000, 5000);
    }

    private void StopGiveawayTimer()
    {
        if (giveawayTimer != null) { giveawayTimer.Dispose(); giveawayTimer = null; }
    }

    private void OnGiveawayTimer(object state)
    {
        lock (Gate)
        {
            try { GiveawayTick(); }
            catch (Exception ex) { CPH.LogError("[EpicAura] Giveaway timer: " + ex); }
        }
    }

    private void GiveawayTick()
    {
        var g = store == null ? null : store.Giveaway;
        if (g == null || !g.Open || g.EndsUtc == DateTime.MinValue) { StopGiveawayTimer(); return; }

        double left = (g.EndsUtc - DateTime.UtcNow).TotalSeconds;
        if (left <= 0)
        {
            g.Open = false;
            StopGiveawayTimer();

            if (g.Tickets.Count == 0)
                Announce($"Time's up! Nobody entered the {g.Prize} giveaway.");
            else if (GiveawayAutoDraw)
            {
                Announce($"Time's up! Entries for {g.Prize} are closed. {GiveawayCounts(g)} Drawing the winner...");
                g.Drawn = true;
                DrawWinner(g);
                SaveEntries(g);
            }
            else
                Announce($"Time's up! Entries for {g.Prize} are closed. {GiveawayCounts(g)} The winner will be drawn soon!");

            Save();
            return;
        }

        if (!g.ReminderSent && left <= GiveawayReminderSec)
        {
            g.ReminderSent = true;
            Announce($"{FmtLength(TimeSpan.FromSeconds(GiveawayReminderSec))} left to enter the {g.Prize} giveaway! Type {CmdEnter} to join.");
            Save();
        }
    }

    // Reads 90s, 10m, 1h, 1h30m. Returns false for anything else.
    private static bool TryParseLength(string text, out TimeSpan length)
    {
        length = TimeSpan.Zero;
        if (string.IsNullOrEmpty(text)) return false;

        long number = -1;
        foreach (char ch in text)
        {
            if (ch >= '0' && ch <= '9')
            {
                number = (number < 0 ? 0 : number * 10) + (ch - '0');
                if (number > 100000) return false;
                continue;
            }
            if (number < 0) return false;
            if (ch == 's') length += TimeSpan.FromSeconds(number);
            else if (ch == 'm') length += TimeSpan.FromMinutes(number);
            else if (ch == 'h') length += TimeSpan.FromHours(number);
            else return false;
            number = -1;
        }
        return number < 0 && length > TimeSpan.Zero;   // must end with a unit
    }

    private static string FmtLength(TimeSpan t)
    {
        if (t.TotalSeconds < 60) return $"{Math.Max(1, (int)Math.Ceiling(t.TotalSeconds))}s";
        int mins = (int)Math.Ceiling(t.TotalSeconds / 60);
        if (mins < 60) return $"{mins}m";
        return mins % 60 == 0 ? $"{mins / 60}h" : $"{mins / 60}h {mins % 60}m";
    }

    // True if the same person sent the same command from a different platform a moment ago (ChatRD sends to every platform).
    // "Same person" = the owner on any platform, the same wallet (linked accounts), or the same name.
    private bool IsCrossPlatformDuplicate(Ctx c, string command)
    {
        DateTime now = DateTime.UtcNow;
        foreach (string old in recentCommands.Where(kv => (now - kv.Value.Value).TotalSeconds > DuplicateWindowSec).Select(kv => kv.Key).ToList())
            recentCommands.Remove(old);

        string text = string.Join(" ", command.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        var keys = new List<string> { "w:" + c.Me.Id + "|" + text, "n:" + NormName(c.Name) + "|" + text };
        if (c.Owner) keys.Add("owner|" + text);

        foreach (string key in keys)
        {
            KeyValuePair<string, DateTime> seen;
            if (recentCommands.TryGetValue(key, out seen) && seen.Key != c.Platform) return true;
        }

        foreach (string key in keys) recentCommands[key] = new KeyValuePair<string, DateTime>(c.Platform, now);
        return false;
    }

    private string NoGiveaway()
    {
        return $"there's no giveaway running. Start one with {CmdGiveaway} start <ticket price> <max tickets each> <prize>, e.g. {CmdGiveaway} start 100 5 Apex Coins.";
    }

    private void EnterGiveaway(Ctx c)
    {
        var g = store.Giveaway;
        if (g == null || !g.Open) { Say(c, "no giveaway open right now."); return; }
        // All checked before any Aura is spent. The owner skips them so you can test.
        if (!c.Owner && g.MinActiveDays > 0 && !g.VerifiedFollowers.Contains(c.Me.Id))
        {
            int days = ActiveDayCount(c.Me);
            if (days < g.MinActiveDays)
            {
                Say(c, $"this one's for regulars: here on {g.MinActiveDays}+ stream days in the last {ActiveWindowDays} days. You're on {days}. Keep coming back!");
                return;
            }
        }
        if (g.FollowersOnly && !c.Owner && !IsTwitchFollower(c, g)) return;

        int have;
        g.Tickets.TryGetValue(c.Me.Id, out have);
        int canBuy = g.MaxTickets - have;
        if (canBuy <= 0) { Say(c, $"you already have the max {g.MaxTickets} ticket(s)."); return; }

        int want = 1;
        if (c.Parts.Length > 0)
        {
            if (c.Parts[0].ToLowerInvariant() == "max") want = canBuy;
            else if (!int.TryParse(c.Parts[0], out want) || want < 1) want = 1;
        }
        want = Math.Min(want, canBuy);

        // Buy as many as they can afford
        if (g.TicketCost > 0) want = (int)Math.Min(want, c.Me.Aura / g.TicketCost);
        if (want <= 0) { Say(c, $"tickets cost {Fmt(g.TicketCost)}, you have {Fmt(c.Me.Aura)}."); return; }

        TrySpend(c.Me, want * g.TicketCost);
        g.Tickets[c.Me.Id] = have + want;

        // Free sub/VIP entries, worked out once on their first entry
        if (!g.Bonus.ContainsKey(c.Me.Id))
        {
            bool isSub = ArgBool("isSubscribed") || ArgBool("isSponsor") || ArgBool("isMember") || ArgBool("subscribed");
            bool isVip = ArgBool("isVip");
            g.Bonus[c.Me.Id] = (isSub ? SubBonusEntries : 0) + (isVip ? VipBonusEntries : 0);
        }

        int bonus = g.Bonus[c.Me.Id];
        string extra = bonus > 0 ? $" +{bonus} bonus" : "";
        Say(c, $"you have {have + want} ticket(s){extra} for {g.Prize}. Good luck!");
    }

    private void DrawWinner(GiveawayState g)
    {
        var pool = g.Tickets.Where(kv => !g.Winners.Contains(kv.Key) && store.Wallets.ContainsKey(kv.Key)).ToList();
        int total = pool.Sum(kv => kv.Value + BonusFor(g, kv.Key));
        if (total == 0) { Announce("No eligible entries left to draw from."); return; }

        int pick = Rng.Next(total);
        foreach (var kv in pool)
        {
            int bonus = BonusFor(g, kv.Key);
            pick -= kv.Value + bonus;
            if (pick >= 0) continue;

            Wallet w = store.Wallets[kv.Key];
            g.Winners.Add(w.Id);
            string platforms = string.Join(", ", w.Accounts.Select(a => Cap(PlatformOfKey(a))).Distinct());
            string extra = bonus > 0 ? $" +{bonus} bonus" : "";
            Announce($"The winner of {g.Prize} is {w.Name} ({platforms}) with {kv.Value} ticket(s){extra}! Congrats!");
            return;
        }
    }

    private string GiveawayStatus(GiveawayState g)
    {
        string price = g.TicketCost == 0 ? "Free entry" : $"{Fmt(g.TicketCost)} per ticket, max {g.MaxTickets}";
        string state = g.Open ? $"Type {CmdEnter} to join." : "Entries closed.";
        return $"Prize: {g.Prize}. {price}.{GiveawayRules(g)} {state} {GiveawayCounts(g)}";
    }

    private static string GiveawayCounts(GiveawayState g)
    {
        return $"{g.Tickets.Values.Sum()} tickets from {g.Tickets.Count} people.";
    }

    // ============================================================
    // PREDICTIONS (great for Apex matches)
    // !predict                                         status (anyone)
    // !predict open Will we win? | Win | Top 5 | Neither
    // !predict lock | result <n> | cancel
    // !bet <option number> <amount>
    // ============================================================

    private void Predict(Ctx c)
    {
        string sub = c.Parts.Length > 0 ? c.Parts[0].ToLowerInvariant() : "";
        var p = store.Prediction;

        if (!c.Admin || sub == "")
        {
            if (p == null) { Reply(c.Platform, "No prediction running right now."); return; }
            Reply(c.Platform, PredictionStatus(p));
            return;
        }

        switch (sub)
        {
            case "open":
                if (p != null) { Say(c, $"a prediction is already running. Use {CmdPredict} result or cancel first."); return; }

                var bits = JoinParts(c.Parts, 1, c.Parts.Length - 1).Split('|').Select(s => s.Trim()).Where(s => s != "").ToList();
                if (bits.Count < 3) { Say(c, $"that's not quite right. Use {CmdPredict} open <question> | <option 1> | <option 2>, e.g. {CmdPredict} open Will we win? | Win | Top 5 | Neither"); return; }

                store.Prediction = new PredictionState { Question = bits[0], Options = bits.Skip(1).ToList() };
                Announce("Prediction open! " + PredictionStatus(store.Prediction));
                break;

            case "lock":
                if (p == null) { Say(c, $"there's no prediction running. Start one with {CmdPredict} open Will we win? | Win | Top 5 | Neither"); return; }
                p.Locked = true;
                Announce($"Prediction locked! Total pool: {Fmt(p.Bets.Values.Sum(b => b.Amount))} {CurrencyName}.");
                break;

            case "result":
                int option;
                if (p == null) { Say(c, $"there's no prediction running. Start one with {CmdPredict} open Will we win? | Win | Top 5 | Neither"); return; }
                if (c.Parts.Length < 2 || !int.TryParse(c.Parts[1], out option) || option < 1 || option > p.Options.Count)
                {
                    Say(c, $"usage: {CmdPredict} result <option number>");
                    return;
                }
                PayOutPrediction(p, option);
                store.Prediction = null;
                break;

            case "cancel":
                if (p == null) { Say(c, $"there's no prediction running. Start one with {CmdPredict} open Will we win? | Win | Top 5 | Neither"); return; }
                foreach (var kv in p.Bets)
                {
                    Wallet w;
                    if (store.Wallets.TryGetValue(kv.Key, out w)) w.Aura += kv.Value.Amount;
                }
                store.Prediction = null;
                Announce("Prediction cancelled, all bets refunded.");
                break;

            default:
                Say(c, $"didn't recognise \"{sub}\". Use {CmdPredict} open, lock, result <number> or cancel.");
                break;
        }
    }

    private void Bet(Ctx c)
    {
        var p = store.Prediction;
        if (p == null) { Say(c, "no prediction running right now."); return; }
        if (p.Locked) { Say(c, "betting is locked."); return; }

        int option;
        if (c.Parts.Length < 2 || !int.TryParse(c.Parts[0], out option) || option < 1 || option > p.Options.Count)
        {
            Say(c, $"usage: {CmdBet} <1-{p.Options.Count}> <amount>");
            return;
        }

        PredictionBet existing;
        p.Bets.TryGetValue(c.Me.Id, out existing);
        if (existing != null && existing.Option != option)
        {
            Say(c, $"you already backed {p.Options[existing.Option - 1]}, you can only add to that.");
            return;
        }

        long amount = ParseAmount(c.Parts[1], c.Me.Aura);
        if (amount <= 0 || !TrySpend(c.Me, amount)) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }

        if (existing == null) p.Bets[c.Me.Id] = existing = new PredictionBet { Option = option };
        existing.Amount += amount;

        Say(c, $"{Fmt(existing.Amount)} on {p.Options[option - 1]}.");
    }

    // Winners split the whole pool in proportion to what they bet
    private void PayOutPrediction(PredictionState p, int option)
    {
        long total = p.Bets.Values.Sum(b => b.Amount);
        var winners = p.Bets.Where(kv => kv.Value.Option == option).ToList();
        long winPool = winners.Sum(kv => kv.Value.Amount);
        string result = p.Options[option - 1];

        if (winPool == 0)
        {
            Announce($"Result: {result}. Nobody backed it, the {Fmt(total)} {CurrencyName} pool is gone!");
            return;
        }

        var paid = new List<KeyValuePair<string, long>>();
        foreach (var kv in winners)
        {
            Wallet w;
            if (!store.Wallets.TryGetValue(kv.Key, out w)) continue;
            long payout = (long)Math.Floor((double)kv.Value.Amount * total / winPool);
            w.Aura += payout;
            paid.Add(new KeyValuePair<string, long>(w.Name, payout));
        }

        var top = paid.OrderByDescending(x => x.Value).Take(3).Select(x => $"{x.Key} (+{Fmt(x.Value)})");
        Announce($"Result: {result}! {winners.Count} winner(s) split {Fmt(total)}. Top: " + string.Join(", ", top));
    }

    private string PredictionStatus(PredictionState p)
    {
        var opts = p.Options.Select((o, i) =>
        {
            long pool = p.Bets.Values.Where(b => b.Option == i + 1).Sum(b => b.Amount);
            return $"{i + 1}) {o} [{Fmt(pool)}]";
        });
        string how = p.Locked ? "Locked." : $"Type {CmdBet} <number> <amount>";
        return $"{p.Question} " + string.Join(" ", opts) + ". " + how;
    }

    // ============================================================
    // COMMUNITY GOAL (pooled across all platforms)
    // !goal                                  status (anyone)
    // !goal start <target> <reward>          e.g. !goal start 100000 Cosplay Stream
    // !goal cancel (refunds) | end (clears, no refund)
    // !contribute <amount>
    // ============================================================

    private void Goal(Ctx c)
    {
        string sub = c.Parts.Length > 0 ? c.Parts[0].ToLowerInvariant() : "";
        var g = store.Goal;
        bool canRun = c.Owner || (c.Admin && ModsCanRunGoals);

        if (c.Admin && !canRun && sub != "") { Say(c, "community goals are owner only for now."); return; }

        if (!canRun || sub == "")
        {
            if (g == null) { Reply(c.Platform, "No community goal running right now."); return; }
            Reply(c.Platform, GoalStatus(g));
            return;
        }

        switch (sub)
        {
            case "start":
                long target;
                if (g != null) { Say(c, $"a goal is already running. Use {CmdGoal} end or cancel first."); return; }
                if (c.Parts.Length < 3 || (target = ParseAmount(c.Parts[1], long.MaxValue)) <= 0)
                {
                    Say(c, $"that's not quite right. Use {CmdGoal} start <target> <reward>, e.g. {CmdGoal} start 100k Cosplay Stream");
                    return;
                }
                store.Goal = new GoalState { Target = target, Reward = JoinParts(c.Parts, 2, c.Parts.Length - 2) };
                Announce("New community goal! " + GoalStatus(store.Goal));
                break;

            case "cancel":
                if (g == null) { Say(c, $"there's no community goal running. Start one with {CmdGoal} start <target> <reward>, e.g. {CmdGoal} start 100k Cosplay Stream"); return; }
                foreach (var kv in g.Contributors)
                {
                    Wallet w;
                    if (store.Wallets.TryGetValue(kv.Key, out w)) w.Aura += kv.Value;
                }
                store.Goal = null;
                Announce("Community goal cancelled, contributions refunded.");
                break;

            case "end":
                store.Goal = null;
                Say(c, "goal cleared.");
                break;

            default:
                Say(c, $"didn't recognise \"{sub}\". Use {CmdGoal} start, cancel or end.");
                break;
        }
    }

    private void Contribute(Ctx c)
    {
        var g = store.Goal;
        if (g == null) { Say(c, "no community goal running right now."); return; }
        if (c.Parts.Length < 1) { Say(c, $"usage: {CmdContribute} <amount>"); return; }

        long amount = Math.Min(ParseAmount(c.Parts[0], c.Me.Aura), g.Target - g.Progress);   // never overshoot
        if (amount <= 0 || !TrySpend(c.Me, amount)) { Say(c, $"not enough, you have {Fmt(c.Me.Aura)}."); return; }

        long before;
        g.Contributors.TryGetValue(c.Me.Id, out before);
        g.Contributors[c.Me.Id] = before + amount;
        g.Progress += amount;

        if (g.Progress < g.Target)
        {
            Say(c, $"added {Fmt(amount)}. " + GoalStatus(g));
            return;
        }

        var top = g.Contributors.OrderByDescending(kv => kv.Value).Take(3)
            .Where(kv => store.Wallets.ContainsKey(kv.Key))
            .Select(kv => $"{store.Wallets[kv.Key].Name} ({Fmt(kv.Value)})");
        Announce($"GOAL REACHED! {g.Reward} is unlocked! Top contributors: " + string.Join(", ", top));
        store.Goal = null;
    }

    private string GoalStatus(GoalState g)
    {
        double pct = g.Target > 0 ? (double)g.Progress / g.Target * 100 : 0;
        return $"{g.Reward}: {Fmt(g.Progress)} / {Fmt(g.Target)} ({pct:0}%). Type {CmdContribute} <amount> to help.";
    }

    // ============================================================
    // ADMIN
    // ============================================================

    // !addaura name 500   (negative to remove)
    // !takeaura name 500  (same thing, always removes)
    private void AddAura(Ctx c, bool take)
    {
        string cmd = take ? CmdTake : CmdAdd;
        long amount = c.Parts.Length > 0 ? ParseAmount(c.Parts.Last().TrimStart('-'), long.MaxValue) : -1;
        if (c.Parts.Length < 2 || amount <= 0) { Say(c, $"usage: {cmd} <name> <amount>"); return; }
        if (take || c.Parts.Last().StartsWith("-")) amount = -amount;

        Wallet t = FindWalletByName(c.Platform, JoinParts(c.Parts, 0, c.Parts.Length - 1));
        if (t == null) { NotFound(c); return; }

        t.Aura = Math.Max(0, t.Aura + amount);
        if (amount > 0) t.Lifetime += amount;

        Reply(c.Platform, $"{t.Name} now has {Fmt(t.Aura)} {CurrencyName}.");
    }

    // Tells the person (and the log) why an admin command did nothing
    private void NotAdmin(Ctx c)
    {
        CPH.LogWarn($"[EpicAura] {c.Key} isn't an admin. Add it to AdminIds if this is you.");
        Say(c, "that's a mod command.");
    }

    // !rain 500  (or !giveall 500) gives everyone present the same amount
    private void Rain(Ctx c)
    {
        long amount = c.Parts.Length > 0 ? ParseAmount(c.Parts[0], long.MaxValue) : -1;
        if (amount <= 0) { Say(c, $"usage: {CmdRain} <amount>"); return; }

        DateTime cutoff = DateTime.UtcNow.AddMinutes(-RainWindowMin);
        int count = 0;
        foreach (var kv in lastSeen.Where(kv => kv.Value >= cutoff).ToList())
        {
            Wallet w;
            if (!store.Wallets.TryGetValue(kv.Key, out w)) continue;
            w.Aura += amount;
            w.Lifetime += amount;
            count++;
        }

        if (count == 0) { Say(c, "nobody present to rain on yet. Wait for the next viewer tick."); return; }
        // Avoids the word "viewers", Kick's chat filter censors it
        string who = count == 1 ? "1 person" : $"{count} people";
        string each = count == 1 ? "" : " each";
        Announce($"{c.Name} made it rain! {who} just got {Fmt(amount)} {CurrencyName}{each}. Check with {CmdBalance}");
    }

    // ============================================================
    // RESETS AND SEASONS
    // !aurareset                 warns, then needs !aurareset confirm within 60s (new season: balances + stats)
    // !aurareset balances        only balances
    // !aurareset stats           only game stats / leaderboards
    // !aurareset warn <when>     tells viewers a reset is coming, e.g. !aurareset warn this Sunday
    // !aurareset confirm         goes ahead with the pending reset
    // ============================================================

    private const double ResetConfirmSec = 60;
    private const bool SeasonsEnabled = false;   // true = season numbers, end of season standings and "Season X starts now"

    private void ResetAll(Ctx c)
    {
        string first = c.Parts.Length > 0 ? c.Parts[0].ToLowerInvariant() : "all";

        // Heads up for viewers
        if (first == "warn" || first == "announce")
        {
            string when = JoinParts(c.Parts, 1, c.Parts.Length - 1);
            if (when == "") { Say(c, $"usage: {CmdReset} warn <when>, e.g. {CmdReset} warn this Sunday"); return; }
            if (SeasonsEnabled)
                Announce($"Heads up! Season {store.Season} of {CurrencyName} ends {when}. Balances and game stats go back to 0, so spend it while you can!");
            else
                Announce($"Heads up! {CurrencyName} resets {when}. Balances and game stats go back to 0, so spend it while you can!");
            return;
        }

        // Go ahead with a pending reset
        if (first == "confirm")
        {
            if (pendingReset != null && pendingReset.ExpiresUtc < DateTime.UtcNow) pendingReset = null;
            if (pendingReset == null || pendingReset.AdminKey != c.Key)   // only the admin who started it can confirm
            {
                Say(c, $"nothing to confirm. Type {CmdReset} first.");
                return;
            }
            string scope = pendingReset.Scope;
            pendingReset = null;
            DoReset(scope);
            return;
        }

        if (first != "all" && first != "balances" && first != "stats")
        {
            Say(c, $"usage: {CmdReset} [all|balances|stats|warn <when>]");
            return;
        }

        string busy = RunningGames();
        if (busy != "") { Say(c, $"finish or cancel the {busy} first, then reset."); return; }

        pendingReset = new PendingReset { AdminKey = c.Key, Scope = first, ExpiresUtc = DateTime.UtcNow.AddSeconds(ResetConfirmSec) };

        string what;
        if (first == "balances") what = $"wipes everyone's {CurrencyName} balance to 0. Stats stay.";
        else if (first == "stats") what = "wipes every game stat and leaderboard. Balances stay.";
        else if (SeasonsEnabled) what = $"ends Season {store.Season}: every balance, earned total and game stat goes to 0. Linked accounts stay.";
        else what = "wipes every balance, earned total and game stat to 0. Linked accounts stay.";

        Say(c, $"WARNING: this {what} A backup is saved first. Type {CmdReset} confirm within {ResetConfirmSec}s to go ahead.");
    }

    // Anything with Aura staked right now
    private string RunningGames()
    {
        var busy = new List<string>();
        if (store.Giveaway != null && !store.Giveaway.Drawn && store.Giveaway.Tickets.Count > 0) busy.Add("giveaway");
        if (store.Prediction != null) busy.Add("prediction");
        if (store.Goal != null) busy.Add("community goal");
        if (heist != null) busy.Add("heist");
        if (ring != null) busy.Add("battle royale");
        return string.Join(", ", busy);
    }

    private void DoReset(string scope)
    {
        Backup(SeasonsEnabled ? $"season{store.Season}-{scope}" : $"reset-{scope}");

        if (scope == "all" && !SeasonsEnabled)
        {
            foreach (var w in store.Wallets.Values)
            {
                w.Aura = 0; w.Carry = 0; w.Lifetime = 0;
                w.Stats.Clear();
            }
            fightStreaks.Clear();
            Announce($"All {CurrencyName} balances and game stats have been reset to 0. Fresh start!");
            return;
        }

        if (scope == "all")
        {
            // Season wrap up before the wipe
            var richest = store.Wallets.Values.Where(w => w.Aura > 0).OrderByDescending(w => w.Aura).Take(3)
                .Select((w, i) => $"{i + 1}. {w.Name} ({Fmt(w.Aura)})").ToList();
            var fighter = store.Wallets.Values.OrderByDescending(w => GetStat(w, "fightWins")).FirstOrDefault(w => GetStat(w, "fightWins") > 0);
            var champ = store.Wallets.Values.OrderByDescending(w => GetStat(w, "ringWins")).FirstOrDefault(w => GetStat(w, "ringWins") > 0);

            if (richest.Count > 0)
                Announce($"Season {store.Season} final standings: " + string.Join(" | ", richest));

            var honours = new List<string>();
            if (fighter != null) { long fw = GetStat(fighter, "fightWins"); honours.Add($"Top fighter: {fighter.Name} ({fw} win{(fw == 1 ? "" : "s")})"); }
            if (champ != null) honours.Add($"Most Apex Champions: {champ.Name} ({GetStat(champ, "ringWins")})");
            if (honours.Count > 0) Announce(string.Join(" | ", honours) + ". GGs!");

            foreach (var w in store.Wallets.Values)
            {
                w.Aura = 0; w.Carry = 0; w.Lifetime = 0;
                w.Stats.Clear();
            }
            fightStreaks.Clear();
            store.Season++;
            Announce($"Season {store.Season} of {CurrencyName} starts now! Everyone is back to 0. Type {CmdAurahelpName()} to get going.");
            return;
        }

        if (scope == "balances")
        {
            foreach (var w in store.Wallets.Values) { w.Aura = 0; w.Carry = 0; }
            Announce($"All {CurrencyName} balances have been reset to 0. Fresh start!");
            return;
        }

        foreach (var w in store.Wallets.Values) w.Stats.Clear();
        fightStreaks.Clear();
        Announce("All game stats and leaderboards have been reset. Fresh start!");
    }

    private static string CmdAurahelpName() { return CmdHelp; }

    // ============================================================
    // WALLETS
    // ============================================================

    private Wallet GetOrCreateWallet(string platform, string userId, string name, string login = "")
    {
        if (!string.IsNullOrEmpty(login)) store.AccountLogins[AccountKey(platform, userId)] = login;
        string key = AccountKey(platform, userId);
        if (!string.IsNullOrEmpty(name)) store.AccountNames[key] = name;

        string walletId;
        if (store.AccountToWallet.TryGetValue(key, out walletId) && store.Wallets.ContainsKey(walletId))
        {
            Wallet existing = store.Wallets[walletId];
            if (!string.IsNullOrEmpty(name)) existing.Name = name;
            return existing;
        }

        Wallet w = NewWallet(name);
        w.Accounts.Add(key);
        store.AccountToWallet[key] = w.Id;
        return w;
    }

    private Wallet NewWallet(string name)
    {
        var w = new Wallet { Id = Guid.NewGuid().ToString("N"), Name = name, LastAccrualUtc = DateTime.MinValue };
        store.Wallets[w.Id] = w;
        return w;
    }

    // Same platform first, then any platform
    private Wallet FindWalletByName(string platform, string rawName)
    {
        string norm = NormName(rawName);
        lastLookup = CleanName(rawName);
        var matches = store.AccountNames.Where(kv => NormName(kv.Value) == norm).Select(kv => kv.Key)
            .Concat(store.AccountLogins.Where(kv => NormName(kv.Value) == norm).Select(kv => kv.Key))
            .Distinct().ToList();
        string key = matches.FirstOrDefault(k => PlatformOfKey(k) == platform) ?? matches.FirstOrDefault();
        if (key == null) return null;

        string walletId;
        return store.AccountToWallet.TryGetValue(key, out walletId) && store.Wallets.ContainsKey(walletId) ? store.Wallets[walletId] : null;
    }

    private static string lastLookup = "";

    // Shown when a name lookup fails, the usual reason is they've never been seen by the bot
    private void NotFound(Ctx c)
    {
        CPH.LogWarn($"[EpicAura] No wallet found for '{lastLookup}'");
        Say(c, $"couldn't find {lastLookup}. They need to chat or be in stream at least once while live first.");
    }

    private static bool TrySpend(Wallet w, long amount)
    {
        if (amount < 0 || w.Aura < amount) return false;
        w.Aura -= amount;
        return true;
    }

    // Accepts 500, 2k, 1.5k, all, half
    private static long ParseAmount(string raw, long balance)
    {
        string s = (raw ?? "").Trim().ToLowerInvariant().Replace(",", "");
        if (s == "all") return balance;
        if (s == "half") return balance / 2;

        double mult = 1;
        if (s.EndsWith("k")) { mult = 1000; s = s.Substring(0, s.Length - 1); }

        double d;
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d <= 0) return -1;
        return (long)Math.Floor(d * mult);
    }

    private void PurgeExpiredLinks()
    {
        DateTime now = DateTime.UtcNow;
        foreach (string k in linkRequests.Where(kv => kv.Value.ExpiresUtc < now).Select(kv => kv.Key).ToList())
            linkRequests.Remove(k);
    }

    // ============================================================
    // STORAGE
    // ============================================================

    private void EnsureLoaded()
    {
        if (store != null) return;
        Directory.CreateDirectory(DataDir);

        if (File.Exists(DataPath))
        {
            // If the file is corrupt, try the .bak. If both fail, throw so real data is never overwritten with an empty store.
            try { store = JsonConvert.DeserializeObject<Store>(File.ReadAllText(DataPath)); }
            catch
            {
                CPH.LogWarn("[EpicAura] Main file unreadable, trying backup");
                store = JsonConvert.DeserializeObject<Store>(File.ReadAllText(DataPath + ".bak"));
            }
            Backup("startup");
        }

        if (store == null) store = new Store();
        if (store.Wallets == null) store.Wallets = new Dictionary<string, Wallet>();
        if (store.AccountToWallet == null) store.AccountToWallet = new Dictionary<string, string>();
        if (store.AccountNames == null) store.AccountNames = new Dictionary<string, string>();
        if (store.AccountLogins == null) store.AccountLogins = new Dictionary<string, string>();
        foreach (var w in store.Wallets.Values)
        {
            if (w.Accounts == null) w.Accounts = new List<string>();
            if (w.Stats == null) w.Stats = new Dictionary<string, long>();
            if (w.ActiveDays == null) w.ActiveDays = new List<string>();
        }

        CPH.LogInfo($"[EpicAura] Loaded {store.Wallets.Count} wallets");
        if (store.Giveaway != null)
        {
            if (store.Giveaway.Winners == null) store.Giveaway.Winners = new List<string>();
            if (store.Giveaway.VerifiedFollowers == null) store.Giveaway.VerifiedFollowers = new List<string>();
            if (store.Giveaway.Bonus == null) store.Giveaway.Bonus = new Dictionary<string, int>();
            if (store.Giveaway.Open && store.Giveaway.EndsUtc != DateTime.MinValue) ArmGiveawayTimer();   // carries on after a restart
        }
        if (AdminIds.Count == 0)
            CPH.LogInfo("[EpicAura] AdminIds is empty. The broadcaster is detected automatically, but if owner commands don't work on a platform, use !auraid there and add the ID.");
    }

    private void Save()
    {
        string tmp = DataPath + ".tmp";
        File.WriteAllText(tmp, JsonConvert.SerializeObject(store, Formatting.Indented));

        if (File.Exists(DataPath)) File.Replace(tmp, DataPath, DataPath + ".bak");
        else File.Move(tmp, DataPath);
    }

    private void Backup(string tag)
    {
        if (!File.Exists(DataPath)) return;
        string file = Path.Combine(DataDir, $"epicaura-{tag}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.Copy(DataPath, file, true);
    }

    // ============================================================
    // CHAT
    // ============================================================

    private void Say(Ctx c, string msg) { Reply(c.Platform, $"@{c.Name} {msg}"); }

    private void Reply(string platform, string msg)
    {
        int max = platform == "youtube" ? YouTubeMaxChars : OtherMaxChars;
        if (msg.Length > max) msg = msg.Substring(0, max - 3) + "...";

        if (platform == "youtube") CPH.SendYouTubeMessage(msg);
        else if (platform == "kick") CPH.SendKickMessage(msg);
        else CPH.SendMessage(msg);
    }

    private void ReplyMany(IEnumerable<string> platforms, string msg)
    {
        foreach (string p in platforms)
        {
            try { Reply(p, msg); }
            catch (Exception ex) { CPH.LogWarn($"[EpicAura] Send to {p} failed: {ex.Message}"); }
        }
    }

    private void Announce(string msg) { ReplyMany(AnnouncePlatforms, msg); }

    // Current platform plus every platform the wallets have accounts on
    private static IEnumerable<string> PlatformsFor(string current, params Wallet[] wallets)
    {
        var set = new List<string> { current };
        foreach (var w in wallets)
            foreach (var a in w.Accounts) set.Add(PlatformOfKey(a));
        return set.Distinct().ToList();   // no duplicate messages
    }

    private bool IsAdmin(string key)
    {
        if (AdminIds.Contains(key)) return true;
        return ModsAreAdmins && (ArgBool("isModerator") || ArgBool("isBroadcaster"));
    }

    // The channel owner, worked out from what Streamer.bot sends with the message.
    // AdminIds stays as a backup in case a platform doesn't send any of these.
    private bool IsBroadcaster(string platform, string userId)
    {
        if (ArgBool("isBroadcaster")) return true;

        string broadcasterId = Arg("broadcastUserId");
        if (broadcasterId != "" && broadcasterId == userId) return true;

        if (platform == "twitch" && Arg("role") == "4") return true;   // Twitch role 4 = broadcaster
        return false;
    }

    // ============================================================
    // HELPERS
    // ============================================================

    private string EventName()
    {
        string src = Arg("__source");
        return !string.IsNullOrEmpty(src) ? src : CPH.GetEventType().ToString();
    }

    private static string PlatformFrom(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        string t = text.ToLowerInvariant();
        if (t.Contains("youtube") || t == "yt") return "youtube";
        if (t.Contains("kick")) return "kick";
        if (t.Contains("twitch")) return "twitch";
        return null;
    }

    private static string AccountKey(string platform, string userId) { return platform + ":" + userId; }
    private static string PlatformOfKey(string key) { return key.Substring(0, key.IndexOf(':')); }
    // Removes zero width / invisible characters some chat clients add, which break name and number matching
    private static string StripInvisible(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];

            // Unicode tag characters (U+E0000 to U+E007F), sent as a surrogate pair
            if (ch == '\uDB40' && i + 1 < text.Length && text[i + 1] >= '\uDC00' && text[i + 1] <= '\uDC7F') { i++; continue; }

            // Zero width spaces, joiners, word joiner, BOM, braille blank, soft hyphen
            if ((ch >= '\u200B' && ch <= '\u200F') || ch == '\u2060' || ch == '\uFEFF' || ch == '\u2800' || ch == '\u034F' || ch == '\u00AD')
            {
                sb.Append(' ');
                continue;
            }
            sb.Append(ch);
        }
        return sb.ToString().Trim();
    }

    private static string CleanName(string n) { return (n ?? "").Trim().TrimStart('@'); }
    private static string NormName(string n) { return CleanName(n).Replace(" ", "").ToLowerInvariant(); }
    private static string Cap(string s) { return s == "youtube" ? "YouTube" : char.ToUpper(s[0]) + s.Substring(1); }
    private static string Fmt(long n) { return n.ToString("N0"); }

    private static string JoinParts(string[] parts, int start, int count)
    {
        return string.Join(" ", parts.Skip(start).Take(Math.Max(0, count)));
    }

    private static string FirstNonEmpty(params string[] values)
    {
        return values.FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
    }

    private bool IsIgnored(string name, string login)
    {
        return IgnoredNames.Contains(NormName(name)) || IgnoredNames.Contains(NormName(login));
    }

    private string Arg(string key)
    {
        object o;
        return args.TryGetValue(key, out o) && o != null ? o.ToString() : "";
    }

    private bool ArgBool(string key)
    {
        bool b;
        return bool.TryParse(Arg(key), out b) && b;
    }

    private static string Str(Dictionary<string, object> d, params string[] keys)
    {
        foreach (string k in keys)
        {
            object o;
            if (d.TryGetValue(k, out o) && o != null && o.ToString() != "") return o.ToString();
        }
        return "";
    }

    private static bool Bool(Dictionary<string, object> d, params string[] keys)
    {
        foreach (string k in keys)
        {
            object o;
            bool b;
            if (d.TryGetValue(k, out o) && o != null && bool.TryParse(o.ToString(), out b) && b) return true;
        }
        return false;
    }

    // Logs the field names Streamer.bot sends per platform, once, so sub detection can be checked
    private void LogUserKeysOnce(string platform, Dictionary<string, object> sample)
    {
        if (loggedKeysFor.Contains(platform)) return;
        loggedKeysFor.Add(platform);
        CPH.LogInfo($"[EpicAura] {platform} present viewer fields: " + string.Join(", ", sample.Keys));
    }
}