using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

public class CPHInline : CPHInlineBase
{
    // grouped config
    const string multicastIp = "239.255.255.250";
    const int discoveryPort = 4001;
    const int listenPort = 4002;
    const int controlPort = 4003;
    const int discoveryWindowMs = 1000;
    const int revertAfterSeconds = 30; // how long the redeem colour lasts before reverting

    // map each redeem name to a target light's device ID
    // use null to grab whichever light replies first, or "ALL" to control every light at once
    static readonly Dictionary<string, string> RedeemTargets = new Dictionary<string, string>
    {
        { "Change Light Colour", null },
        { "Change All Lights", "ALL" },
        // { "Desk Light Colour", "D4:AD:FC:BB:0B:72" },
    };

    // common colour names viewers can type instead of hex codes
    static readonly Dictionary<string, (int r, int g, int b)> NamedColors = new Dictionary<string, (int, int, int)>(StringComparer.OrdinalIgnoreCase)
    {
        { "red", (255, 0, 0) },
        { "green", (0, 255, 0) },
        { "blue", (0, 0, 255) },
        { "yellow", (255, 255, 0) },
        { "purple", (128, 0, 128) },
        { "pink", (255, 105, 180) },
        { "orange", (255, 165, 0) },
        { "white", (255, 255, 255) },
        { "cyan", (0, 255, 255) },
    };

    public bool Execute()
    {
        string rewardName = args["rewardName"].ToString();
        string input = args["rewardUserInput"].ToString();
        var (r, g, b) = ParseColor(input);

        if (!RedeemTargets.TryGetValue(rewardName, out string targetDeviceId))
        {
            CPH.LogWarn($"No light mapped to redeem: {rewardName}");
            return false;
        }

        var devices = DiscoverLights();
        if (devices.Count == 0)
        {
            CPH.LogWarn("No Govee lights found on network");
            return false;
        }

        if (targetDeviceId == "ALL")
        {
            foreach (var kvp in devices)
            {
                string ip = kvp.Value;
                var previousColor = GetCurrentColor(ip);
                SendCommand(ip, BuildColorCommand(r, g, b));

                Task.Run(async () =>
                {
                    await Task.Delay(revertAfterSeconds * 1000);
                    SendCommand(ip, BuildColorCommand(previousColor.r, previousColor.g, previousColor.b));
                });
            }
            return true;
        }

        string lightIp = targetDeviceId == null
            ? devices.Values.First()
            : devices.TryGetValue(targetDeviceId, out string ip2) ? ip2 : null;

        if (lightIp == null)
        {
            CPH.LogWarn($"Target light {targetDeviceId} not found on network");
            return false;
        }

        var previous = GetCurrentColor(lightIp);
        SendCommand(lightIp, BuildColorCommand(r, g, b));

        Task.Run(async () =>
        {
            await Task.Delay(revertAfterSeconds * 1000);
            SendCommand(lightIp, BuildColorCommand(previous.r, previous.g, previous.b));
        });

        return true;
    }

    // broadcasts a scan and collects every reply for discoveryWindowMs
    // returns a map of deviceId -> ip
    Dictionary<string, string> DiscoverLights()
    {
        var found = new Dictionary<string, string>();

        using var sender = new UdpClient();
        sender.EnableBroadcast = true;
        var scanMsg = new { msg = new { cmd = "scan", data = new { account_topic = "reserve" } } };
        byte[] scanBytes = Encoding.UTF8.GetBytes(Newtonsoft.Json.JsonConvert.SerializeObject(scanMsg));
        sender.Send(scanBytes, scanBytes.Length, multicastIp, discoveryPort);

        using var listener = new UdpClient(listenPort);
        listener.Client.ReceiveTimeout = discoveryWindowMs;

        var deadline = DateTime.UtcNow.AddMilliseconds(discoveryWindowMs);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var remoteEp = new IPEndPoint(IPAddress.Any, 0);
                byte[] response = listener.Receive(ref remoteEp);
                var parsed = JObject.Parse(Encoding.UTF8.GetString(response));
                string deviceId = parsed["msg"]["data"]["device"].ToString();
                string ip = parsed["msg"]["data"]["ip"].ToString();
                found[deviceId] = ip;
            }
            catch (SocketException)
            {
                break;
            }
        }

        return found;
    }

    // asks the light for its current state and reads back the colour
    (int r, int g, int b) GetCurrentColor(string ip)
    {
        var statusMsg = new { msg = new { cmd = "devStatus", data = new { } } };
        byte[] bytes = Encoding.UTF8.GetBytes(Newtonsoft.Json.JsonConvert.SerializeObject(statusMsg));

        using var sender = new UdpClient();
        sender.Send(bytes, bytes.Length, ip, controlPort);

        using var listener = new UdpClient(listenPort);
        listener.Client.ReceiveTimeout = 1000;

        try
        {
            var remoteEp = new IPEndPoint(IPAddress.Any, 0);
            byte[] response = listener.Receive(ref remoteEp);
            var parsed = JObject.Parse(Encoding.UTF8.GetString(response));
            var color = parsed["msg"]["data"]["color"];
            return ((int)color["r"], (int)color["g"], (int)color["b"]);
        }
        catch (SocketException)
        {
            return (255, 255, 255); // fallback if the light doesn't respond in time
        }
    }

    // converts a colour name (e.g. "red") or hex code (e.g. "FF0000") into RGB
    (int r, int g, int b) ParseColor(string input)
    {
        input = input.Trim();
        if (NamedColors.TryGetValue(input, out var named))
            return named;

        string hex = input.TrimStart('#');
        if (hex.Length == 6)
        {
            int r = Convert.ToInt32(hex.Substring(0, 2), 16);
            int g = Convert.ToInt32(hex.Substring(2, 2), 16);
            int b = Convert.ToInt32(hex.Substring(4, 2), 16);
            return (r, g, b);
        }

        return (255, 255, 255); // fallback: white if input isn't recognised
    }

    string BuildColorCommand(int r, int g, int b)
    {
        var payload = new { msg = new { cmd = "colorwc", data = new { color = new { r, g, b }, colorTemInKelvin = 0 } } };
        return Newtonsoft.Json.JsonConvert.SerializeObject(payload);
    }

    void SendCommand(string ip, string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        using var client = new UdpClient();
        client.Send(bytes, bytes.Length, ip, controlPort);
    }
}