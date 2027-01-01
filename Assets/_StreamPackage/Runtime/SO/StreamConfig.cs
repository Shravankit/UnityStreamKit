using System;
using UnityEngine;

namespace WebRTCStreamPackage.Runtime.SO
{
    [CreateAssetMenu(fileName = "StreamConfig", menuName = "WebRTC Stream SDK/Stream Config")]
    public class StreamConfig : ScriptableObject
    {
        public const int DefaultPort = 8090;

        [Header("Signaling Server")]
        [Tooltip("Full override, e.g. \"192.168.1.50:8090\" or \"http://192.168.1.50:8090\". With no scheme and no port, 8090 is used. If set, serverIP/serverPort below are ignored entirely. Leave blank to build the URL from serverIP + serverPort instead.")]
        public string serverUrl = "";

        [Tooltip("Used only when Server Url above is left blank.")]
        public string serverIP = "127.0.0.1";
        public int serverPort = DefaultPort; //port

        [Tooltip("Leave blank to auto-generate from the GameObject name + a random suffix")]
        public string playerName = "";

        [Header("Stream Quality")]
        public int captureWidth = 1920;
        public int captureHeight = 1080;
        public int targetFPS = 60;

        [Tooltip("Target bitrate in kbps, e.g. 8000 = 8 Mbps")]
        public int bitrateKbps = 8000;

        [Header("Networking")]
        [Tooltip("Seconds to wait before retrying the signaling connection.")]
        public float reconnectDelaySeconds = 3f;

        [Tooltip("Ignore ICE candidates that do not use UDP.")]
        public bool udpOnly = false;

        [Header("ICE Servers")]
        public string[] stunServers = { "stun:stun.l.google.com:19302" };

        [Header("Per-Player Telemetry / Control")]

        [Tooltip("How often to send registered telemetry providers' values over the data channel, in updates per second.")]
        public float telemetryRateHz = 10f;

        [Tooltip("If unchecked, incoming control commands from the remote/website side are ignored — telemetry still streams out either way. Can also be toggled at runtime via StreamSDK.SetRemoteControlEnabled().")]
        public bool allowRemoteControl = true;

        [Header("Instructor Dashboard")]
        [Tooltip("Scene names the instructor can launch on this player. Leave empty and the dashboard shows its default buttons (which all start 'Default' for now).")]
        public string[] advertisedScenes = { };

        [Tooltip("Scene loaded when the instructor's launch request carries no scene name.")]
        public string defaultScene = "Default";

        /// <summary>
        /// The base "ws://host:port" the client should actually connect to —
        /// serverUrl (normalized to ws/wss) if you set one, otherwise built from
        /// serverIP + serverPort. SignalingClient appends the "/signaling" path
        /// itself, so this does NOT include it.
        /// </summary>
        public string ResolvedUrl =>
            string.IsNullOrWhiteSpace(serverUrl)
                ? $"ws://{serverIP}:{serverPort}"
                : NormalizeUrl(serverUrl);

        /// <summary>Same server over http(s), for the REST endpoints (results). ws:// becomes http://, wss:// becomes https://.</summary>
        public string HttpUrl => ToHttpUrl(ResolvedUrl);

        /// <summary>
        /// Turns what a person types ("192.168.0.22", "192.168.0.22:8090", "http://..." or "ws://...") into a
        /// ws:// or wss:// base URL. With no scheme and no port, DefaultPort is used. False if it is not an address.
        /// </summary>
        public static bool TryParseServerAddress(string address, out string webSocketUrl)
        {
            webSocketUrl = null;
            if (string.IsNullOrWhiteSpace(address)) return false;

            string rest = address.Trim();
            string scheme = "ws";
            bool hasScheme = false;
            int separator = rest.IndexOf("://", StringComparison.Ordinal);
            if (separator >= 0)
            {
                hasScheme = true;
                switch (rest.Substring(0, separator).ToLowerInvariant())
                {
                    case "http": case "ws": break;
                    case "https": case "wss": scheme = "wss"; break;
                    default: return false;
                }
                rest = rest.Substring(separator + 3);
            }

            rest = rest.TrimEnd('/');
            if (rest.EndsWith("/signaling", StringComparison.OrdinalIgnoreCase)) // the client adds this path itself
                rest = rest.Substring(0, rest.Length - "/signaling".Length);

            int slash = rest.IndexOf('/');
            string host = slash < 0 ? rest : rest.Substring(0, slash);
            string path = slash < 0 ? "" : rest.Substring(slash);

            bool hasPort = host.LastIndexOf(':') > host.LastIndexOf(']'); // ']' ends an IPv6 address
            if (!hasScheme && !hasPort) host += ":" + DefaultPort;

            string url = $"{scheme}://{host}{path}";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host)) return false;
            webSocketUrl = url;
            return true;
        }

        /// <summary>ws:// becomes http:// and wss:// becomes https://.</summary>
        public static string ToHttpUrl(string webSocketUrl)
        {
            if (webSocketUrl.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)) return "https://" + webSocketUrl.Substring(6);
            if (webSocketUrl.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) return "http://" + webSocketUrl.Substring(5);
            return webSocketUrl;
        }

        private static string NormalizeUrl(string url)
        {
            return TryParseServerAddress(url, out string parsed) ? parsed : url.Trim().TrimEnd('/');
        }
    }
}