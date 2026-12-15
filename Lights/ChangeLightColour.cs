using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    const int controlPort = 4003;
    // Govee API key is read from a persisted Streamer.bot global variable called "goveeApiKey"
    // (Variables tab), so it never has to live in the code
    string goveeApiKey => CPH.GetGlobalVar<string>("goveeApiKey", true);

    // map each redeem name to LAN light IP(s), each paired with its Cloud API sku/device id (for state checks only)
    static readonly Dictionary<string, (string ip, string sku, string deviceId)[]> RedeemTargets =
        new Dictionary<string, (string, string, string)[]>
    {
        {
            "Change Light Colour", new[]
            {
                ("192.168.0.X", "H618F", "YOUR_STRIP_DEVICE_ID"),
                ("192.168.0.Y", "H6008", "YOUR_BULB_DEVICE_ID"),
            }
        },
    };

    // controls how long the redeemed colour lasts before lights revert to their previous state.
    // set to a positive number = seconds to wait before reverting (e.g. 300 = revert after 5 minutes)
    // set to -1 = never revert, lights stay on the redeemed colour permanently
    const int revertAfterSeconds = 900;

    static readonly Dictionary<string, (int r, int g, int b)> BaseColors = new Dictionary<string, (int, int, int)>(StringComparer.OrdinalIgnoreCase)
    {
        { "red", (255, 0, 0) }, { "orange", (255, 165, 0) }, { "yellow", (255, 255, 0) },
        { "green", (0, 128, 0) }, { "blue", (0, 0, 255) }, { "purple", (128, 0, 128) },
        { "pink", (255, 105, 180) }, { "cyan", (0, 255, 255) }, { "brown", (139, 69, 19) },
        { "grey", (128, 128, 128) }, { "gray", (128, 128, 128) },
    };

    static readonly Dictionary<string, (int r, int g, int b)> NamedShades = new Dictionary<string, (int, int, int)>(StringComparer.OrdinalIgnoreCase)
    {
        { "white", (255, 255, 255) }, { "black", (0, 0, 0) }, { "lilac", (200, 162, 230) },
        { "lavender", (230, 230, 250) }, { "violet", (238, 130, 238) }, { "indigo", (75, 0, 130) },
        { "magenta", (255, 0, 255) }, { "teal", (0, 128, 128) }, { "turquoise", (64, 224, 208) },
        { "mint", (189, 252, 201) }, { "gold", (255, 215, 0) }, { "silver", (192, 192, 192) },
        { "beige", (245, 245, 220) }, { "coral", (255, 127, 80) }, { "salmon", (250, 128, 114) },
        { "crimson", (220, 20, 60) }, { "maroon", (128, 0, 0) }, { "navy", (0, 0, 128) },
        { "olive", (128, 128, 0) }, { "peach", (255, 218, 185) }, { "mauve", (224, 176, 255) },
        { "rose", (255, 0, 127) }, { "amber", (255, 191, 0) }, { "aqua", (0, 255, 255) },
    };

    static readonly Dictionary<string, double> LightModifiers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
    {
        { "light", 0.5 }, { "pale", 0.7 }, { "pastel", 0.6 },
    };

    static readonly Dictionary<string, double> DarkModifiers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
    {
        { "dark", 0.5 }, { "deep", 0.4 },
    };

    public bool Execute()
    {
        if (!CPH.TryGetArg("rewardName", out string rewardName))
        {
            CPH.LogWarn("rewardName not found in args");
            return false;
        }

        if (!CPH.TryGetArg("rawInput", out string input))
        {
            CPH.LogWarn("rawInput not found in args");
            return false;
        }

        CPH.TryGetArg("userName", out string userName);
        if (string.IsNullOrEmpty(userName))
            userName = "someone";

        var (r, g, b) = ParseColor(input);

        if (!RedeemTargets.TryGetValue(rewardName, out var targets))
        {
            CPH.LogWarn($"No light mapped to redeem: {rewardName}");
            return false;
        }

        foreach (var (ip, sku, deviceId) in targets)
        {
            var previousState = GetCloudState(sku, deviceId);
            CPH.LogInfo($"[{ip}] Previous state (via Cloud API) — isOn: {previousState.isOn}, colour: {previousState.r},{previousState.g},{previousState.b}");

            SendLanCommand(ip, BuildLanColorCommand(r, g, b));

            if (revertAfterSeconds > 0)
            {
                Task.Run(async () =>
                {
                    await Task.Delay(revertAfterSeconds * 1000);

                    if (previousState.isOn)
                        SendLanCommand(ip, BuildLanColorCommand(previousState.r, previousState.g, previousState.b));
                    else
                        SendLanCommand(ip, BuildLanPowerCommand(false));
                });
            }
        }

        string announcement = $"The lights have been changed to {input}, thanks {userName}!";
        try { CPH.SendMessage(announcement, false, true); } catch { CPH.LogWarn("Failed to send Twitch chat message"); }
        try { CPH.SendYouTubeMessage(announcement); } catch { CPH.LogWarn("Failed to send YouTube chat message"); }
        try { CPH.SendKickMessage(announcement, true, true); } catch { CPH.LogWarn("Failed to send Kick chat message"); }

        return true;
    }

    // queries real current state via the Cloud API (reliable HTTP, unaffected by the local UDP reply issue)
    (bool isOn, int r, int g, int b) GetCloudState(string sku, string deviceId)
    {
        bool isOn = true;
        int r = 255, g = 255, b = 255;

        Task.Run(async () =>
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.Add("Govee-API-Key", goveeApiKey);

            var body = new { requestId = Guid.NewGuid().ToString(), payload = new { sku, device = deviceId } };
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(body);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await client.PostAsync("https://openapi.api.govee.com/router/api/v1/device/state", content);
            string responseBody = await response.Content.ReadAsStringAsync();

            CPH.LogInfo($"[{sku}] Cloud state response ({(int)response.StatusCode}): {responseBody}");

            var parsed = JObject.Parse(responseBody);
            var powerValue = parsed.SelectToken("payload.capabilities[?(@.instance == 'powerSwitch')].state.value");
            if (powerValue != null)
                isOn = (int)powerValue == 1;

            var colorValue = parsed.SelectToken("payload.capabilities[?(@.instance == 'colorRgb')].state.value");
            if (colorValue != null)
            {
                int rgb = (int)colorValue;
                r = (rgb >> 16) & 0xFF;
                g = (rgb >> 8) & 0xFF;
                b = rgb & 0xFF;
            }
        }).Wait();

        return (isOn, r, g, b);
    }

    string BuildLanColorCommand(int r, int g, int b)
    {
        var payload = new { msg = new { cmd = "colorwc", data = new { color = new { r, g, b }, colorTemInKelvin = 0 } } };
        return Newtonsoft.Json.JsonConvert.SerializeObject(payload);
    }

    string BuildLanPowerCommand(bool on)
    {
        var payload = new { msg = new { cmd = "turn", data = new { value = on ? 1 : 0 } } };
        return Newtonsoft.Json.JsonConvert.SerializeObject(payload);
    }

    void SendLanCommand(string ip, string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        using var client = new UdpClient();
        client.Send(bytes, bytes.Length, ip, controlPort);
    }

    (int r, int g, int b) ParseColor(string input)
    {
        input = input.Trim().ToLowerInvariant();
        if (NamedShades.TryGetValue(input, out var shade)) return shade;
        if (BaseColors.TryGetValue(input, out var baseColor)) return baseColor;

        var parts = input.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2)
        {
            string modifier = parts[0];
            string colorName = parts[1];
            if (BaseColors.TryGetValue(colorName, out var target))
            {
                if (LightModifiers.TryGetValue(modifier, out double lightAmount))
                    return BlendTowards(target, (255, 255, 255), lightAmount);
                if (DarkModifiers.TryGetValue(modifier, out double darkAmount))
                    return BlendTowards(target, (0, 0, 0), darkAmount);
            }
        }

        string hex = input.TrimStart('#');
        if (hex.Length == 6)
        {
            int r = Convert.ToInt32(hex.Substring(0, 2), 16);
            int g = Convert.ToInt32(hex.Substring(2, 2), 16);
            int b = Convert.ToInt32(hex.Substring(4, 2), 16);
            return (r, g, b);
        }

        return (255, 255, 255);
    }

    (int r, int g, int b) BlendTowards((int r, int g, int b) color, (int r, int g, int b) target, double amount)
    {
        int r = (int)(color.r + (target.r - color.r) * amount);
        int g = (int)(color.g + (target.g - color.g) * amount);
        int b = (int)(color.b + (target.b - color.b) * amount);
        return (r, g, b);
    }
}