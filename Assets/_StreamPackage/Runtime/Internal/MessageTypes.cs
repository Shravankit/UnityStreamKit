using System;
using System.Collections.Generic;
using UnityEngine;
using WebRTCStreamSDK.Multiplayer;

namespace WebRTCStreamPackage.Runtime.Internal
{
    [Serializable] internal class BaseMsg { public string type; }

    [Serializable]
    internal class RegisterMsg
    {
        public string type;
        public string name;
        public string state;      // waiting | ready | launching | playing
        public string scene;
        public string[] scenes;   // scenes the instructor may pick from (empty = dashboard shows its defaults)
        public string token;      // login token; the server takes the player name from the account
    }

    [Serializable] internal class RegisteredMsg { public string type; public string playerId; }
    [Serializable] internal class SdpMsg { public string type; public string playerId; public string sdp; }

    [Serializable]
    internal class StateMsg
    {
        public string type = "player_state";
        public string state;
        public string scene;
        public bool streaming;    // false makes the server drop the player's stale offer
    }

    [Serializable] internal class ErrorMsg { public string type; public string message; }

    [Serializable] internal class LaunchMsg { public string type; public string playerId; public string scene; public MultiplayerSession session; }

    [Serializable]
    internal class IceMsg
    {
        public string type;
        public string playerId;
        public string candidate;
        public string sdpMid;
        public int sdpMLineIndex;
    }

    [Serializable]
    internal class TelemetryPacket
    {
        public string type = "telemetry";
        public string playerId;
        public List<TelemetryField> fields = new List<TelemetryField>();
    }

    [Serializable]
    internal class ControlPacket
    {
        public string type; // expected "control"
        public string target;
        public string value;
    }
}