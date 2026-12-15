using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    // grouped config — Cloud API (scene triggering + state reads)
    // API key is read from a persisted Streamer.bot global variable called "goveeApiKey"
    // so it never has to live in the code (safe to share this file)
    string apiKey => CPH.GetGlobalVar<string>("goveeApiKey", true);

    // grouped config — LAN (colour/power control commands)
    const int controlPort = 4003;

    // controls how long Rave Time lasts before both lights revert to their previous state.
    // set to a positive number = seconds to wait before reverting (e.g. 60 = revert after 1 minute)
    // set to -1 = never revert, lights stay on the scene permanently
    const int revertAfterSeconds = 31;

    // delay before the lights kick in, to sync with the music (in milliseconds)
    // e.g. 1500 = 1.5 seconds, 0 = no delay
    const int startDelayMs = 1500;

    // fallback white temperature used if the previous colour can't be read
    const int fallbackKelvin = 4000;

    // strip light — "New Years" scene
    const string stripSku = "H618F";
    const string stripDeviceId = "YOUR_STRIP_DEVICE_ID";
    const int stripScenePramId = 12614;
    const int stripSceneId = 149;
    const string stripIp = "192.168.0.X";

    // bulb — "Dance Party" scene
    const string bulbSku = "H6008";
    const string bulbDeviceId = "YOUR_BULB_DEVICE_ID";
    const int bulbScenePramId = 3282;
    const int bulbSceneId = 3132;
    const string bulbIp = "192.168.0.Y";

    public bool Execute()
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            CPH.LogWarn("Rave Time: global variable 'goveeApiKey' is not set");
            return false;
        }

        CPH.TryGetArg("userName", out string userName);
        if (string.IsNullOrEmpty(userName))
            userName = "someone";

        // snapshot each light's real previous state via Cloud API, before triggering the scene
        var stripPreviousState = GetCloudState(stripSku, stripDeviceId);
        var bulbPreviousState = GetCloudState(bulbSku, bulbDeviceId);

        if (startDelayMs > 0)
            CPH.Wait(startDelayMs);

        TriggerScene(stripSku, stripDeviceId, stripScenePramId, stripSceneId);
        TriggerScene(bulbSku, bulbDeviceId, bulbScenePramId, bulbSceneId);

        if (revertAfterSeconds > 0)
        {
            Task.Run(async () =>
            {
                await Task.Delay(revertAfterSeconds * 1000);
                await RestoreLight(stripSku, stripIp, stripPreviousState);
                await RestoreLight(bulbSku, bulbIp, bulbPreviousState);
            });
        }

        string announcement = $"{userName} kicked off Rave Time! 🎉";
        try { CPH.SendMessage(announcement, false, true); } catch { CPH.LogWarn("Failed to send Twitch chat message"); }
        try { CPH.SendYouTubeMessage(announcement); } catch { CPH.LogWarn("Failed to send YouTube chat message"); }
        try { CPH.SendKickMessage(announcement, true, true); } catch { CPH.LogWarn("Failed to send Kick chat message"); }

        return true;
    }

    // ---------- Cloud API (scene trigger + state read) ----------

    void TriggerScene(string sku, string deviceId, int paramId, int sceneId)
    {
        Task.Run(async () =>
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.Add("Govee-API-Key", apiKey);

            var body = new
            {
                requestId = Guid.NewGuid().ToString(),
                payload = new
                {
                    sku,
                    device = deviceId,
                    capability = new
                    {
                        type = "devices.capabilities.dynamic_scene",
                        instance = "lightScene",
                        value = new { paramId, id = sceneId }
                    }
                }
            };

            string json = Newtonsoft.Json.JsonConvert.SerializeObject(body);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await client.PostAsync("https://openapi.api.govee.com/router/api/v1/device/control", content);
            string responseBody = await response.Content.ReadAsStringAsync();

            CPH.LogInfo($"Govee scene trigger for {sku} ({(int)response.StatusCode}): {responseBody}");
        }).Wait();
    }

    (bool isOn, int r, int g, int b, int kelvin, int brightness) GetCloudState(string sku, string deviceId)
    {
        bool isOn = true;
        int r = 0, g = 0, b = 0, kelvin = 0, brightness = 100;

        try
        {
            Task.Run(async () =>
            {
                using var client = new HttpClient();
                client.DefaultRequestHeaders.Add("Govee-API-Key", apiKey);

                var body = new { requestId = Guid.NewGuid().ToString(), payload = new { sku, device = deviceId } };
                string json = Newtonsoft.Json.JsonConvert.SerializeObject(body);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("https://openapi.api.govee.com/router/api/v1/device/state", content);
                string responseBody = await response.Content.ReadAsStringAsync();

                CPH.LogInfo($"[{sku}] Cloud state response ({(int)response.StatusCode}): {responseBody}");

                var parsed = JObject.Parse(responseBody);

                var power = parsed.SelectToken("payload.capabilities[?(@.instance == 'powerSwitch')].state.value");
                if (power != null && power.Type == JTokenType.Integer)
                    isOn = (int)power == 1;

                var color = parsed.SelectToken("payload.capabilities[?(@.instance == 'colorRgb')].state.value");
                if (color != null && color.Type == JTokenType.Integer)
                {
                    int rgb = (int)color;
                    r = (rgb >> 16) & 0xFF;
                    g = (rgb >> 8) & 0xFF;
                    b = rgb & 0xFF;
                }

                var temp = parsed.SelectToken("payload.capabilities[?(@.instance == 'colorTemperatureK')].state.value");
                if (temp != null && temp.Type == JTokenType.Integer)
                    kelvin = (int)temp;

                var bright = parsed.SelectToken("payload.capabilities[?(@.instance == 'brightness')].state.value");
                if (bright != null && bright.Type == JTokenType.Integer)
                    brightness = (int)bright;
            }).Wait();
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"[{sku}] Failed to read cloud state, using fallback white: {ex.Message}");
        }

        CPH.LogInfo($"[{sku}] Snapshot: on={isOn} rgb=({r},{g},{b}) kelvin={kelvin} brightness={brightness}");
        return (isOn, r, g, b, kelvin, brightness);
    }

    // ---------- Restore ----------

    async Task RestoreLight(string sku, string ip, (bool isOn, int r, int g, int b, int kelvin, int brightness) s)
    {
        if (!s.isOn)
        {
            SendLanCommand(ip, BuildLanPowerCommand(false));
            CPH.LogInfo($"[{sku}] Restored: off");
            return;
        }

        SendLanCommand(ip, BuildLanPowerCommand(true));
        await Task.Delay(300);

        if (s.r == 0 && s.g == 0 && s.b == 0)
        {
            // light was in white/temperature mode (or state unknown) — never send black
            int k = s.kelvin > 0 ? s.kelvin : fallbackKelvin;
            SendLanCommand(ip, BuildLanTemperatureCommand(k));
            CPH.LogInfo($"[{sku}] Restored: white {k}K");
        }
        else
        {
            SendLanCommand(ip, BuildLanColorCommand(s.r, s.g, s.b));
            CPH.LogInfo($"[{sku}] Restored: rgb({s.r},{s.g},{s.b})");
        }

        await Task.Delay(300);
        SendLanCommand(ip, BuildLanBrightnessCommand(s.brightness));
    }

    // ---------- LAN (control commands) ----------

    string BuildLanColorCommand(int r, int g, int b)
    {
        var payload = new { msg = new { cmd = "colorwc", data = new { color = new { r, g, b }, colorTemInKelvin = 0 } } };
        return Newtonsoft.Json.JsonConvert.SerializeObject(payload);
    }

    string BuildLanTemperatureCommand(int kelvin)
    {
        var payload = new { msg = new { cmd = "colorwc", data = new { color = new { r = 255, g = 255, b = 255 }, colorTemInKelvin = kelvin } } };
        return Newtonsoft.Json.JsonConvert.SerializeObject(payload);
    }

    string BuildLanBrightnessCommand(int value)
    {
        var payload = new { msg = new { cmd = "brightness", data = new { value = Math.Max(1, Math.Min(100, value)) } } };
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
}